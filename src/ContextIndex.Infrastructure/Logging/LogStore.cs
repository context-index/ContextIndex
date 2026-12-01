// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Logging;

/// <summary>State of one stream of the log store (Administration → Logs).</summary>
public sealed record LogStreamStatus
{
    public required string Stream { get; init; }
    public required string Folder { get; init; }
    public string? ActiveFile { get; init; }
    public long TotalBytes { get; init; }
    public int Files { get; init; }
    public DateOnly? OldestDay { get; init; }
    /// <summary>The size cap was reached with "stop": new entries of the stream are not stored.</summary>
    public bool CapReached { get; init; }
    public long Dropped { get; init; }
}

public sealed record LogStoreStatus
{
    public bool Enabled { get; init; }
    /// <summary>The folder in use (the configured one, or the default folder after a fallback).</summary>
    public required string Folder { get; init; }
    public required string ConfiguredFolder { get; init; }
    /// <summary>The configured folder is not writable; entries go to <see cref="Folder"/> (or only to the console/service log).</summary>
    public bool FallbackActive { get; init; }
    public bool Writable { get; init; }
    public string? Error { get; init; }
    public long? FreeBytes { get; init; }
    public bool DiskLow { get; init; }
    public required IReadOnlyList<LogStreamStatus> Streams { get; init; }
}

/// <summary>
/// The persistent log store: a Microsoft.Extensions.Logging provider writing JSON Lines (one object per entry: time, level,
/// category, message, exception, event, trace/span/request id, user id, project, channel, scope values). Messages, exceptions and
/// values are redacted (<see cref="LogRedactor"/>). Files rotate daily and at a size, rotated files are compressed (.jsonl.gz). Audit
/// and identity entries also go to the security stream (its own folder, a SHA-256 hash chain). Nothing is deleted unless an
/// administrator set a retention or "delete oldest" (docs/OBSERVABILITY.md). Writing happens on one background thread through a
/// bounded queue; logging never blocks or throws. When the folder is not writable the store falls back to the default folder (and
/// otherwise to the console/service log only) and raises a warning in the notification bell.
/// </summary>
[ProviderAlias("LogStore")]
public sealed class LogStore : ILoggerProvider, ISupportExternalScope
{
    /// <summary>Categories whose entries also go to the security stream (the audit log writes one entry per audit event).</summary>
    public static readonly IReadOnlyList<string> SecurityCategories =
        ["ContextIndex.Modules.Identity.AuditLog", "Microsoft.AspNetCore.Identity", "ContextIndex.Web.Security", "ContextIndex.Security"];

    public const string FolderUnavailableKey = "system:logs.folder_unavailable";
    public const string StoreFullKey = "system:logs.store_full";
    public const string DiskLowKey = "system:logs.disk_low";
    private const int QueueCapacity = 50_000;
    private static readonly string ZeroHash = new('0', 64);

    // Full: TryWrite refuses the entry (counted as dropped) instead of blocking the caller; a flush marker waits for room.
    private readonly Channel<PendingEntry> queue = Channel.CreateBounded<PendingEntry>(new BoundedChannelOptions(QueueCapacity)
    {
        FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false,
    });
    private readonly ConcurrentQueue<(Action Action, TaskCompletionSource Done)> control = new();
    private readonly ConcurrentDictionary<string, StoreLogger> loggers = new(StringComparer.Ordinal);
    private readonly NotificationCenter? notifications;
    private readonly TimeProvider time;
    private readonly string defaultFolder;
    private readonly Thread writer;
    private readonly CancellationTokenSource stopping = new();
    private IExternalScopeProvider? scopes;
    private volatile LocalLogSettings settings;
    private volatile int minimumLevel;
    private long droppedByQueue;
    // Writer thread state.
    private readonly StreamWriterState app;
    private readonly StreamWriterState security;
    private string folder;
    private bool fallback;
    private string? error;
    private DateTime nextMaintenance = DateTime.MinValue;
    private DateTime nextRetry = DateTime.MinValue;
    private volatile LogStoreStatus? status;

