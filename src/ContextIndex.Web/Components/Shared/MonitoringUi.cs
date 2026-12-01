// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>Formatting and option lists shared by the monitoring pages (values are shown as measured, "–" when unknown).</summary>
public static class MonitoringUi
{
    public const string SystemMonitorUrl = "/monitoring/system";
    public const string OperationsUrl = "/operations";
    public const string McpAnalyticsUrl = "/monitoring/mcp";
    public const string ApiAnalyticsUrl = "/monitoring/api";
    public const string SearchQualityUrl = "/monitoring/search";
    public const string ModelPerformanceUrl = "/monitoring/models";
    public const string SettingsUrl = "/admin/monitoring";

    public static string RunUrl(Guid runId) => "/indexing/runs/" + runId.ToString("D");

    public static string ProjectStatisticsUrl(string projectId) => Ui.ProjectUrl(projectId) + "/statistics";

    public static string Percent(double? value) =>
        value is { } v ? v.ToString(v >= 10 || v == Math.Round(v) ? "0" : "0.#", CultureInfo.CurrentCulture) + " %" : "–";

    public static string Bytes(long? value) => value is { } v ? Ui.Bytes(v) : "–";

    public static string Bytes(double? value) => value is { } v ? Ui.Bytes((long)Math.Round(v)) : "–";

    public static string BytesPerSecond(double? value) => value is { } v ? Ui.Bytes((long)Math.Round(v)) + "/s" : "–";

    /// <summary>A transfer rate given in bytes per second as bits ("840 kbit/s", "1.2 Gbit/s": decimal prefixes, as network links are rated).</summary>
    public static string BitsPerSecond(double? bytesPerSecond)
    {
        if (bytesPerSecond is not { } bytes) return "–";
        var bits = bytes * 8;
        var culture = CultureInfo.CurrentCulture;
        return bits switch
        {
            >= 1e9 => (bits / 1e9).ToString(bits >= 1e10 ? "0" : "0.0#", culture) + " Gbit/s",
            >= 1e6 => (bits / 1e6).ToString(bits >= 1e8 ? "0" : "0.0", culture) + " Mbit/s",
            >= 1e3 => (bits / 1e3).ToString(bits >= 1e5 ? "0" : "0.0", culture) + " kbit/s",
            _ => bits.ToString("0", culture) + " bit/s",
        };
    }

    /// <summary>Network rate in the unit chosen on the page (bits like netdata and link speeds, or bytes like file sizes).</summary>
    public static string NetworkRate(double? bytesPerSecond, bool bits) => bits ? BitsPerSecond(bytesPerSecond) : BytesPerSecond(bytesPerSecond);

    /// <summary>Link speed in bits per second ("1 Gbit/s").</summary>
    public static string LinkSpeed(long? bitsPerSecond) => bitsPerSecond is { } bits ? BitsPerSecond(bits / 8.0).Replace(".0 ", " ", StringComparison.Ordinal) : "–";

    /// <summary>Clock: "3.73 GHz" (from 1 GHz) or "800 MHz".</summary>
    public static string Frequency(double? mhz) => mhz switch
    {
        null => "–",
        >= 1000 => (mhz.Value / 1000).ToString("0.00", CultureInfo.CurrentCulture) + " GHz",
        _ => mhz.Value.ToString("0", CultureInfo.CurrentCulture) + " MHz",
    };

    public static string Celsius(double? value) => value is { } v ? v.ToString("0", CultureInfo.CurrentCulture) + " °C" : "–";

    public static string Watts(double? value) => value is { } v ? v.ToString(v >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture) + " W" : "–";

    /// <summary>Operations, packets or errors per second ("1,234/s", "0.5/s").</summary>
    public static string PerSecond(double? value) => value is { } v ? Rate(v) + "/s" : "–";

    /// <summary>Requests (or files) per second with sensible precision.</summary>
    public static string Rate(double? value) => value switch
    {
        null => "–",
        >= 100 => value.Value.ToString("N0", CultureInfo.CurrentCulture),
        >= 1 => value.Value.ToString("0.##", CultureInfo.CurrentCulture),
        0 => "0",
        _ => value.Value.ToString("0.####", CultureInfo.CurrentCulture),
    };

