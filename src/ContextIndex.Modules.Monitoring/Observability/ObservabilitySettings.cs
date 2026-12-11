// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Diagnostics;

namespace ContextIndex.Modules.Monitoring.Observability;

/// <summary>OTLP transport protocols.</summary>
public static class OtlpProtocols
{
    public const string Grpc = "grpc";
    public const string HttpProtobuf = "http/protobuf";

    public static bool IsValid(string? value) => value is Grpc or HttpProtobuf;

    /// <summary>Normalizes the values of <c>OTEL_EXPORTER_OTLP_PROTOCOL</c> (grpc, http/protobuf); null for anything else.</summary>
    public static string? Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "grpc" => Grpc,
        "http/protobuf" or "http" or "httpprotobuf" => HttpProtobuf,
        _ => null,
    };
}

/// <summary>Log levels offered in the settings (names of <c>Microsoft.Extensions.Logging.LogLevel</c>).</summary>
public static class ObservabilityLogLevels
{
    public static readonly IReadOnlyList<string> All = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];

    public static bool IsValid(string? value) => value is not null && All.Contains(value);

    /// <summary>0 (Trace) … 5 (Critical); Information for unknown values.</summary>
    public static int Ordinal(string? value) => value is null ? 2 : All.ToList().IndexOf(value) is >= 0 and var i ? i : 2;
}

/// <summary>What happens when a log stream reaches its size cap.</summary>
public static class LogSizeCapActions
{
    /// <summary>Stop writing that stream and warn (default): nothing is deleted; new entries still reach the console/service log.</summary>
    public const string Stop = "stop";
    /// <summary>Delete the oldest files (only when an administrator chooses it explicitly).</summary>
    public const string DeleteOldest = "delete-oldest";

    public static bool IsValid(string? value) => value is Stop or DeleteOldest;
}

/// <summary>Retention and size limits of one log stream. Defaults: keep forever, no size cap (only rotation and compression).</summary>
public sealed class LogRetentionSettings
{
    /// <summary>Files older than this many days are deleted; 0 (default): keep forever.</summary>
    public int RetentionDays { get; set; }
    /// <summary>Size cap of the stream's files in MB; 0 (default): no cap.</summary>
    public int MaxTotalSizeMb { get; set; }
    /// <summary><see cref="LogSizeCapActions"/> when the cap is reached.</summary>
    public string SizeCapAction { get; set; } = LogSizeCapActions.Stop;

    /// <summary>True when files can be deleted automatically (a retention or "delete oldest").</summary>
    public bool AutoDeletes => RetentionDays > 0 || (MaxTotalSizeMb > 0 && SizeCapAction == LogSizeCapActions.DeleteOldest);

    public LogRetentionSettings Clone() => (LogRetentionSettings)MemberwiseClone();
}

/// <summary>
/// The local log store (on by default): JSON Lines files in a folder, rotated daily or by size and compressed. Nothing is deleted
/// automatically unless an administrator sets a retention or "delete oldest" for a size cap (docs/OBSERVABILITY.md).
/// </summary>
public sealed class LocalLogSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>Folder of the log files (local, mapped drive or UNC share); null: <c>&lt;data directory&gt;/logs</c>.</summary>
    public string? Directory { get; set; }
    public string MinimumLevel { get; set; } = "Information";
    /// <summary>A file is rotated (and compressed) at this size, and at least once a day.</summary>
    public int MaxFileSizeMb { get; set; } = 32;
    /// <summary>A warning is raised when the log folder's volume has less free space (MB); 0: off.</summary>
    public int DiskFreeWarningMb { get; set; } = 2048;
    /// <summary>The application log.</summary>
    public LogRetentionSettings Retention { get; set; } = new();
    /// <summary>The security log (folder <c>security</c>; its own limits, same defaults).</summary>
    public LogRetentionSettings SecurityRetention { get; set; } = new();

    public const int MinTotalSizeMb = 16;
    public const int MaxTotalSizeLimitMb = 1_048_576;

    public LocalLogSettings Clone()
    {
        var copy = (LocalLogSettings)MemberwiseClone();
        copy.Retention = (Retention ?? new LogRetentionSettings()).Clone();
        copy.SecurityRetention = (SecurityRetention ?? new LogRetentionSettings()).Clone();
        return copy;
    }
}

