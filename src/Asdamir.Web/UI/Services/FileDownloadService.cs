// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Text;
using Microsoft.JSInterop;

namespace Asdamir.Web.UI.Services;

/// <summary>
/// Hands a file to the user's browser from a Blazor Server page without holding the file in the server's
/// memory: the content is read from the stream a piece at a time and sent over the circuit as it is read.
/// </summary>
/// <remarks>
/// <para>The UI tier fetches a file from its API with the user's token, server side; the browser cannot
/// ask the API itself (it holds no token), so a plain link does not work. The usual workaround — read all
/// bytes, convert to base64, pass the text to a script — keeps about 3.7 times the file in server memory
/// and sends it as one message.</para>
/// <para><b>Who closes what.</b> The caller owns the stream and the response and disposes them; this
/// service reads to the end and closes neither.</para>
/// <para><b>When it returns.</b> After the browser has received every byte and has been told to save the
/// file. What the user does in the browser's own save dialog (including cancelling it) is not reported —
/// the browser does not say.</para>
/// <para><b>The browser holds the whole file</b> in memory before saving it. The server does not.</para>
/// </remarks>
public interface IFileDownloadService
{
    /// <summary>Sends <paramref name="content"/>, from its current position to its end, as a download.</summary>
    /// <param name="content">The file's bytes. Read to the end; not closed.</param>
    /// <param name="fileName">The name to save under. Path separators and control characters are removed
    /// (see <see cref="FileDownloadName.Sanitize"/>).</param>
    /// <param name="contentType">The media type; <c>application/octet-stream</c> when empty.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <exception cref="FileDownloadException">The stream failed or ended early, the browser received a
    /// different number of bytes than announced, or the connection to the browser was lost. Nothing was
    /// saved as a file.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task DownloadAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the body of an API answer as a download. Make the call with
    /// <see cref="HttpCompletionOption.ResponseHeadersRead"/> — otherwise the HTTP client has already read
    /// the whole body into memory before this is reached.
    /// </summary>
    /// <param name="response">The answer. Its body is read to the end; the response is not disposed.</param>
    /// <param name="fallbackFileName">Used when the answer names no file (<c>Content-Disposition</c>).</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <exception cref="FileDownloadException">The answer is not a success (an error body is never saved
    /// as the file), or any failure listed on the stream overload.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task DownloadAsync(HttpResponseMessage response, string fallbackFileName, CancellationToken cancellationToken = default);
}

/// <summary>A download did not complete. Nothing was saved as a file in the browser.</summary>
public sealed class FileDownloadException : Exception
{
    /// <summary>Creates the exception.</summary>
    public FileDownloadException(string message) : base(message) { }

    /// <summary>Creates the exception with its cause.</summary>
    public FileDownloadException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>File names for a download.</summary>
public static class FileDownloadName
{
    /// <summary>The name used when nothing usable is left.</summary>
    public const string Default = "download";

    private const int MaxLength = 150;

    /// <summary>
    /// Makes <paramref name="name"/> safe to hand to a browser as a file name: keeps the last path segment,
    /// removes control characters and the characters no common file system accepts
    /// (<c>&lt; &gt; : " / \ | ? *</c>), trims dots and spaces from the ends, and shortens it to 150
    /// characters keeping the extension. Letters of any language are kept as they are.
    /// </summary>
    /// <param name="name">The proposed name.</param>
    /// <returns>A usable name; <see cref="Default"/> when nothing is left.</returns>
    public static string Sanitize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Default;

        var cut = name.LastIndexOfAny(['/', '\\']);
        if (cut >= 0) name = name[(cut + 1)..];

        var sb = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            if (Rune.IsControl(rune)) continue;
            if (rune.IsBmp && rune.Value is '<' or '>' or ':' or '"' or '|' or '?' or '*') continue;
            // Characters that change the direction of the text around them can make "exe.txt" read as "txt.exe".
            if (rune.Value is >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x2069) continue;
            sb.Append(rune.ToString());
        }

        var clean = sb.ToString().Trim().Trim('.').Trim();
        if (clean.Length == 0) return Default;
        if (clean.Length <= MaxLength) return clean;

        var extension = Path.GetExtension(clean);
        if (extension.Length is 0 or > 20) return clean[..MaxLength];
        return string.Concat(clean.AsSpan(0, MaxLength - extension.Length), extension);
    }

    /// <summary>The file name an HTTP answer carries in <c>Content-Disposition</c> (<c>filename*</c> first,
    /// then <c>filename</c>), or <c>null</c> when it names none.</summary>
    /// <param name="response">The answer.</param>
    public static string? FromResponse(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var disposition = response.Content.Headers.ContentDisposition;
        var name = disposition?.FileNameStar;
        if (string.IsNullOrWhiteSpace(name)) name = disposition?.FileName?.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }
}

/// <summary>The default <see cref="IFileDownloadService"/>: a stream reference over the page's circuit and
/// the package's own script module (<c>_content/Asdamir.Web/js/asdamir-download.js</c>).</summary>
public sealed class FileDownloadService : IFileDownloadService, IAsyncDisposable, IDisposable
{
    /// <summary>The script module this service imports.</summary>
    public const string ModulePath = "./_content/Asdamir.Web/js/asdamir-download.js";