    public LogStore(ObservabilityConfiguration configuration, NotificationCenter? notifications = null, TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        this.notifications = notifications;
        defaultFolder = configuration.DefaultLogDirectory;
        settings = configuration.Defaults().LocalLogs;
        minimumLevel = ObservabilityLogLevels.Ordinal(settings.MinimumLevel);
        folder = settings.Directory ?? defaultFolder;
        app = new StreamWriterState(LogStreams.Application);
        security = new StreamWriterState(LogStreams.Security);
        // A thread of its own: the loop waits and writes files synchronously, so it never takes (or waits for) a thread-pool thread that
        // serves requests, and disposing the store never waits for the thread pool either.
        writer = new Thread(() => Run(stopping.Token)) { IsBackground = true, Name = "ContextIndex log store" };
        writer.Start();
    }

    public LocalLogSettings Settings => settings;

    /// <summary>The configured folder (null setting: the default folder).</summary>
    public string ConfiguredFolder => settings.Directory ?? defaultFolder;

    public string DefaultFolder => defaultFolder;

    /// <summary>The latest status (updated by the writer at least every few seconds).</summary>
    public LogStoreStatus Status => status ?? new LogStoreStatus
    {
        Enabled = settings.Enabled, Folder = folder, ConfiguredFolder = ConfiguredFolder, Writable = true, Streams = [],
    };

    /// <summary>Applies new settings (folder, level, limits) on the writer thread.</summary>
    public Task ConfigureAsync(LocalLogSettings next)
    {
        var copy = next.Clone();
        return RunOnWriterAsync(() =>
        {
            var folderChanged = !string.Equals(copy.Directory ?? defaultFolder, ConfiguredFolder, StringComparison.OrdinalIgnoreCase) || copy.Enabled != settings.Enabled;
            settings = copy;
            minimumLevel = ObservabilityLogLevels.Ordinal(copy.MinimumLevel);
            app.CapReached = security.CapReached = false;
            if (folderChanged)
            {
                CloseAll();
                folder = ConfiguredFolder;
                fallback = false;
                error = null;
            }
            nextMaintenance = DateTime.MinValue;
        });
    }

    /// <summary>
    /// Writes every entry logged before the call and flushes the files (tests, readers, exports): a marker queues behind those entries, and the
    /// writer completes it once it reaches it, however many entries other threads log meanwhile.
    /// </summary>
    public async Task FlushAsync()
    {
        var marker = new PendingEntry { Category = "", Message = "", Flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        try
        {
            await queue.Writer.WriteAsync(marker);
        }
        catch (ChannelClosedException)
        {
            return; // Disposed: the writer has stopped.
        }
        await marker.Flushed.Task;
    }

    /// <summary>Closes the active files of <paramref name="stream"/> (rotation and compression) on the writer thread.</summary>
    public Task RotateAsync(string stream) => RunOnWriterAsync(() => Rotate(Writer(stream)));

    /// <summary>Runs <paramref name="action"/> on the writer thread while no file is written (deletion, rotation).</summary>
    public Task RunOnWriterAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        control.Enqueue((action, done));
        return writer.IsAlive ? done.Task : Task.CompletedTask;
    }

    /// <summary>The active file of a stream (readers open it shared).</summary>
    public string? ActivePath(string stream) => Writer(stream).Path;

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;

    public ILogger CreateLogger(string categoryName) => loggers.GetOrAdd(categoryName, name => new StoreLogger(this, name));

    // ---------------------------------------------------------------- capture (caller thread)

    private sealed class PendingEntry
    {
        public DateTimeOffset Timestamp;
        public LogLevel Level;
        public required string Category;
        public EventId EventId;
        public required string Message;
        public Exception? Exception;
        public string? TraceId;
        public string? SpanId;
        public List<KeyValuePair<string, object?>>? Scope;
        public List<KeyValuePair<string, object?>>? State;
        public bool App;
        public bool Security;
        /// <summary>A flush marker (<see cref="FlushAsync"/>), not an entry.</summary>
        public TaskCompletionSource? Flushed;
    }

    private sealed class StoreLogger(LogStore owner, string category) : ILogger
    {
        private readonly bool excluded = LogRedactor.IsExcluded(category);
        private readonly bool securityCategory = SecurityCategories.Any(c => category.StartsWith(c, StringComparison.Ordinal));

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner.scopes?.Push(state);