/// <summary>
/// Administrator settings of the telemetry export and the log store (Administration → Observability; settings row
/// <c>observability</c>). Changes apply at once without a restart. Precedence (docs/OBSERVABILITY.md): settings saved in the
/// dashboard win; before the first save the <c>ContextIndex:Observability</c> configuration (appsettings.json, environment)
/// applies; an empty endpoint, protocol or header list falls back to the standard <c>OTEL_EXPORTER_OTLP_*</c> variables.
/// </summary>
public sealed class ObservabilitySettings
{
    /// <summary>Send telemetry to an OpenTelemetry (OTLP) endpoint. Without an endpoint (here or in OTEL_EXPORTER_OTLP_ENDPOINT) nothing is sent.</summary>
    public bool ExportEnabled { get; set; } = true;
    /// <summary>OTLP endpoint (gRPC: <c>http://host:4317</c>; HTTP: the base URL, <c>/v1/metrics</c> etc. are appended).</summary>
    public string? Endpoint { get; set; }
    /// <summary><see cref="OtlpProtocols"/>; null: OTEL_EXPORTER_OTLP_PROTOCOL or gRPC.</summary>
    public string? Protocol { get; set; }
    /// <summary>Names of the headers stored encrypted (their values are never shown again).</summary>
    public List<string> HeaderNames { get; set; } = [];
    /// <summary>Seconds between metric exports (1-60).</summary>
    public int ExportIntervalSeconds { get; set; } = 10;
    public bool MetricsEnabled { get; set; } = true;
    /// <summary>Selected metric sets (<see cref="TelemetryCatalog"/>); missing ids use the catalog default.</summary>
    public Dictionary<string, bool> Metrics { get; set; } = new(StringComparer.Ordinal);
    public bool TracesEnabled { get; set; } = true;
    /// <summary>Share of traces sampled (0.01-1).</summary>
    public double TraceSampleRatio { get; set; } = 1;
    public bool LogsEnabled { get; set; }
    public string LogMinimumLevel { get; set; } = "Information";
    /// <summary>Adds <c>user.name</c> to HTTP API, MCP and chat metrics (off: project ids only).</summary>
    public bool IncludeUserNames { get; set; }
    public LocalLogSettings LocalLogs { get; set; } = new();

    public const int MinExportIntervalSeconds = 1;
    public const int MaxExportIntervalSeconds = 60;

    public bool IsSetEnabled(string id) =>
        MetricsEnabled && (Metrics.TryGetValue(id, out var on) ? on : TelemetryCatalog.Sets.FirstOrDefault(s => s.Id == id)?.EnabledByDefault ?? true);

    public ObservabilitySettings Clone()
    {
        var copy = (ObservabilitySettings)MemberwiseClone();
        copy.HeaderNames = [.. HeaderNames];
        copy.Metrics = new Dictionary<string, bool>(Metrics, StringComparer.Ordinal);
        copy.LocalLogs = (LocalLogs ?? new LocalLogSettings()).Clone();
        return copy;
    }

    /// <summary>Field → user-facing English message (the service validates again; the UI shows localized texts).</summary>
    public IReadOnlyDictionary<string, string> Validate()
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        Endpoint = string.IsNullOrWhiteSpace(Endpoint) ? null : Endpoint.Trim();
        if (Endpoint is not null && EndpointError(Endpoint) is { } endpointError) errors[nameof(Endpoint)] = endpointError;
        Protocol = string.IsNullOrWhiteSpace(Protocol) ? null : OtlpProtocols.Normalize(Protocol) ?? Protocol;
        if (Protocol is not null && !OtlpProtocols.IsValid(Protocol)) errors[nameof(Protocol)] = "The protocol must be grpc or http/protobuf.";
        if (ExportIntervalSeconds is < MinExportIntervalSeconds or > MaxExportIntervalSeconds)
            errors[nameof(ExportIntervalSeconds)] = $"The export interval must be between {MinExportIntervalSeconds} and {MaxExportIntervalSeconds} seconds.";
        if (double.IsNaN(TraceSampleRatio) || TraceSampleRatio is < 0.01 or > 1) errors[nameof(TraceSampleRatio)] = "The trace sample ratio must be between 1% and 100%.";
        if (!ObservabilityLogLevels.IsValid(LogMinimumLevel)) errors[nameof(LogMinimumLevel)] = "Unknown log level.";
        Metrics = new Dictionary<string, bool>((Metrics ?? []).Where(m => TelemetryCatalog.IsKnownSet(m.Key)), StringComparer.Ordinal);
        HeaderNames = (HeaderNames ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        LocalLogs ??= new LocalLogSettings();
        LocalLogs.Directory = string.IsNullOrWhiteSpace(LocalLogs.Directory) ? null : LocalLogs.Directory.Trim();
        if (LocalLogs.Directory is { } directory && (directory.Length > 400 || directory.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathFullyQualified(directory)))
            errors["LocalLogs.Directory"] = "The log folder must be an absolute path (local folder, mapped drive or UNC share).";
        if (LocalLogs.MaxFileSizeMb is < 1 or > 1024) errors["LocalLogs.MaxFileSizeMb"] = "The file size must be between 1 MB and 1024 MB.";
        if (LocalLogs.DiskFreeWarningMb is < 0 or > 10_485_760) errors["LocalLogs.DiskFreeWarningMb"] = "The free space warning must be between 0 (off) and 10 TB.";
        if (!ObservabilityLogLevels.IsValid(LocalLogs.MinimumLevel)) errors["LocalLogs.MinimumLevel"] = "Unknown log level.";
        LocalLogs.Retention ??= new LogRetentionSettings();
        LocalLogs.SecurityRetention ??= new LogRetentionSettings();
        ValidateRetention(LocalLogs.Retention, "LocalLogs.Retention", LocalLogs.MaxFileSizeMb, errors);
        ValidateRetention(LocalLogs.SecurityRetention, "LocalLogs.SecurityRetention", LocalLogs.MaxFileSizeMb, errors);
        return errors;
    }

