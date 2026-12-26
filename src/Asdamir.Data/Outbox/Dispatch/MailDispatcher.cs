// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using MailKit.Security;
using System.Text.Json;
using MailKit.Net.Smtp;

namespace Asdamir.Data.Outbox;

/// <summary>
/// Sends email outbox rows via MailKit SMTP. Multi-To / Cc / Bcc + ReplyTo + From override
/// + IsHtml + inline attachments are honored. SMTP host/auth come from <see cref="SmtpOptions"/>.
/// Transient SMTP failures throw — worker schedules retry with backoff. Address-shape /
/// MIME-build errors throw <see cref="PermanentDispatchException"/> so retries don't loop.
/// <para>A failure while closing the SMTP session AFTER the server accepted the message is logged and
/// swallowed: the message is sent, and letting that failure escape would make the worker retry it and
/// deliver a duplicate.</para>
/// </summary>
public sealed class MailDispatcher : IOutboxDispatcher
{
    /// <inheritdoc/>
    public byte MessageType => 2; // Email

    private readonly SmtpOptions _smtp;
    private readonly ILogger<MailDispatcher> _logger;

    /// <summary>Creates the SMTP mail dispatcher from <see cref="SmtpOptions"/> + logger.</summary>
    public MailDispatcher(IOptions<SmtpOptions> smtp, ILogger<MailDispatcher> logger)
    {
        _smtp = smtp.Value;
        _logger = logger;
    }

    /// <summary>Creates the SMTP client for one dispatch. A seam for tests; production uses MailKit's client.</summary>
    internal Func<ISmtpClient> SmtpClientFactory { get; set; } = static () => new SmtpClient();

    /// <inheritdoc/>
    public async Task DispatchAsync(ClaimedOutboxMessage message, CancellationToken ct)
    {
        var mime = BuildMimeMessage(message);

        using var client = SmtpClientFactory();
        client.Timeout = (int)_smtp.Timeout.TotalMilliseconds;

        var secure = ParseSecurity(_smtp.Security);
        await client.ConnectAsync(_smtp.Host, _smtp.Port, secure, ct);
        if (!string.IsNullOrEmpty(_smtp.Username))
            await client.AuthenticateAsync(_smtp.Username, _smtp.Password ?? string.Empty, ct);

        try
        {
            await client.SendAsync(mime, ct);
        }
        catch
        {
            // The send failed: that is the error the worker must see. A second failure while hanging up must
            // not replace it.
            await DisconnectQuietlyAsync(client, message.Id);
            throw;
        }

        _logger.LogInformation("MailDispatcher sent {MessageId} to {Count} recipients (cc={CcCount}, bcc={BccCount})",
            message.Id, mime.To.Count, mime.Cc.Count, mime.Bcc.Count);

        // The server has ACCEPTED the message. Nothing that happens while closing the session can un-send it,
        // so it must not surface as a dispatch failure: the worker would retry and deliver a duplicate.
        await DisconnectQuietlyAsync(client, message.Id);
    }

    /// <summary>
    /// Closes the SMTP session, logging instead of throwing. Deliberately not bound to the dispatch's
    /// cancellation token: a shutdown arriving right after a successful send must not turn it into a failure.
    /// </summary>
    private async Task DisconnectQuietlyAsync(ISmtpClient client, Guid messageId)
    {
        try
        {
            await client.DisconnectAsync(true, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "MailDispatcher could not close the SMTP session cleanly for {MessageId}; the outcome of the send is unaffected",
                messageId);
        }
    }

