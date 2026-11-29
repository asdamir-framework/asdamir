// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Asdamir.Data.Audit;

/// <summary>What became of an entry handed to <see cref="CentralAuditSpool.Append"/>.</summary>
internal enum SpoolAppend
{
    /// <summary>The entry is on disk.</summary>
    Written,

    /// <summary>The spool is at its size cap; the entry was not written.</summary>
    Full,

    /// <summary>The disk refused the write; the entry was not written.</summary>
    Failed,
}

/// <summary>
/// The on-disk side of <see cref="CentralAuditForwarder"/>: every entry is appended to a file BEFORE the request
/// that produced it returns, and a file is deleted only after the control plane accepted every entry in it.
/// An entry therefore survives the process being killed, restarted or redeployed while the control plane is
/// unreachable — the next start delivers what is on disk.
///
/// <para><b>Layout.</b> One open file per process (<c>*.open</c>, held with an exclusive lock) that entries are
/// appended to, one JSON object per line. When it holds <see cref="EntriesPerFile"/> entries, or the delivery
/// loop asks for work, it is closed and renamed to <c>*.ndjson</c> — a sealed file, ready to deliver. Sealed
/// files are delivered oldest first.</para>
///
/// <para><b>After a kill.</b> The dead process leaves its <c>*.open</c> file behind. The operating system
/// released its lock, so the next start can open it exclusively, which is how it tells a dead process's file
/// from one a LIVE sibling process is still writing (two instances sharing a directory). A last line cut off
/// mid-write is skipped and reported; everything before it is delivered.</para>
///
/// <para><b>Delivered twice is harmless, lost is not.</b> A file is deleted after the whole file was accepted,
/// so a kill between two batches of one file re-sends the first batch on the next start. The control plane
/// stores an entry once per (app, event id), which is what makes that safe.</para>
///
/// <para><b>Durability bound.</b> A line is flushed to the operating system, not forced to the device: it
/// survives the process dying, not the machine losing power in the same instant.</para>
/// </summary>
internal sealed class CentralAuditSpool : IDisposable
{
    /// <summary>Most entries in one spool file. One ingest request carries at most 200.</summary>
    internal const int EntriesPerFile = 200;

    private const string Prefix = "central-audit-";
    private const string OpenExtension = ".open";
    private const string SealedExtension = ".ndjson";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory;
    private readonly long _maxBytes;
    private readonly ILogger _logger;
    private readonly object _gate = new();
    private readonly string _instance = Guid.NewGuid().ToString("N")[..8];

    private FileStream? _open;      // guarded by _gate
    private string? _openPath;      // guarded by _gate
    private int _openEntries;       // guarded by _gate
    private long _bytes;            // guarded by _gate — everything on disk that is still to be delivered
    private long _sequence;         // guarded by _gate
    private bool _disposed;         // guarded by _gate

    /// <summary>Creates the spool. Nothing touches the disk until <see cref="Recover"/> or <see cref="Append"/>.</summary>
    /// <param name="directory">Where the files live. Created on first use, readable by its owner only.</param>
    /// <param name="maxBytes">Size cap; beyond it <see cref="Append"/> answers <see cref="SpoolAppend.Full"/>.</param>
    /// <param name="logger">Receives disk problems.</param>
    internal CentralAuditSpool(string directory, long maxBytes, ILogger logger)
    {
        _directory = Path.GetFullPath(directory);
        _maxBytes = Math.Max(1, maxBytes);
        _logger = logger;
    }

    /// <summary>The spool's directory, as an absolute path.</summary>
    internal string Directory => _directory;

    /// <summary>
    /// Takes over what an earlier process left: seals every <c>*.open</c> file no live process holds, and counts
    /// the bytes waiting. Called once, before the delivery loop starts.
    /// </summary>
    /// <returns>How many files are waiting to be delivered.</returns>
    internal int Recover()
    {
        lock (_gate)
        {
            try
            {
                EnsureDirectory();
                foreach (var orphan in System.IO.Directory.GetFiles(_directory, Prefix + "*" + OpenExtension))
                {
                    if (!NobodyHolds(orphan)) continue; // a live sibling process is writing it
                    Seal(orphan);
                }
                var waiting = SealedFiles();
                // Everything on disk that is still to be delivered — including what this process has already
                // appended, in case an entry was written before the host called this.
                _bytes = waiting.Sum(f => new FileInfo(f).Length) + (_open?.Length ?? 0);
                return waiting.Count;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Central audit: the spool directory {Directory} could not be read.", _directory);
                return 0;
            }
        }
    }

