// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ContextIndex.Infrastructure.Logging;

/// <summary>Filters of the log viewer, the exports and the e-mail.</summary>
public sealed record LogQuery
{
    public string Stream { get; init; } = LogStreams.Application;
    /// <summary>Full text (message, exception, category and values; case-insensitive).</summary>
    public string? Text { get; init; }
    /// <summary>Lowest level shown (Trace … Critical).</summary>
    public string? MinLevel { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    /// <summary>Category prefix ("ContextIndex.Modules.Indexing").</summary>
    public string? Category { get; init; }
    public string? TraceId { get; init; }
    public string? RequestId { get; init; }
    public string? UserId { get; init; }
    public string? ProjectId { get; init; }
    public string? Channel { get; init; }
}

/// <summary>A page of entries, newest first; <see cref="Next"/> continues with older entries.</summary>
public sealed record LogPage(IReadOnlyList<LogEntry> Entries, string? Next, bool Truncated, long ScannedLines);

/// <summary>
/// Reads the log store without loading it: files are visited newest first (skipped by their day when a time range is set), lines are
/// streamed (compressed files through GZip), cheap byte checks run before an entry is parsed, and only one page of matches is kept
/// per file. A query stops after a scan budget and returns a cursor to continue.
/// </summary>
public sealed class LogStoreReader(LogStore store)
{
    public const int MaxPageSize = 500;
    private const long ScanBudgetLines = 3_000_000;
    private static readonly TimeSpan ScanBudgetTime = TimeSpan.FromSeconds(8);

    public LogStore Store => store;

    public IReadOnlyList<LogFileInfo> Files(string stream) => LogFiles.List(store.Status.Folder, stream, store.ActivePath(stream));

    public LogPage Query(LogQuery query, string? cursor, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var matcher = new Matcher(query);
        var (cursorFile, cursorLine) = ParseCursor(cursor);
        var entries = new List<LogEntry>();
        long scanned = 0;
        var watch = Stopwatch.StartNew();
        var files = Files(query.Stream);
        var started = cursorFile is null;
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var name = BaseName(file.Name);
            if (!started)
            {
                if (name != cursorFile) continue;
                started = true;
            }
            if (!matcher.DayMayMatch(file.Day)) continue;
            if (scanned > ScanBudgetLines || watch.Elapsed > ScanBudgetTime)
                return new LogPage(entries, Cursor(name, long.MaxValue), true, scanned);
            var limit = name == cursorFile ? cursorLine : long.MaxValue;
            var remaining = pageSize - entries.Count;
            var ring = new Queue<LogEntry>(remaining);
            foreach (var line in ReadLines(file.Path, file.Compressed))
            {
                if (line.Number >= limit) break;
                scanned++;
                if (!matcher.Prefilter(line.Bytes.Span)) continue;
                var entry = LogEntry.Parse(line.Bytes.Span, name, line.Number);
                if (entry is null || !matcher.Matches(entry)) continue;
                if (ring.Count == remaining) ring.Dequeue();
                ring.Enqueue(entry);
            }
            entries.AddRange(ring.Reverse());
            if (entries.Count >= pageSize)
            {
                var last = entries[^1];
                var more = last.Line > 1 || i < files.Count - 1;
                return new LogPage(entries, more ? Cursor(last.File, last.Line) : null, false, scanned);
            }
        }
        return new LogPage(entries, null, false, scanned);
    }

    /// <summary>Entries newer than <paramref name="afterCursor"/> (live tail), newest first, at most <paramref name="max"/>.</summary>
    public (IReadOnlyList<LogEntry> Entries, string? Latest) Newer(LogQuery query, string? afterCursor, int max = MaxPageSize)
    {
        var matcher = new Matcher(query);
        var (afterFile, afterLine) = ParseCursor(afterCursor);
        var files = Files(query.Stream);
        var newer = new List<LogEntry>();
        string? latest = afterCursor;
        foreach (var file in files)
        {
            var name = BaseName(file.Name);
            var isCursorFile = name == afterFile;
            if (afterFile is not null && string.CompareOrdinal(name, afterFile) < 0) break;
            var ring = new Queue<LogEntry>(max);
            long lastLine = -1;
            foreach (var line in ReadLines(file.Path, file.Compressed))
            {
                lastLine = line.Number;
                if (isCursorFile && line.Number <= afterLine) continue;
                if (!matcher.Prefilter(line.Bytes.Span)) continue;
                var entry = LogEntry.Parse(line.Bytes.Span, name, line.Number);
                if (entry is null || !matcher.Matches(entry)) continue;
                if (ring.Count == max) ring.Dequeue();
                ring.Enqueue(entry);
            }
            if (latest == afterCursor && lastLine >= 0) latest = Cursor(name, lastLine);
            newer.AddRange(ring.Reverse());
            if (isCursorFile || afterFile is null) break;
        }
        return (newer.Take(max).ToList(), latest);
    }

    /// <summary>All matching entries, newest first, at most <paramref name="max"/>.</summary>
    public IEnumerable<LogEntry> Export(LogQuery query, int max)
    {
        string? cursor = null;
        var count = 0;
        do
        {
            var page = Query(query, cursor, MaxPageSize);
            foreach (var entry in page.Entries)
            {
                if (count++ >= max) yield break;
                yield return entry;
            }
            cursor = page.Next;
        }
        while (cursor is not null);
    }

