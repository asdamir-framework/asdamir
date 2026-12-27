// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Asdamir.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Asdamir.Data.Audit;

/// <summary>
/// Delivers a managed app's audit entries to the control plane's central audit trail
/// (<c>POST api/admin/audit/ingest</c>), in the background.
/// <para><b>What it guarantees.</b> A request never waits for the delivery and never fails because of it. A
/// delivery that fails is retried, with a growing pause, for as long as the host runs; a retry cannot store an
/// entry twice, because each entry carries its own id. An entry this process gives up on is written to the
/// application log at <c>Error</c> with its full content — that happens in three cases only: the queue is full,
/// the control plane refuses the entry as malformed, or the host stops before the control plane came back.</para>
/// <para><b>With a spool directory</b> (<see cref="CentralAuditOptions.SpoolDirectory"/>) every entry is written
/// to disk before the request that produced it returns, and removed only after the control plane accepted it.
/// Entries then survive the process being killed, restarted or redeployed during an outage: the next start
/// delivers what is on disk. A stopping host leaves undelivered entries in the spool instead of writing them
/// to the log. The log is used only when the spool is full or the disk refuses the write (the entry then
/// falls back to the in-memory queue).</para>
/// <para><b>Without one</b> the queue is in memory, and entries still queued when the process is killed (not
/// stopped) are lost without a log line.</para>
/// </summary>
public sealed class CentralAuditForwarder : BackgroundService, ICentralAuditWriter
{
    /// <summary>The named <see cref="HttpClient"/> the forwarder sends with. Its base address is the control plane's API.</summary>
    public const string HttpClientName = "central-audit";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly CentralAuditOptions _options;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<CentralAuditForwarder> _logger;
    private readonly Channel<CentralAuditEntry> _queue;
    private readonly Lazy<SigningCredentials> _credentials;
    private readonly CancellationTokenSource _stopSending = new();
    // Read once: a token stays usable after its source is disposed, `_stopSending.Token` throws. The host can
    // dispose this instance while StopAsync is still waiting for the loop.
    private readonly CancellationToken _stopSendingToken;
    private readonly CentralAuditSpool? _spool;
    // Wakes the loop. Capacity one, extra signals dropped: "there is work" needs saying once.
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    private bool _batchIsSpooled;   // the entries in _batch are also on disk: never log them as undelivered
    private int _spoolFullReported; // 0/1 latch
    private bool _failing;
    private int _disposed;

    /// <summary>Creates the forwarder.</summary>
    /// <param name="options">Its settings.</param>
    /// <param name="http">Supplies the client named <see cref="HttpClientName"/>.</param>
    /// <param name="logger">Receives delivery problems and every entry that could not be delivered.</param>
    public CentralAuditForwarder(IOptions<CentralAuditOptions> options, IHttpClientFactory http,
        ILogger<CentralAuditForwarder> logger)
    {
        _options = options.Value;
        _http = http;
        _logger = logger;
        _stopSendingToken = _stopSending.Token;
        _queue = Channel.CreateBounded<CentralAuditEntry>(new BoundedChannelOptions(Math.Max(1, _options.QueueCapacity))
        {
            FullMode = BoundedChannelFullMode.Wait, // TryWrite then answers false when full: nothing is shed quietly
            SingleReader = true,
        });
        // Resolved on the first delivery: a mis-set key must show up as failing deliveries, not stop the host.
        _credentials = new(() => AppServiceKey.CredentialsFor(_options.ServiceKeyPem, _options.SigningKey ?? string.Empty));
        if (!string.IsNullOrWhiteSpace(_options.SpoolDirectory))
            _spool = new CentralAuditSpool(_options.SpoolDirectory, _options.SpoolMaxBytes, logger);
    }