        public bool IsEnabled(LogLevel logLevel) =>
            !excluded && logLevel != LogLevel.None && owner.settings.Enabled
            && ((int)logLevel >= owner.minimumLevel || (securityCategory && logLevel >= LogLevel.Information));

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            string message;
            try { message = formatter(state, exception); }
            catch (Exception) { return; }
            var activity = Activity.Current;
            var entry = new PendingEntry
            {
                Timestamp = owner.time.GetUtcNow(), Level = logLevel, Category = category, EventId = eventId, Message = message, Exception = exception,
                TraceId = activity?.TraceId.ToHexString(), SpanId = activity?.SpanId.ToHexString(),
                App = (int)logLevel >= owner.minimumLevel, Security = securityCategory,
            };
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
                foreach (var pair in values)
                    if (pair.Key != "{OriginalFormat}") (entry.State ??= []).Add(pair);
            owner.scopes?.ForEachScope(static (scope, target) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                    foreach (var pair in pairs) (target.Scope ??= []).Add(pair);
            }, entry);
            if (!owner.queue.Writer.TryWrite(entry)) Interlocked.Increment(ref owner.droppedByQueue);
        }
    }

    // ---------------------------------------------------------------- writer thread

    private sealed class StreamWriterState(string stream)
    {
        public string Stream { get; } = stream;
        public FileStream? File;
        public string? Path;
        public DateOnly Day;
        public int Sequence;
        public long Size;
        public long TotalBytes;
        public bool CapReached;
        public long Dropped;
        public string PreviousHash = ZeroHash;
        public bool HashLoaded;
        public bool Dirty;

        public void Flush()
        {
            if (File is null || !Dirty) return;
            try { File.Flush(); } catch (IOException) { }
            Dirty = false;
        }
    }

    private StreamWriterState Writer(string stream) => stream == LogStreams.Security ? security : app;

    private void Run(CancellationToken token)
    {
        var buffer = new ArrayBufferWriter<byte>(4096);
        Task<bool>? wait = null;
        while (!token.IsCancellationRequested)
        {
            // Wakes for new entries, and at least twice a second for control actions, the status and maintenance.
            try
            {
                wait ??= queue.Reader.WaitToReadAsync(token).AsTask();
                if (wait.Wait(500)) wait = null;
            }
            catch (AggregateException) { break; }
            try
            {
                var written = 0;
                while (written < 5000 && queue.Reader.TryRead(out var entry))
                {
                    Process(entry, buffer);
                    written++;
                }
                app.Flush();
                security.Flush();
                RunControl();
                if (DateTime.UtcNow >= nextMaintenance) Maintain();
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }
        // Drain what is left at shutdown. Completing the queue first refuses later entries and lets a later flush return at once; every
        // marker still queued is completed, so no flush waits for a writer that has stopped.
        queue.Writer.TryComplete();
        while (queue.Reader.TryRead(out var entry))
        {
            try { Process(entry, buffer); }
            catch (Exception) { entry.Flushed?.TrySetResult(); }
        }
        try
        {
            RunControl();
            CloseAll(compress: false);
        }
        catch (Exception) { }
    }

    private void Process(PendingEntry entry, ArrayBufferWriter<byte> buffer)
    {
        if (entry.Flushed is { } flushed)
        {
            app.Flush();
            security.Flush();
            flushed.TrySetResult();
        }
        else Write(entry, buffer);
    }

    private void RunControl()
    {
        while (control.TryDequeue(out var item))
        {
            try
            {
                item.Action();
                item.Done.TrySetResult();
            }
            catch (Exception ex)
            {
                item.Done.TrySetException(ex);
            }
        }
    }

    private void Write(PendingEntry entry, ArrayBufferWriter<byte> buffer)
    {
        if (!settings.Enabled) return;
        if (entry.App) WriteTo(app, entry, buffer);
        if (entry.Security) WriteTo(security, entry, buffer);
    }

    private void WriteTo(StreamWriterState stream, PendingEntry entry, ArrayBufferWriter<byte> buffer)
    {
        if (stream.CapReached) { stream.Dropped++; return; }
        var day = DateOnly.FromDateTime(entry.Timestamp.UtcDateTime);
        if (stream.File is not null && (stream.Day != day || stream.Size >= (long)settings.MaxFileSizeMb * 1024 * 1024)) Rotate(stream);
        if (stream.File is null && !Open(stream, day)) { stream.Dropped++; return; }
        buffer.ResetWrittenCount();
        try
        {
            Serialize(entry, stream, buffer);
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException))
        {
            // An entry that cannot be serialized is counted as dropped; it neither stops the entries after it nor marks the folder as failing
            // (file errors of the security chain's state still do).
            stream.Dropped++;
            return;
        }
        try
        {
            stream.File!.Write(buffer.WrittenSpan);
            stream.Size += buffer.WrittenCount;
            stream.TotalBytes += buffer.WrittenCount;
            stream.Dirty = true;
        }
        catch (IOException ex)
        {
            // The share went away: close, fall back and retry later.
            Fail(stream, ex.Message);
            stream.Dropped++;
        }
    }

    private void Serialize(PendingEntry entry, StreamWriterState stream, ArrayBufferWriter<byte> buffer)
    {
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("ts", entry.Timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            json.WriteString("level", entry.Level.ToString());
            json.WriteString("category", entry.Category);
            json.WriteString("message", LogRedactor.Redact(entry.Message));
            if (entry.Exception is not null) json.WriteString("exception", LogRedactor.Redact(entry.Exception.ToString()));
            if (entry.EventId.Id != 0) json.WriteNumber("eventId", entry.EventId.Id);
            if (!string.IsNullOrEmpty(entry.EventId.Name)) json.WriteString("eventName", entry.EventId.Name);
            if (entry.TraceId is not null) json.WriteString("traceId", entry.TraceId);
            if (entry.SpanId is not null) json.WriteString("spanId", entry.SpanId);
            string? userId = null, projectId = null, channel = null, requestId = null;
            Dictionary<string, string?>? scope = null;
            if (entry.Scope is not null)
                foreach (var (key, value) in entry.Scope)
                {
                    var text = ValueText(value);
                    switch (key)
                    {
                        case LogScopeKeys.UserId: userId = text; break;
                        case LogScopeKeys.ProjectId: projectId = text; break;
                        case LogScopeKeys.Channel: channel = text; break;
                        case "RequestId": requestId = text; break;
                        case "TraceId" or "SpanId" or "ParentId" or "ConnectionId": break;
                        default:
                            if (key.Length <= 64) (scope ??= new Dictionary<string, string?>(StringComparer.Ordinal))[key] = text is null ? null : LogRedactor.RedactValue(key, text);
                            break;
                    }
                }
            if (requestId is not null) json.WriteString("requestId", requestId);
            json.WriteString("userId", userId ?? (channel is null ? null : "anonymous"));
            if (projectId is not null) json.WriteString("projectId", projectId);
            // Audit events carry their own channel (ui, api, mcp, cli, system) and credential (AuditContext): they win over the request scope.
            var auditChannel = stream.Stream == LogStreams.Security ? entry.State?.FirstOrDefault(s => s.Key == "Channel").Value as string : null;
            json.WriteString("channel", auditChannel ?? channel ?? "background");
            if (stream.Stream == LogStreams.Security && entry.State is not null)
            {
                foreach (var (key, value) in entry.State)
                {
                    var text = ValueText(value);
                    switch (key)
                    {
                        case "Action": json.WriteString("action", text); break;
                        case "Actor": json.WriteString("actor", text); break;
                        case "Target": json.WriteString("target", text is null ? null : LogRedactor.Redact(text)); break;
                        case "Success" when value is bool success: json.WriteBoolean("success", success); break;
                        case "Ip": json.WriteString("ip", text); break;
                        case "Credential" when text is not null: json.WriteString("credential", text); break;
                    }
                }
            }
            if (scope is { Count: > 0 })
            {
                json.WriteStartObject("scope");
                foreach (var (key, value) in scope) json.WriteString(key, value);
                json.WriteEndObject();
            }
            if (stream.Stream == LogStreams.Security)
            {
                EnsureChain(stream);
                json.WriteString("prev", stream.PreviousHash);
            }
            json.WriteEndObject();
        }
        if (stream.Stream == LogStreams.Security)
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(buffer.WrittenSpan));
            // Replace the closing brace by ,"hash":"…"} (SecurityChain.Verify recomputes the hash the same way).
            var withoutBrace = buffer.WrittenSpan[..^1].ToArray();
            buffer.ResetWrittenCount();
            buffer.Write(withoutBrace);
            buffer.Write(Encoding.UTF8.GetBytes(",\"hash\":\"" + hash + "\"}"));
            stream.PreviousHash = hash;
        }
        buffer.Write("\n"u8);
    }

    private static string? ValueText(object? value) => value switch
    {
        null => null,
        string s => s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    /// <summary>Loads the last hash of the security chain (state file, else the last line of the newest file).</summary>
    private void EnsureChain(StreamWriterState stream)
    {
        if (stream.HashLoaded) return;
        stream.HashLoaded = true;
        stream.PreviousHash = SecurityChain.LastHash(LogFiles.Folder(folder, LogStreams.Security)) ?? ZeroHash;
    }

    private bool Open(StreamWriterState stream, DateOnly day)
    {
        if (DateTime.UtcNow < nextRetry && error is not null && !fallback) return false;
        foreach (var candidate in Candidates())
        {
            try
            {
                var directory = LogFiles.Folder(candidate, stream.Stream);
                Directory.CreateDirectory(directory);
                var existing = LogFiles.List(candidate, stream.Stream, null);
                var sequence = existing.Where(f => f.Day == day).Select(f => f.Sequence).DefaultIfEmpty(0).Max() + 1;
                var path = Path.Combine(directory, LogFiles.BaseName(stream.Stream, day, sequence) + ".jsonl");
                stream.File = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 65536);
                stream.Path = path;
                stream.Day = day;
                stream.Sequence = sequence;
                stream.Size = 0;
                if (!string.Equals(candidate, folder, StringComparison.OrdinalIgnoreCase))
                {
                    folder = candidate;
                    stream.HashLoaded = false;
                }
                stream.TotalBytes = existing.Sum(f => f.Bytes);
                fallback = !string.Equals(candidate, ConfiguredFolder, StringComparison.OrdinalIgnoreCase);
                if (!fallback) { error = null; notifications?.Resolve(FolderUnavailableKey); }
                // Files of an earlier process that were never compressed.
                foreach (var leftover in existing.Where(f => !f.Compressed)) Compress(leftover.Path);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                error = ex.Message;
                Warn(FolderUnavailableKey, "Log folder not writable",
                    $"The log folder {candidate} is not writable ({ex.Message}). " + (string.Equals(candidate, defaultFolder, StringComparison.OrdinalIgnoreCase)
                        ? "Log entries go to the console or service log only." : "Log entries are written to the default folder " + defaultFolder + "."));
            }
        }
        nextRetry = DateTime.UtcNow.AddSeconds(60);
        return false;
    }

    private IEnumerable<string> Candidates()
    {
        yield return ConfiguredFolder;
        if (!string.Equals(ConfiguredFolder, defaultFolder, StringComparison.OrdinalIgnoreCase)) yield return defaultFolder;
    }

    private void Fail(StreamWriterState stream, string message)
    {
        error = message;
        try { stream.File?.Dispose(); } catch (IOException) { }
        stream.File = null;
        stream.Path = null;
        // The next entry tries the configured folder and then the default folder at once.
    }

    private void Rotate(StreamWriterState stream)
    {
        if (stream.File is null) return;
        var path = stream.Path!;
        try { stream.File.Flush(); stream.File.Dispose(); } catch (IOException) { }
        stream.File = null;
        stream.Path = null;
        Compress(path);
        if (stream.Stream == LogStreams.Security) SecurityChain.SaveLastHash(Path.GetDirectoryName(path)!, stream.PreviousHash);
    }

    /// <summary>Compresses a closed .jsonl file to .jsonl.gz (the original is deleted once the archive is complete).</summary>
    internal static void Compress(string path)
    {
        if (!File.Exists(path)) return;
        var target = path + ".gz";
        try
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var output = new FileStream(target + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
                input.CopyTo(gzip);
            File.Move(target + ".tmp", target, overwrite: true);
            File.Delete(path);
        }
        catch (IOException)
        {
            try { File.Delete(target + ".tmp"); } catch (IOException) { }
        }
    }

    private void CloseAll(bool compress = true)
    {
        foreach (var stream in new[] { app, security })
        {
            if (compress) Rotate(stream);
            else if (stream.File is not null)
            {
                try { stream.File.Flush(); stream.File.Dispose(); } catch (IOException) { }
                if (stream.Stream == LogStreams.Security && stream.Path is not null) SecurityChain.SaveLastHash(Path.GetDirectoryName(stream.Path)!, stream.PreviousHash);
                stream.File = null;
                stream.Path = null;
            }
            stream.HashLoaded = false;
        }
    }

    /// <summary>Retention, size caps, free space, a retry of the configured folder after a fallback, and the status.</summary>
    private void Maintain()
    {
        nextMaintenance = DateTime.UtcNow.AddSeconds(5);
        if (fallback && DateTime.UtcNow >= nextRetry)
        {
            nextRetry = DateTime.UtcNow.AddSeconds(60);
            if (IsWritable(ConfiguredFolder, out _)) { CloseAll(); folder = ConfiguredFolder; fallback = false; }
        }
        var streams = new List<LogStreamStatus>();
        foreach (var stream in new[] { app, security })
        {
            var retention = stream.Stream == LogStreams.Security ? settings.SecurityRetention : settings.Retention;
            var files = LogFiles.List(folder, stream.Stream, stream.Path);
            if (retention.RetentionDays > 0)
            {
                var cutoff = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-retention.RetentionDays);
                foreach (var old in files.Where(f => !f.Active && f.Day < cutoff).ToList())
                    if (TryDelete(old.Path)) files.Remove(old);
            }
            var total = files.Sum(f => f.Bytes);
            var cap = (long)retention.MaxTotalSizeMb * 1024 * 1024;
            if (cap > 0 && total >= cap)
            {
                if (retention.SizeCapAction == LogSizeCapActions.DeleteOldest)
                {
                    foreach (var old in files.Where(f => !f.Active).OrderBy(f => f.Day).ThenBy(f => f.Sequence).ToList())
                    {
                        if (total < cap * 9 / 10) break;
                        if (TryDelete(old.Path)) { total -= old.Bytes; files.Remove(old); }
                    }
                    stream.CapReached = false;
                }
                else
                {
                    if (!stream.CapReached) Rotate(stream);
                    stream.CapReached = true;
                }
            }
            else stream.CapReached = false;
            stream.TotalBytes = total;
            streams.Add(new LogStreamStatus
            {
                Stream = stream.Stream, Folder = LogFiles.Folder(folder, stream.Stream), ActiveFile = stream.Path, TotalBytes = total, Files = files.Count,
                OldestDay = files.Count == 0 ? null : files.Min(f => f.Day), CapReached = stream.CapReached,
                Dropped = stream.Dropped + (stream == app ? Interlocked.Read(ref droppedByQueue) : 0),
            });
        }
        if (streams.Any(s => s.CapReached))
            Warn(StoreFullKey, "Log store full",
                "The log size cap is reached (" + string.Join(", ", streams.Where(s => s.CapReached).Select(s => s.Stream)) +
                "): new entries are not stored, they still reach the console or service log. Raise the cap, delete old logs or choose \"delete oldest\".");
        else notifications?.Resolve(StoreFullKey);
        var free = DiskSpace.FreeBytes(folder);
        var diskLow = settings.DiskFreeWarningMb > 0 && free is { } bytes && bytes < (long)settings.DiskFreeWarningMb * 1024 * 1024;
        if (diskLow)
            Warn(DiskLowKey, "Little disk space for logs",
                string.Create(CultureInfo.InvariantCulture, $"Only {free / 1_048_576} MB are free on the volume of the log folder {folder} (warning below {settings.DiskFreeWarningMb} MB)."));
        else notifications?.Resolve(DiskLowKey);
        if (!fallback && error is null) notifications?.Resolve(FolderUnavailableKey);
        status = new LogStoreStatus
        {
            Enabled = settings.Enabled, Folder = folder, ConfiguredFolder = ConfiguredFolder, FallbackActive = fallback, Writable = error is null || fallback,
            Error = error, FreeBytes = free, DiskLow = diskLow, Streams = streams,
        };
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Warn(string key, string title, string message) => notifications?.Raise(key, new NotificationItem
    {
        Kind = key["system:".Length..], Severity = "warning", Title = title, Message = message, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        Occurrences = 1, Transient = true,
    });

    /// <summary>True when a file can be created and deleted in <paramref name="path"/> (the folder is created when missing).</summary>
    public static bool IsWritable(string path, out string? problem)
    {
        problem = null;
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, ".write-test-" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            problem = ex.Message;
            return false;
        }
    }

    public void Dispose()
    {
        if (stopping.IsCancellationRequested) return;
        stopping.Cancel();
        writer.Join(TimeSpan.FromSeconds(10));
        stopping.Dispose();
    }
}

/// <summary>Scope keys the request middleware sets (user, project, channel of a request).</summary>
public static class LogScopeKeys
{
    public const string UserId = "UserId";
    public const string ProjectId = "ProjectId";
    public const string Channel = "Channel";
}