    private static void ValidateRetention(LogRetentionSettings retention, string prefix, int fileSizeMb, Dictionary<string, string> errors)
    {
        if (retention.RetentionDays is < 0 or > 36_500) errors[prefix + ".RetentionDays"] = "The retention must be between 0 (keep forever) and 36500 days.";
        if (retention.MaxTotalSizeMb != 0 && (retention.MaxTotalSizeMb < LocalLogSettings.MinTotalSizeMb || retention.MaxTotalSizeMb > LocalLogSettings.MaxTotalSizeLimitMb))
            errors[prefix + ".MaxTotalSizeMb"] = $"The size cap must be 0 (none) or between {LocalLogSettings.MinTotalSizeMb} MB and 1 TB.";
        else if (retention.MaxTotalSizeMb != 0 && retention.MaxTotalSizeMb < fileSizeMb)
            errors[prefix + ".MaxTotalSizeMb"] = "The size cap must not be smaller than one file.";
        if (!LogSizeCapActions.IsValid(retention.SizeCapAction)) errors[prefix + ".SizeCapAction"] = "Unknown size cap action.";
    }

    /// <summary>True when <paramref name="after"/> lets the log store delete files automatically where <paramref name="before"/> did not.</summary>
    public static bool EnablesAutoDelete(ObservabilitySettings before, ObservabilitySettings after) =>
        (!before.LocalLogs.Retention.AutoDeletes && after.LocalLogs.Retention.AutoDeletes)
        || (!before.LocalLogs.SecurityRetention.AutoDeletes && after.LocalLogs.SecurityRetention.AutoDeletes);

    /// <summary>Null when <paramref name="endpoint"/> is a usable OTLP endpoint.</summary>
    public static string? EndpointError(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host))
            return "The endpoint must be an http:// or https:// URL.";
        if (!string.IsNullOrEmpty(uri.UserInfo)) return "Put credentials into the headers, not into the endpoint URL.";
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return "The endpoint must not have a query string.";
        return endpoint.Length > 500 ? "The endpoint is too long." : null;
    }

    /// <summary>"Name: old → new; …" of changed settings (audit log; contains no secrets), or null when nothing changed.</summary>
    public static string? DescribeChanges(ObservabilitySettings before, ObservabilitySettings after)
    {
        var left = Flatten(JsonSerializer.SerializeToNode(before, ObservabilityJson.Options));
        var right = Flatten(JsonSerializer.SerializeToNode(after, ObservabilityJson.Options));
        // Header values are never part of the settings; their names are not secret.
        var changes = right.Keys.Union(left.Keys).Where(k => !Equals(left.GetValueOrDefault(k), right.GetValueOrDefault(k))).Order(StringComparer.Ordinal)
            .Select(k => $"{k}: {left.GetValueOrDefault(k) ?? "null"} → {right.GetValueOrDefault(k) ?? "null"}").ToList();
        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    private static Dictionary<string, string?> Flatten(JsonNode? node, string prefix = "", Dictionary<string, string?>? into = null)
    {
        into ??= new Dictionary<string, string?>(StringComparer.Ordinal);
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj) Flatten(value, prefix.Length == 0 ? key : prefix + "." + key, into);
                break;
            case JsonArray array:
                into[prefix] = string.Join(",", array.Select(a => a?.ToString()));
                break;
            default:
                into[prefix] = node?.ToString();
                break;
        }
        return into;
    }
}