    /// <inheritdoc />
    public void Write(CentralAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_spool is not null)
        {
            switch (_spool.Append(entry))
            {
                case SpoolAppend.Written:
                    _wake.Writer.TryWrite(true);
                    return;
                case SpoolAppend.Full:
                    if (Interlocked.Exchange(ref _spoolFullReported, 1) == 0)
                        _logger.LogError(
                            "Central audit: the spool at {Directory} reached its cap of {Cap} bytes. Until the control "
                            + "plane accepts what is waiting, new entries are written to this log instead.",
                            _spool.Directory, _options.SpoolMaxBytes);
                    Undelivered([entry], "the spool is full");
                    return;
                // Failed: the disk refused it (already logged). Memory is better than nothing.
            }
        }
        if (_queue.Writer.TryWrite(entry)) _wake.Writer.TryWrite(true);
        else Undelivered([entry], "the delivery queue is full or closed");
    }

    // The batch the loop is working on. A field, not a local: when the host stops, StopAsync must see it.
    private readonly List<CentralAuditEntry> _batch = [];

    /// <summary>
    /// Takes over what an earlier run left in the spool, then starts the delivery loop. The takeover happens
    /// here, before the loop is scheduled and before the host serves a request: done inside the loop it raced
    /// with the first writes and miscounted how much the spool holds.
    /// </summary>
    /// <param name="cancellationToken">The host's startup token.</param>
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        if (_spool is not null)
        {
            var waiting = _spool.Recover();
            if (waiting > 0)
                _logger.LogInformation(
                    "Central audit: {Files} spool file(s) from an earlier run are waiting at {Directory}; delivering them first.",
                    waiting, _spool.Directory);
        }
        return base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                stoppingToken.ThrowIfCancellationRequested();
                var worked = _spool is not null && await DeliverSpoolAsync(stoppingToken).ConfigureAwait(false);

                Fill(_batch);
                if (_batch.Count > 0)
                {
                    await DeliverAsync(_batch, stoppingToken).ConfigureAwait(false);
                    worked = true;
                }

                if (!worked) await _wake.Reader.ReadAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopping. What is left — in _batch and in the queue — is settled by StopAsync.
        }
        catch (ChannelClosedException)
        {
            // Disposed while idle.
        }
    }

    // Delivers every file the spool has, oldest first. A file is removed only after all of its entries were
    // settled, so a stop or a kill in the middle re-sends part of one file — stored once by the control plane.
    private async Task<bool> DeliverSpoolAsync(CancellationToken ct)
    {
        var worked = false;
        while (_spool!.Next() is { } file)
        {
            worked = true;
            var max = Math.Clamp(_options.BatchSize, 1, 200);
            for (var offset = 0; offset < file.Entries.Count; offset += max)
            {
                _batch.Clear();
                _batch.AddRange(file.Entries.Skip(offset).Take(max));
                _batchIsSpooled = true;
                await DeliverAsync(_batch, ct).ConfigureAwait(false);
                _batchIsSpooled = false;
            }
            _spool.Delete(file.Path);
            Interlocked.Exchange(ref _spoolFullReported, 0);
        }
        return worked;
    }

    /// <summary>
    /// Stops the delivery loop, then makes one bounded attempt (<see cref="CentralAuditOptions.ShutdownFlush"/>)
    /// to deliver what is still held; whatever the control plane does not accept in that time is written to the
    /// log. This runs here and not at the end of the loop on purpose: a host that stops before the loop was
    /// ever scheduled never runs the loop's code, and its entries would vanish without a line.
    /// </summary>
    /// <param name="cancellationToken">The host's shutdown deadline.</param>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Writer.TryComplete(); // from here on, Write() logs instead of queueing

        // A host can dispose its services before it stops them (a test host torn down early does). Nothing can
        // be sent any more — the token source and the spool are gone — so what is still queued is written to
        // the log, and the stop ends quietly instead of failing the host's shutdown.
        if (Volatile.Read(ref _disposed) == 1)
        {
            while (_queue.Reader.TryRead(out var lost))
                Undelivered([lost], "the host disposed the forwarder before stopping it");
            return;
        }

        await base.StopAsync(cancellationToken).ConfigureAwait(false);

        if (ExecuteTask is { IsCompleted: false })
        {
            // The host's deadline passed while a delivery was still in flight; the loop owns _batch.
            _logger.LogError("Central audit delivery did not stop in time; entries still queued were not flushed.");
            return;
        }

        if (_batchIsSpooled)
        {
            // Cancelled in the middle of a spool file. Those entries are on disk; the next start delivers them.
            _batch.Clear();
            _batchIsSpooled = false;
        }

        const string why = "the host stopped before the control plane accepted them";
        using var flush = new CancellationTokenSource(_options.ShutdownFlush);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(flush.Token, _stopSendingToken);
        var settled = false;
        while (!settled)
        {
            if (_batch.Count == 0) Fill(_batch);
            if (_batch.Count == 0) { settled = true; break; }
            if (!await TrySendAsync(_batch, linked.Token).ConfigureAwait(false)) break;
            _batch.Clear();
        }
        if (!settled)
        {
            Undelivered(_batch, why);
            _batch.Clear();
            while (_queue.Reader.TryRead(out var rest)) Undelivered([rest], why);
        }

        if (_spool is not null)
        {
            var waiting = _spool.CountWaiting();
            _spool.Dispose(); // seals the file being written, so the next start finds it ready
            if (waiting > 0)
                _logger.LogWarning(
                    "Central audit: {Count} entr(y/ies) were not delivered before the host stopped. They are kept in "
                    + "the spool at {Directory} and are delivered on the next start.", waiting, _spool.Directory);
        }
    }

    private void Fill(List<CentralAuditEntry> batch)
    {
        var max = Math.Clamp(_options.BatchSize, 1, 200);
        while (batch.Count < max && _queue.Reader.TryRead(out var entry)) batch.Add(entry);
    }

    // Keeps one batch until the control plane takes it. Leaves it in `batch` when cancelled.
    private async Task DeliverAsync(List<CentralAuditEntry> batch, CancellationToken ct)
    {
        var delay = _options.RetryDelay;
        while (batch.Count > 0)
        {
            if (await TrySendAsync(batch, ct).ConfigureAwait(false))
            {
                batch.Clear();
                return;
            }
            await Task.Delay(delay, ct).ConfigureAwait(false);
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.MaxRetryDelay.Ticks));
        }
    }

    /// <summary>One delivery. True: the batch is settled (stored, or refused for good and logged). False: try again.</summary>
    private async Task<bool> TrySendAsync(IReadOnlyList<CentralAuditEntry> batch, CancellationToken ct)
    {
        try
        {
            var token = AppAuditServiceToken.Mint(_credentials.Value, _options.Issuer, _options.Audience,
                _options.AppCode, TimeSpan.FromMinutes(2));
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.IngestPath)
            {
                Content = JsonContent.Create(new CentralAuditIngestRequest(batch), options: Web),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.CreateClient(HttpClientName).SendAsync(request, ct).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                var answer = await response.Content.ReadFromJsonAsync<CentralAuditIngestResponse>(Web, ct).ConfigureAwait(false);
                if (answer is { Rejected: > 0 })
                    Undelivered(batch, $"the control plane refused {answer.Rejected} of these {batch.Count} as malformed");
                if (_failing) _logger.LogInformation("Central audit delivery is working again.");
                _failing = false;
                return true;
            }

            // 400 / 413: this request will be refused however often it is sent. Everything else — the control
            // plane down, the app not registered yet, its key not accepted — can be put right while we wait.
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge)
            {
                Undelivered(batch, $"the control plane refused the delivery (HTTP {(int)response.StatusCode})");
                return true;
            }
            Failing($"HTTP {(int)response.StatusCode}");
            return false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            Failing(ex.Message);
            return false;
        }
    }

    private void Failing(string reason)
    {
        if (_failing) return; // say it when it starts and when it ends, not on every retry
        _failing = true;
        if (_spool is not null)
            _logger.LogError(
                "Central audit delivery is failing ({Reason}). Entries are kept on disk at {Directory} (up to {Cap} bytes) "
                + "and are retried; beyond that they are written to this log.", reason, _spool.Directory, _options.SpoolMaxBytes);
        else
            _logger.LogError(
                "Central audit delivery is failing ({Reason}). Entries stay queued (up to {Capacity}) and are retried; "
                + "beyond that they are written to this log.", reason, _options.QueueCapacity);
    }

    private void Undelivered(IReadOnlyList<CentralAuditEntry> entries, string why)
    {
        foreach (var entry in entries)
            _logger.LogError("AUDIT ENTRY NOT DELIVERED to the central audit trail ({Why}): {Entry}",
                why, JsonSerializer.Serialize(entry, Web));
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        // The container reaches this instance through three registrations (the type, the writer interface, the
        // hosted service) and disposes it once per registration.
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _stopSending.Cancel();
        _stopSending.Dispose();
        _wake.Writer.TryComplete();
        _spool?.Dispose();
        base.Dispose();
    }
}

/// <summary>Registration of central audit delivery.</summary>
public static class CentralAuditServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICentralAuditWriter"/> and the background delivery behind it. The host must also
    /// register the HTTP client named <see cref="CentralAuditForwarder.HttpClientName"/> with the control
    /// plane's API as its base address.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets at least <see cref="CentralAuditOptions.AppCode"/> and a key.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddCentralAuditForwarding(this IServiceCollection services,
        Action<CentralAuditOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.Configure(configure);
        services.AddHttpClient();
        services.AddSingleton<CentralAuditForwarder>();
        services.AddSingleton<ICentralAuditWriter>(sp => sp.GetRequiredService<CentralAuditForwarder>());
        services.AddHostedService(sp => sp.GetRequiredService<CentralAuditForwarder>());
        return services;
    }
}