    /// <summary>Writes a ZIP of the whole files of <paramref name="stream"/> whose day lies in [from, to]; returns the number of files.</summary>
    public int WriteFilesZip(string stream, DateOnly? from, DateOnly? to, Stream output)
    {
        var count = 0;
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var file in Files(stream).Where(f => (from is null || f.Day >= from) && (to is null || f.Day <= to)).OrderBy(f => f.Day).ThenBy(f => f.Sequence))
        {
            var entry = zip.CreateEntry(file.Name, file.Compressed ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            using var target = entry.Open();
            using var source = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            source.CopyTo(target);
            count++;
        }
        return count;
    }

    public static string Cursor(string file, long line) => file + ":" + line.ToString(CultureInfo.InvariantCulture);

    private static (string? File, long Line) ParseCursor(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor)) return (null, long.MaxValue);
        var index = cursor.LastIndexOf(':');
        return index > 0 && long.TryParse(cursor[(index + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var line)
            ? (cursor[..index], line) : (null, long.MaxValue);
    }

    internal static string BaseName(string fileName) => fileName[..fileName.IndexOf(".jsonl", StringComparison.Ordinal)];

    public readonly record struct Line(long Number, ReadOnlyMemory<byte> Bytes);

    /// <summary>Streams the lines of a log file (shared read; the active file may grow meanwhile). Line numbers start at 1.</summary>
    public static IEnumerable<Line> ReadLines(string path, bool compressed)
    {
        Stream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }
        using (stream)
        {
            Stream source = compressed ? new GZipStream(stream, CompressionMode.Decompress) : stream;
            using (source)
            {
                var buffer = new byte[65536];
                var pending = new MemoryStream();
                long number = 0;
                while (true)
                {
                    int read;
                    try { read = source.Read(buffer, 0, buffer.Length); }
                    catch (InvalidDataException) { break; }
                    if (read == 0) break;
                    var start = 0;
                    for (var i = 0; i < read; i++)
                    {
                        if (buffer[i] != (byte)'\n') continue;
                        ReadOnlyMemory<byte> bytes;
                        if (pending.Length > 0)
                        {
                            pending.Write(buffer, start, i - start);
                            bytes = pending.ToArray();
                            pending.SetLength(0);
                        }
                        else bytes = buffer.AsSpan(start, i - start).ToArray();
                        start = i + 1;
                        if (bytes.Length == 0) continue;
                        yield return new Line(++number, bytes);
                    }
                    if (start < read) pending.Write(buffer, start, read - start);
                }
                // An unterminated last line is being written: it is read with the next query.
            }
        }
    }

    /// <summary>Cheap byte checks first, exact checks on the parsed entry.</summary>
    private sealed class Matcher(LogQuery query)
    {
        private readonly int minLevel = query.MinLevel is null ? 0 : Modules.Monitoring.Observability.ObservabilityLogLevels.Ordinal(query.MinLevel);
        private readonly byte[]?[] needles = new[] { query.TraceId, query.RequestId, query.UserId, query.ProjectId }
            .Select(v => string.IsNullOrWhiteSpace(v) ? null : Encoding.UTF8.GetBytes(v.Trim())).ToArray();
        private readonly string? text = string.IsNullOrWhiteSpace(query.Text) ? null : query.Text.Trim();

        public bool DayMayMatch(DateOnly day) =>
            (query.From is null || day >= DateOnly.FromDateTime(query.From.Value.UtcDateTime)) && (query.To is null || day <= DateOnly.FromDateTime(query.To.Value.UtcDateTime));

        public bool Prefilter(ReadOnlySpan<byte> line)
        {
            foreach (var needle in needles)
                if (needle is not null && line.IndexOf(needle) < 0) return false;
            return text is null || Encoding.UTF8.GetString(line).Contains(text, StringComparison.OrdinalIgnoreCase);
        }

        public bool Matches(LogEntry entry)
        {
            if (minLevel > 0 && Modules.Monitoring.Observability.ObservabilityLogLevels.Ordinal(entry.Level) < minLevel) return false;
            if (query.From is { } from && entry.Timestamp < from) return false;
            if (query.To is { } to && entry.Timestamp > to) return false;
            if (!string.IsNullOrWhiteSpace(query.Category) && !entry.Category.StartsWith(query.Category.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrWhiteSpace(query.TraceId) && !string.Equals(entry.TraceId, query.TraceId.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrWhiteSpace(query.RequestId) && !string.Equals(entry.RequestId, query.RequestId.Trim(), StringComparison.Ordinal)) return false;
            if (!string.IsNullOrWhiteSpace(query.UserId) && !string.Equals(entry.UserId, query.UserId.Trim(), StringComparison.Ordinal)
                && !string.Equals(entry.Actor, query.UserId.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrWhiteSpace(query.ProjectId) && !string.Equals(entry.ProjectId, query.ProjectId.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrWhiteSpace(query.Channel) && !string.Equals(entry.Channel, query.Channel.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }
}