    /// <summary>Appends one entry and flushes it to the operating system before returning.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Whether it is on disk, and if not, why.</returns>
    internal SpoolAppend Append(CentralAuditEntry entry)
    {
        var line = Utf8.GetBytes(JsonSerializer.Serialize(entry, Web) + "\n");
        lock (_gate)
        {
            if (_disposed) return SpoolAppend.Failed;
            if (_bytes + line.Length > _maxBytes) return SpoolAppend.Full;
            try
            {
                if (_open is null) OpenNew();
                _open!.Write(line);
                _open.Flush(flushToDisk: false); // to the OS: survives this process dying
                _bytes += line.Length;
                if (++_openEntries >= EntriesPerFile) SealOpen();
                return SpoolAppend.Written;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Central audit: an entry could not be written to the spool at {Directory}.", _directory);
                AbandonOpen();
                return SpoolAppend.Failed;
            }
        }
    }

    /// <summary>
    /// The oldest file waiting to be delivered and the entries in it, or <see langword="null"/> when nothing is
    /// waiting. With no sealed file left, the file being written is sealed and handed out.
    /// </summary>
    internal (string Path, IReadOnlyList<CentralAuditEntry> Entries)? Next()
    {
        lock (_gate)
        {
            if (_disposed) return null;
            try
            {
                if (!System.IO.Directory.Exists(_directory)) return null;
                var waiting = SealedFiles();
                if (waiting.Count == 0)
                {
                    if (_openEntries == 0) return null;
                    SealOpen();
                    waiting = SealedFiles();
                    if (waiting.Count == 0) return null;
                }
                var path = waiting[0];
                return (path, Read(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Central audit: the spool at {Directory} could not be read.", _directory);
                return null;
            }
        }
    }

    /// <summary>Removes a file whose entries have all been settled.</summary>
    /// <param name="path">A path <see cref="Next"/> returned.</param>
    internal void Delete(string path)
    {
        lock (_gate)
        {
            try
            {
                var length = new FileInfo(path).Length;
                File.Delete(path);
                _bytes = Math.Max(0, _bytes - length);
            }
            catch (FileNotFoundException) { /* a sibling process delivered and removed it */ }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left in place: it is delivered again on the next pass, and stored once.
                _logger.LogWarning(ex, "Central audit: the delivered spool file {File} could not be removed.", path);
            }
        }
    }

    /// <summary>How many entries are on disk, waiting. Reads the files; meant for the shutdown line and tests.</summary>
    internal int CountWaiting()
    {
        lock (_gate)
        {
            try
            {
                if (!System.IO.Directory.Exists(_directory)) return 0;
                _open?.Flush(flushToDisk: false);
                return SealedFiles().Sum(f => File.ReadLines(f).Count(l => l.Length > 0)) + _openEntries;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    /// <summary>Seals the file being written so the next start finds it ready, and closes it.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            try { SealOpen(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AbandonOpen(); // the next start seals it: nobody holds it any more
            }
        }
    }

    // ---- everything below runs under _gate ----

    private void OpenNew()
    {
        EnsureDirectory();
        var name = string.Create(CultureInfo.InvariantCulture,
            $"{Prefix}{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{_instance}-{++_sequence:D6}{OpenExtension}");
        _openPath = Path.Combine(_directory, name);
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None, // the lock IS the "a live process owns this" signal
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        _open = new FileStream(_openPath, options);
        _openEntries = 0;
    }

    private void SealOpen()
    {
        if (_open is null || _openPath is null) return;
        var path = _openPath;
        var entries = _openEntries;
        _open.Dispose();
        _open = null; _openPath = null; _openEntries = 0;
        if (entries == 0) File.Delete(path); else Seal(path);
    }

    private void AbandonOpen()
    {
        try { _open?.Dispose(); } catch (IOException) { /* already failing */ }
        _open = null; _openPath = null; _openEntries = 0;
    }

    private static void Seal(string openPath)
    {
        if (new FileInfo(openPath).Length == 0) { File.Delete(openPath); return; }
        File.Move(openPath, openPath[..^OpenExtension.Length] + SealedExtension, overwrite: false);
    }

    private List<string> SealedFiles()
    {
        var files = System.IO.Directory.GetFiles(_directory, Prefix + "*" + SealedExtension).ToList();
        files.Sort(StringComparer.Ordinal); // the name starts with the UTC time it was opened
        return files;
    }

    private IReadOnlyList<CentralAuditEntry> Read(string path)
    {
        var entries = new List<CentralAuditEntry>();
        var number = 0;
        foreach (var line in File.ReadLines(path, Utf8))
        {
            number++;
            if (line.Length == 0) continue;
            try
            {
                if (JsonSerializer.Deserialize<CentralAuditEntry>(line, Web) is { } entry) entries.Add(entry);
            }
            catch (JsonException)
            {
                // The process died in the middle of this line. What it had of the entry is all there is.
                _logger.LogError(
                    "Central audit: line {Line} of spool file {File} is incomplete (the process stopped while writing it) "
                    + "and cannot be delivered. Its content: {Content}", number, path, line);
            }
        }
        return entries;
    }

    private void EnsureDirectory()
    {
        if (System.IO.Directory.Exists(_directory)) return;
        if (OperatingSystem.IsWindows()) System.IO.Directory.CreateDirectory(_directory);
        else System.IO.Directory.CreateDirectory(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static bool NobodyHolds(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