    public static string Number(long value) => value.ToString("N0", CultureInfo.CurrentCulture);

    public static string Number(double? value, string format = "0.#") => value is { } v ? v.ToString(format, CultureInfo.CurrentCulture) : "–";

    /// <summary>Gigabytes with one decimal ("18.4 GB"), used by the compact resource indicator.</summary>
    public static string Gigabytes(long? bytes) =>
        bytes is { } b ? (b / (double)(1L << 30)).ToString(b >= 100L << 30 ? "0" : "0.0", CultureInfo.CurrentCulture) + " GB" : "–";

    /// <summary>Tone of a usage percentage relative to a warning threshold (warning at the threshold, error close to 100 %).</summary>
    public static Tone UsageTone(double? percent, double warning) => percent switch
    {
        null => Tone.Neutral,
        _ when percent >= Math.Max(warning, 97) => Tone.Error,
        _ when percent >= warning => Tone.Warning,
        _ => Tone.Accent,
    };

    /// <summary>Time ranges offered by the resource history (1h/24h/7d/30d).</summary>
    public static IReadOnlyList<UiOption<string>> HistoryRanges(IStringLocalizer localizer) =>
    [
        new("1h", localizer["Range1h"]), new("24h", localizer["Range24h"]), new("7d", localizer["Range7d"]), new("30d", localizer["Range30d"]),
    ];

    /// <summary>Time ranges of the system monitor: the live window (samples in memory) and the stored history.</summary>
    public static IReadOnlyList<UiOption<string>> MonitorRanges(IStringLocalizer localizer) =>
    [
        new("live", localizer["RangeLive5m"]), new("1h", localizer["Range1h"]), new("24h", localizer["Range24h"]), new("7d", localizer["Range7d"]),
    ];

    /// <summary>Export/API query parameters of a range: <c>range=7d</c>, or <c>from</c> and <c>to</c> (UTC) for a custom range.</summary>
    public static IEnumerable<string> RangeParameters(TimeRangeSelection selection) => selection.IsCustom
        ? ["from=" + Uri.EscapeDataString(selection.From!.Value.UtcDateTime.ToString("o", CultureInfo.InvariantCulture)),
           "to=" + Uri.EscapeDataString(selection.To!.Value.UtcDateTime.ToString("o", CultureInfo.InvariantCulture))]
        : ["range=" + Uri.EscapeDataString(selection.Range)];

    /// <summary>Resource time series as chart points (bucket averages; minimum, maximum and 95th percentile for the tooltips).</summary>
    public static ChartSeries Series(ResourceHistory? history, string metric, string name, Func<double, double>? scale = null)
    {
        var points = history?.Series.FirstOrDefault(s => s.Metric == metric)?.Points ?? [];
        var f = scale ?? (v => v);
        var aggregated = history is { ResolutionMinutes: > 0 };
        return new ChartSeries(name, points.Select(p => aggregated
            ? new ChartPoint(p.Start, f(p.Average), f(p.Min), f(p.Max), p.P95 is { } p95 ? f(p95) : null)
            : new ChartPoint(p.Start, f(p.Average))).ToList());
    }

    /// <summary>Largest gap between two buckets that is still drawn as a line (missing buckets beyond that show as gaps).</summary>
    public static TimeSpan GapFor(int resolutionMinutes, int sampleIntervalSeconds = 1) => resolutionMinutes == 0
        ? TimeSpan.FromSeconds(Math.Max(3, sampleIntervalSeconds * 3))
        : TimeSpan.FromMinutes(resolutionMinutes * 3);

    /// <summary>Localized name of a request channel (api, mcp, mcp-http, oauth).</summary>
    public static string ChannelName(IStringLocalizer localizer, string channel) => channel switch
    {
        "api" => localizer["ChannelApi"],
        "mcp" => localizer["ChannelMcpTools"],
        "mcp-http" => localizer["ChannelMcpEndpoint"],
        "oauth" => localizer["ChannelOAuth"],
        _ => channel,
    };