    private const string DefaultContentType = "application/octet-stream";

    private readonly IJSRuntime _js;
    private IJSObjectReference? _module;

    /// <summary>Creates the service for one circuit.</summary>
    public FileDownloadService(IJSRuntime js) => _js = js;

    /// <inheritdoc />
    public Task DownloadAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead) throw new ArgumentException("The stream cannot be read.", nameof(content));
        long? expected = content.CanSeek ? content.Length - content.Position : null;
        return SendAsync(content, fileName, contentType, expected, cancellationToken);
    }

    /// <inheritdoc />
    public async Task DownloadAsync(HttpResponseMessage response, string fallbackFileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (!response.IsSuccessStatusCode)
            throw new FileDownloadException($"The server answered {(int)response.StatusCode}; its answer was not saved as a file.");

        var contentType = response.Content.Headers.ContentType?.ToString();
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await SendAsync(stream, FileDownloadName.FromResponse(response) ?? fallbackFileName,
            contentType ?? DefaultContentType, response.Content.Headers.ContentLength, cancellationToken).ConfigureAwait(false);
    }

    private async Task SendAsync(Stream content, string fileName, string? contentType, long? expectedLength, CancellationToken ct)
    {
        var counted = new CountingStream(content);
        var id = Guid.NewGuid().ToString("N");
        var saved = false;
        // leaveOpen: the caller owns the stream. Disposing the reference only releases the circuit's handle.
        using var reference = new DotNetStreamReference(counted, leaveOpen: true);
        try
        {
            // The overloads that take a token are used on purpose: a call without one is abandoned after the
            // circuit's default interop timeout (one minute), and a large file takes longer than that.
            _module ??= await _js.InvokeAsync<IJSObjectReference>("import", ct, ModulePath).ConfigureAwait(false);

            // Two steps. The browser first RECEIVES the bytes and keeps them; it offers the file only when
            // told to. A source that fails while it is being sent cannot be reported through the stream
            // itself (the circuit does not pass a read error on — the browser would wait forever), so the
            // stream ends there instead, and the decision is made here, where the failure is known.
            var received = await _module.InvokeAsync<long>("receiveStream", ct, id, reference, expectedLength ?? -1).ConfigureAwait(false);

            if (counted.Failure is not null)
                throw new FileDownloadException(
                    $"The file's content could not be read to the end ({counted.Failure.Message}); nothing was saved.", counted.Failure);
            if (received != counted.BytesRead)
                throw new FileDownloadException(
                    $"The browser received {received} bytes of {counted.BytesRead}; nothing was saved.");

            await _module.InvokeVoidAsync("saveReceived", ct, id, FileDownloadName.Sanitize(fileName),
                string.IsNullOrWhiteSpace(contentType) ? DefaultContentType : contentType).ConfigureAwait(false);
            saved = true;
        }
        catch (JSDisconnectedException ex)
        {
            saved = true;   // nothing to discard: the browser is gone
            throw new FileDownloadException("The connection to the browser was lost before the file was sent.", ex);
        }
        catch (JSException ex)
        {
            throw new FileDownloadException(
                counted.Failure is null
                    ? $"The file could not be handed to the browser: {ex.Message}"
                    : $"The file's content could not be read to the end ({counted.Failure.Message}); nothing was saved.",
                counted.Failure ?? ex);
        }
        finally
        {
            counted.Stop();
            if (!saved && _module is not null)
            {
                // Best effort, and not under the caller's token (it may be the reason we are here).
                try { await _module.InvokeVoidAsync("discardReceived", CancellationToken.None, id).ConfigureAwait(false); }
                catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException) { }
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try { await _module.DisposeAsync().ConfigureAwait(false); }
        catch (JSDisconnectedException) { /* the browser is gone; nothing to release */ }
        _module = null;
    }

    /// <summary>
    /// For a scope that is disposed synchronously (a test, a console host): a service that is ONLY
    /// asynchronously disposable makes such a scope throw. Releases the script module without waiting.
    /// </summary>
    public void Dispose() => _ = DisposeAsync().AsTask();

    /// <summary>
    /// Counts what was read. A failed read ENDS the stream and is remembered in <see cref="Failure"/>
    /// instead of being thrown: the circuit does not pass a read error on to the browser. Never closes the
    /// inner stream, and reads nothing more from it once <see cref="Stop"/> was called.
    /// </summary>
    private sealed class CountingStream(Stream inner) : Stream
    {
        private volatile bool _stopped;

        public long BytesRead { get; private set; }
        public Exception? Failure { get; private set; }

        /// <summary>The download is over (finished, failed or cancelled): the inner stream is the caller's again.</summary>
        public void Stop() => _stopped = true;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Count(() => inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_stopped || Failure is not null) return 0;
            try
            {
                var n = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                BytesRead += n;
                return n;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Failure = ex;
                return 0;
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        private int Count(Func<int> read)
        {
            if (_stopped || Failure is not null) return 0;
            try
            {
                var n = read();
                BytesRead += n;
                return n;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Failure = ex;
                return 0;
            }
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