internal static class ObservabilityJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

/// <summary>Configuration inputs of the observability settings (read once at startup; never secrets in logs or the UI).</summary>
public sealed record ObservabilityConfiguration
{
    /// <summary>The <c>ContextIndex:Observability</c> section (null when absent): the settings until an administrator saves them.</summary>
    public ObservabilitySettings? Configured { get; init; }
    public string? OtlpEndpoint { get; init; }
    public string? OtlpProtocol { get; init; }
    /// <summary>OTEL_EXPORTER_OTLP_HEADERS (secret; only passed to the exporter).</summary>
    public string? OtlpHeaders { get; init; }
    public int? OtlpMetricExportIntervalMs { get; init; }
    public string ServiceName { get; init; } = "contextindex";
    /// <summary>OTEL_RESOURCE_ATTRIBUTES.</summary>
    public string? ResourceAttributes { get; init; }
    /// <summary>The default folder of the log store (<c>&lt;data directory&gt;/logs</c>).</summary>
    public string DefaultLogDirectory { get; init; } = Path.Combine(AppContext.BaseDirectory, "logs");

    /// <summary>The settings in effect before an administrator saved any.</summary>
    public ObservabilitySettings Defaults()
    {
        var settings = Configured?.Clone() ?? new ObservabilitySettings();
        if (Configured is null && OtlpMetricExportIntervalMs is { } ms)
            settings.ExportIntervalSeconds = Math.Clamp((int)Math.Round(ms / 1000.0), ObservabilitySettings.MinExportIntervalSeconds, ObservabilitySettings.MaxExportIntervalSeconds);
        return settings;
    }
}

/// <summary>Where the export sends to, resolved from the settings and the OTEL_* fallbacks.</summary>
public sealed record OtlpConnection(Uri Endpoint, string Protocol, IReadOnlyList<KeyValuePair<string, string>> Headers, string Source)
{
    public const string FromSettings = "settings";
    public const string FromEnvironment = "environment";

    /// <summary>The URL a signal is sent to (HTTP: <c>/v1/metrics</c> etc. appended to the base; gRPC: the endpoint itself).</summary>
    public Uri SignalUri(string signal)
    {
        if (Protocol != OtlpProtocols.HttpProtobuf) return Endpoint;
        var path = Endpoint.AbsolutePath.TrimEnd('/');
        var suffix = "/v1/" + signal;
        if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return Endpoint;
        // An endpoint copied with one signal path (…/v1/metrics) is reduced to its base.
        foreach (var other in new[] { "/v1/metrics", "/v1/traces", "/v1/logs" })
            if (path.EndsWith(other, StringComparison.OrdinalIgnoreCase)) path = path[..^other.Length];
        return new UriBuilder(Endpoint) { Path = path + suffix }.Uri;
    }
}

/// <summary>OTLP header lists: <c>name=value,name2=value2</c> (OTEL_EXPORTER_OTLP_HEADERS, values URL-encoded) or one header per line.</summary>
public static class OtlpHeaders
{
    public static IReadOnlyList<KeyValuePair<string, string>> Parse(string? text, out string? error)
    {
        error = null;
        var result = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        var parts = text.Contains('\n') ? text.Split('\n') : text.Split(',');
        foreach (var raw in parts)
        {
            var part = raw.Trim();
            if (part.Length == 0) continue;
            var separator = part.IndexOf('=');
            var colon = part.IndexOf(':');
            if (separator < 0 || (colon > 0 && colon < separator)) separator = colon;
            if (separator <= 0) { error = "Each header needs a name and a value (name=value)."; return []; }
            var name = part[..separator].Trim();
            var value = Uri.UnescapeDataString(part[(separator + 1)..].Trim());
            if (name.Length > 100 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            {
                error = "Header names may contain letters, digits, '-', '_' and '.'.";
                return [];
            }
            if (value.Length == 0 || value.Length > 4000 || value.Any(char.IsControl)) { error = "Header values must not be empty or contain line breaks."; return []; }
            result.Add(new(name, value));
        }
        if (result.Count > 20) { error = "At most 20 headers."; return []; }
        return result;
    }

    /// <summary>The storage form (OTEL_EXPORTER_OTLP_HEADERS format with URL-encoded values).</summary>
    public static string Format(IEnumerable<KeyValuePair<string, string>> headers) =>
        string.Join(",", headers.Select(h => h.Key + "=" + Uri.EscapeDataString(h.Value)));
}
