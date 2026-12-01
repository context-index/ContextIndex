// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;

using System.Text.Json;

namespace ContextIndex.Infrastructure.Logging;

/// <summary>The two streams of the log store.</summary>
public static class LogStreams
{
    /// <summary>The application log (every category at or above the minimum level).</summary>
    public const string Application = "app";
    /// <summary>The security log (audit events, sign-in and identity messages; its own folder, retention and hash chain).</summary>
    public const string Security = "security";

    public static bool IsValid(string? value) => value is Application or Security;
}

/// <summary>One stored log entry (a line of a JSON Lines file).</summary>
public sealed record LogEntry
{
    public DateTimeOffset Timestamp { get; init; }
    public string Level { get; init; } = "Information";
    public string Category { get; init; } = "";
    public string Message { get; init; } = "";
    public string? Exception { get; init; }
    public int EventId { get; init; }
    public string? EventName { get; init; }
    public string? TraceId { get; init; }
    public string? SpanId { get; init; }
    public string? RequestId { get; init; }
    /// <summary>The signed-in user's id, or "anonymous".</summary>
    public string? UserId { get; init; }
    public string? ProjectId { get; init; }
    /// <summary>ui, api, mcp, oauth, health or background.</summary>
    public string? Channel { get; init; }
    public IReadOnlyDictionary<string, string?> Scope { get; init; } = new Dictionary<string, string?>();
    // Security entries (audit events).
    public string? Action { get; init; }
    public string? Actor { get; init; }
    public string? Target { get; init; }
    public bool? Success { get; init; }
    public string? IpAddress { get; init; }
    /// <summary>The credential of an audited action other than a sign-in session ("apikey:&lt;id&gt;", "oauth:&lt;client&gt;").</summary>
    public string? Credential { get; init; }
    public string? Hash { get; init; }
    public string? PreviousHash { get; init; }
    /// <summary>File and line of the entry (identifies it in the viewer).</summary>
    public string File { get; init; } = "";
    public long Line { get; init; }

    internal static LogEntry? Parse(ReadOnlySpan<byte> line, string file, long lineNumber)
    {
        try
        {
            var reader = new Utf8JsonReader(line);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? S(string name) => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            var scope = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (root.TryGetProperty("scope", out var s) && s.ValueKind == JsonValueKind.Object)
                foreach (var property in s.EnumerateObject()) scope[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.GetRawText();
            return new LogEntry
            {
                Timestamp = root.TryGetProperty("ts", out var ts) && ts.TryGetDateTimeOffset(out var at) ? at : DateTimeOffset.MinValue,
                Level = S("level") ?? "Information", Category = S("category") ?? "", Message = S("message") ?? "", Exception = S("exception"),
                EventId = root.TryGetProperty("eventId", out var id) && id.TryGetInt32(out var eventId) ? eventId : 0, EventName = S("eventName"),
                TraceId = S("traceId"), SpanId = S("spanId"), RequestId = S("requestId"), UserId = S("userId"), ProjectId = S("projectId"), Channel = S("channel"),
                Scope = scope, Action = S("action"), Actor = S("actor"), Target = S("target"),
                Success = root.TryGetProperty("success", out var ok) && ok.ValueKind is JsonValueKind.True or JsonValueKind.False ? ok.GetBoolean() : null,
                IpAddress = S("ip"), Credential = S("credential"), Hash = S("hash"), PreviousHash = S("prev"), File = file, Line = lineNumber,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>A file of the log store.</summary>
public sealed record LogFileInfo(string Name, string Path, string Stream, DateOnly Day, int Sequence, long Bytes, bool Compressed, bool Active, DateTimeOffset LastWrite);

/// <summary>
/// File layout: <c>&lt;folder&gt;/contextindex-yyyyMMdd-NNN.jsonl</c> (the active file), rotated files compressed to <c>.jsonl.gz</c>; the
/// security log in <c>&lt;folder&gt;/security/security-yyyyMMdd-NNN.jsonl[.gz]</c>. Every file holds entries of one UTC day.
/// </summary>
public static class LogFiles
{
    public const string ApplicationPrefix = "contextindex";
    public const string SecurityPrefix = "security";
    public const string SecurityFolder = "security";

    public static string Prefix(string stream) => stream == LogStreams.Security ? SecurityPrefix : ApplicationPrefix;

    public static string Folder(string root, string stream) => stream == LogStreams.Security ? System.IO.Path.Combine(root, SecurityFolder) : root;

    public static string BaseName(string stream, DateOnly day, int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix(stream)}-{day:yyyyMMdd}-{sequence:000}");

    /// <summary>Parses "prefix-yyyyMMdd-NNN.jsonl[.gz]".</summary>
    public static bool TryParse(string fileName, string stream, out DateOnly day, out int sequence, out bool compressed)
    {
        day = default;
        sequence = 0;
        compressed = fileName.EndsWith(".jsonl.gz", StringComparison.Ordinal);
        if (!compressed && !fileName.EndsWith(".jsonl", StringComparison.Ordinal)) return false;
        var name = fileName[..fileName.IndexOf(".jsonl", StringComparison.Ordinal)];
        var prefix = Prefix(stream) + "-";
        if (!name.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var parts = name[prefix.Length..].Split('-');
        return parts.Length == 2
               && DateOnly.TryParseExact(parts[0], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)
               && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out sequence);
    }

    /// <summary>The files of a stream, newest first.</summary>
    public static List<LogFileInfo> List(string root, string stream, string? activePath)
    {
        var folder = Folder(root, stream);
        var result = new List<LogFileInfo>();
        if (!Directory.Exists(folder)) return result;
        foreach (var path in Directory.EnumerateFiles(folder, Prefix(stream) + "-*.jsonl*"))
        {
            var name = System.IO.Path.GetFileName(path);
            if (!TryParse(name, stream, out var day, out var sequence, out var compressed)) continue;
            try
            {
                var info = new FileInfo(path);
                result.Add(new LogFileInfo(name, path, stream, day, sequence, info.Length, compressed,
                    activePath is not null && string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(activePath), StringComparison.OrdinalIgnoreCase),
                    info.LastWriteTimeUtc));
            }
            catch (IOException) { }
        }
        return result.OrderByDescending(f => f.Day).ThenByDescending(f => f.Sequence).ThenBy(f => f.Compressed).ToList();
    }
}