    /// <summary>
    /// Localized name of the channel a usage event came from (<c>ui</c>, <c>api</c>, <c>mcp</c>, <c>cli</c>, <c>evaluation</c>):
    /// Reports → Requests by channel and the search-quality latency per channel. Unknown ids are shown as they are.
    /// </summary>
    public static string UsageChannelName(IStringLocalizer localizer, string channel) => channel switch
    {
        "ui" => localizer["UsageChannelUi"],
        "api" => localizer["ChannelApi"],
        "mcp" => localizer["UsageChannelMcp"],
        "cli" => localizer["UsageChannelCli"],
        "evaluation" => localizer["UsageChannelEvaluation"],
        "warm-up" => localizer["UsageChannelWarmup"],
        _ => channel,
    };

    /// <summary>Localized label of a run trigger.</summary>
    public static string TriggerName(IStringLocalizer localizer, string trigger)
    {
        var text = localizer["Trigger_" + trigger];
        return text.ResourceNotFound ? trigger : text.Value;
    }

    /// <summary>Localized title of a notification (by kind; the server message is shown as detail).</summary>
    public static string NotificationTitle(IStringLocalizer localizer, string kind, string? projectId, string fallback) => kind switch
    {
        "indexing.failed" => localizer["NotifyIndexingFailed", projectId ?? "–"],
        "indexing.file_errors" => localizer["NotifyIndexingFileErrors", projectId ?? "–"],
        "index.stale" => localizer["NotifyIndexStale", projectId ?? "–"],
        "indexing.watch_failed" => localizer["NotifyIndexingWatchFailed", projectId ?? "–"],
        "embedding.unavailable" => localizer["NotifyEmbeddingUnavailable"],
        "update.available" => localizer["NotifyUpdateAvailable", fallback],
        "update.security" => localizer["NotifySecurityUpdateAvailable", fallback],
        "update.installed" => localizer["NotifyUpdateInstalled", fallback],
        "update.install-failed" => localizer["NotifyUpdateInstallFailed", fallback],
        "database.unreachable" => localizer["NotifyDatabaseUnreachable"],
        "resource.cpu" => localizer["NotifyCpuHigh"],
        "resource.memory" => localizer["NotifyMemoryHigh"],
        "resource.disk" => localizer["NotifyDiskLow"],
        "resource.disk_active" => localizer["NotifyDiskBusy"],
        "resource.network_errors" => localizer["NotifyNetworkErrors"],
        "resource.gpu_memory" => localizer["NotifyGpuMemoryHigh"],
        "resource.temperature" => localizer["NotifyTemperatureHigh"],
        "api.error_spike" => localizer["NotifyApiErrorSpike"],
        "mcp.auth_failures" => localizer["NotifyMcpAuthFailures"],
        "storage.large_sqlite" => localizer["NotifyLargeSqliteProject", projectId ?? "–"],
        "storage.connector_check_failed" => localizer["NotifyConnectorCheckFailed"],
        "storage.cleanup_needed" => localizer["NotifyStorageCleanupNeeded"],
        _ => fallback,
    };

    public static StatusKind SeverityKind(string severity) => severity switch
    {
        "critical" or "error" => StatusKind.Failed,
        "warning" => StatusKind.Warning,
        _ => StatusKind.Info,
    };

    public static string SeverityName(IStringLocalizer localizer, string severity) => severity switch
    {
        "critical" => localizer["SeverityCritical"],
        "error" => localizer["SeverityError"],
        "warning" => localizer["SeverityWarning"],
        _ => localizer["SeverityInfo"],
    };

    /// <summary>The reindex estimate's basis (an English service text) in the UI language.</summary>
    public static string ReindexBasis(IStringLocalizer localizer, string basis) => basis switch
    {
        "last full rebuild scaled to the current document count" => localizer["ReindexBasisFullRebuild"],
        "measured file and embedding throughput of recent runs" => localizer["ReindexBasisThroughput"],
        "no completed runs with measurements yet" => localizer["ReindexBasisNone"],
        _ => basis,
    };
}