    private MimeMessage BuildMimeMessage(ClaimedOutboxMessage m)
    {
        if (m.ToAddresses is null || m.ToAddresses.Length == 0)
            throw new PermanentDispatchException($"Outbox {m.Id} has no ToAddresses — refusing to send.");

        var mime = new MimeMessage();

        // From: per-message override, else SMTP default.
        var fromAddr = !string.IsNullOrWhiteSpace(m.FromAddress) ? m.FromAddress : _smtp.DefaultFromAddress;
        var fromName = !string.IsNullOrWhiteSpace(m.FromName) ? m.FromName : _smtp.DefaultFromName;
        if (!MailboxAddress.TryParse(fromAddr, out var from))
        {
            // The message's own address can never become valid: it fails at once, with the reason on its row. The
            // installation's default can be corrected while the message waits, so that one is retried.
            throw string.IsNullOrWhiteSpace(m.FromAddress)
                ? new InvalidOperationException($"The default sender address (Smtp:DefaultFromAddress) is not a mail address: {fromAddr}")
                : new PermanentDispatchException($"Outbox {m.Id} has invalid From address: {fromAddr}");
        }
        from.Name = fromName;
        mime.From.Add(from);

        AddRecipients(mime.To, m.ToAddresses, m.Id, "To");
        if (m.CcAddresses is { Length: > 0 })  AddRecipients(mime.Cc,  m.CcAddresses,  m.Id, "Cc");
        if (m.BccAddresses is { Length: > 0 }) AddRecipients(mime.Bcc, m.BccAddresses, m.Id, "Bcc");

        if (!string.IsNullOrWhiteSpace(m.ReplyTo))
        {
            if (!MailboxAddress.TryParse(m.ReplyTo, out var rt))
                throw new PermanentDispatchException($"Outbox {m.Id} has invalid ReplyTo: {m.ReplyTo}");
            mime.ReplyTo.Add(rt);
        }

        mime.Subject = m.Subject ?? string.Empty;

        var builder = new BodyBuilder();
        if (m.IsHtml) builder.HtmlBody = m.Body; else builder.TextBody = m.Body;

        // Attachments: JSON array of {fileName, contentBase64, contentType, sizeBytes}.
        if (!string.IsNullOrWhiteSpace(m.AttachmentsJson))
        {
            try
            {
                // Property names are read without regard to case: the documented form is camelCase, a caller
                // that serializes a record writes PascalCase. Reading one spelling only dropped the files of
                // the other with no error, and the mail went out without them.
                var attachments = JsonSerializer.Deserialize<List<AttachmentSpec>>(m.AttachmentsJson, AttachmentJson)
                                  ?? new List<AttachmentSpec>();
                foreach (var a in attachments)
                {
                    // An entry that cannot become a file is a refusal, never a skip: a mail that silently
                    // lost its attachment is worse than one that was not sent.
                    if (a is null || string.IsNullOrWhiteSpace(a.FileName) || string.IsNullOrWhiteSpace(a.ContentBase64))
                        throw new PermanentDispatchException($"Outbox {m.Id} has an attachment without a file name or content.");
                    var bytes = Convert.FromBase64String(a.ContentBase64);
                    if (string.IsNullOrWhiteSpace(a.ContentType) || !ContentType.TryParse(a.ContentType, out var contentType))
                        contentType = new ContentType("application", "octet-stream");
                    // A file's NAME, never a path: some mail programs save an attachment under the name it carries.
                    var name = System.IO.Path.GetFileName(a.FileName.Replace('\\', '/').TrimEnd('/')).Trim();
                    if (name.Length == 0 || name is "." or "..")
                        throw new PermanentDispatchException($"Outbox {m.Id} has an attachment without a file name or content.");
                    builder.Attachments.Add(name, bytes, contentType);
                }
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                throw new PermanentDispatchException($"Outbox {m.Id} has malformed attachments JSON.", ex);
            }
        }

        mime.Body = builder.ToMessageBody();
        return mime;
    }

    private static void AddRecipients(InternetAddressList target, string[] addresses, Guid messageId, string field)
    {
        foreach (var a in addresses)
        {
            if (string.IsNullOrWhiteSpace(a)) continue;
            if (!MailboxAddress.TryParse(a, out var parsed))
                throw new PermanentDispatchException($"Outbox {messageId} has invalid {field} address: {a}");
            target.Add(parsed);
        }
        if (field == "To" && target.Count == 0)
            throw new PermanentDispatchException($"Outbox {messageId} ToAddresses parsed to empty list.");
    }

    private static SecureSocketOptions ParseSecurity(string s) => s?.ToLowerInvariant() switch
    {
        "none"          => SecureSocketOptions.None,
        "starttls"      => SecureSocketOptions.StartTls,
        "starttlswhenavailable" => SecureSocketOptions.StartTlsWhenAvailable,
        "sslonconnect"  => SecureSocketOptions.SslOnConnect,
        _               => SecureSocketOptions.Auto,
    };

    private static readonly JsonSerializerOptions AttachmentJson = new() { PropertyNameCaseInsensitive = true };

    private sealed record AttachmentSpec(string? FileName, string? ContentBase64, string? ContentType, long? SizeBytes);
}
