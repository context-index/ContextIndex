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

    /// <summary>Latency: "850 ms", "1.2 s".</summary>
    public static string Ms(double? value) => value switch
    {
        null => "–",
        >= 10_000 => (value.Value / 1000).ToString("0", CultureInfo.CurrentCulture) + " s",
        >= 1_000 => (value.Value / 1000).ToString("0.0", CultureInfo.CurrentCulture) + " s",
        >= 10 => value.Value.ToString("0", CultureInfo.CurrentCulture) + " ms",
        _ => value.Value.ToString("0.#", CultureInfo.CurrentCulture) + " ms",
    };

    public static string Bytes(long? value) => value is { } v ? Ui.Bytes(v) : "–";

    public static string Bytes(double? value) => value is { } v ? Ui.Bytes((long)Math.Round(v)) : "–";

    public static string BytesPerSecond(double? value) => value is { } v ? Ui.Bytes((long)Math.Round(v)) + "/s" : "–";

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

    /// <summary>Time ranges offered by the request analytics.</summary>
    public static IReadOnlyList<UiOption<string>> AnalyticsRanges(IStringLocalizer localizer) =>
    [
        new("15m", localizer["Range15m"]), new("1h", localizer["Range1h"]), new("6h", localizer["Range6h"]), new("24h", localizer["Range24h"]),
        new("7d", localizer["Range7d"]), new("30d", localizer["Range30d"]),
    ];

    /// <summary>Resource time series as chart points (bucket averages).</summary>
    public static ChartSeries Series(ResourceHistory? history, string metric, string name, Func<double, double>? scale = null)
    {
        var points = history?.Series.FirstOrDefault(s => s.Metric == metric)?.Points ?? [];
        return new ChartSeries(name, points.Select(p => new ChartPoint(p.Start, scale is null ? p.Average : scale(p.Average))).ToList());
    }

    /// <summary>Largest gap between two buckets that is still drawn as a line (missing buckets beyond that show as gaps).</summary>
    public static TimeSpan GapFor(int resolutionMinutes) => TimeSpan.FromMinutes(Math.Max(1, resolutionMinutes) * 3);

    /// <summary>Localized name of a request channel (api, mcp, mcp-http, oauth).</summary>
    public static string ChannelName(IStringLocalizer localizer, string channel) => channel switch
    {
        "api" => localizer["ChannelApi"],
        "mcp" => localizer["ChannelMcpTools"],
        "mcp-http" => localizer["ChannelMcpEndpoint"],
        "oauth" => localizer["ChannelOAuth"],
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
        "embedding.unavailable" => localizer["NotifyEmbeddingUnavailable"],
        "update.available" => localizer["NotifyUpdateAvailable", fallback],
        "database.unreachable" => localizer["NotifyDatabaseUnreachable"],
        "resource.cpu" => localizer["NotifyCpuHigh"],
        "resource.memory" => localizer["NotifyMemoryHigh"],
        "resource.disk" => localizer["NotifyDiskLow"],
        "api.error_spike" => localizer["NotifyApiErrorSpike"],
        "mcp.auth_failures" => localizer["NotifyMcpAuthFailures"],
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
