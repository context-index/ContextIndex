// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// The time range of a monitoring page: a preset (1h, 24h, 7d, 30d, 90d, 1y; the system monitor also "live") or a custom
/// from/until range in UTC. It lives in the URL query (<c>?range=7d</c> or <c>?range=custom&amp;from=…Z&amp;to=…Z</c>), so a view
/// can be shared and survives a reload.
/// </summary>
public sealed record TimeRangeSelection(string Range, DateTimeOffset? From = null, DateTimeOffset? To = null)
{
    public const string Custom = "custom";
    public const string Live = "live";
    /// <summary>The presets every monitoring page offers.</summary>
    public static readonly IReadOnlyList<string> Presets = ["1h", "24h", "7d", "30d", "90d", "1y"];
    private const string QueryFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    public bool IsCustom => Range == Custom && From is not null && To is not null;
    public bool IsLive => Range == Live;

    /// <summary>The selection described by the query values, or <paramref name="fallback"/> when they are missing or invalid.</summary>
    public static TimeRangeSelection FromQuery(string? range, string? from, string? to, string fallback, IReadOnlyCollection<string> allowed, int maxDays,
        DateTimeOffset? now = null)
    {
        var name = range?.Trim().ToLowerInvariant();
        if (name == "365d") name = "1y";
        if (name == Custom)
        {
            var start = ParseUtc(from);
            var end = ParseUtc(to);
            var custom = start is { } s && end is { } e ? new TimeRangeSelection(Custom, s, e) : null;
            if (custom is not null && custom.Validate(maxDays, now) is null) return custom;
            return new TimeRangeSelection(fallback);
        }
        return name is not null && allowed.Contains(name) ? new TimeRangeSelection(name) : new TimeRangeSelection(fallback);
    }

    /// <summary>Null when the range is usable, otherwise the reason (a resource key with its arguments).</summary>
    public (string Key, object[] Arguments)? Validate(int maxDays, DateTimeOffset? now = null)
    {
        if (!IsCustom) return null;
        var current = now ?? DateTimeOffset.UtcNow;
        if (From >= To) return ("RangeErrorOrder", []);
        if (To!.Value - From!.Value > TimeSpan.FromDays(Math.Min(maxDays, TimeRange.MaxDays)) + TimeSpan.FromMinutes(1)) return ("RangeErrorTooLong", [maxDays]);
        if (From < current.AddDays(-maxDays) - TimeSpan.FromDays(1)) return ("RangeErrorBeforeRetention", [maxDays]);
        if (From > current) return ("RangeErrorFuture", []);
        return null;
    }

    /// <summary>The query parameters of this selection (null removes a parameter).</summary>
    public IReadOnlyDictionary<string, object?> QueryParameters => new Dictionary<string, object?>
    {
        ["range"] = Range,
        ["from"] = IsCustom ? From!.Value.UtcDateTime.ToString(QueryFormat, CultureInfo.InvariantCulture) : null,
        ["to"] = IsCustom ? To!.Value.UtcDateTime.ToString(QueryFormat, CultureInfo.InvariantCulture) : null,
    };

    /// <summary>The API arguments: a named range, or from/to for a custom range.</summary>
    public (string? Range, DateTimeOffset? From, DateTimeOffset? To) Query => IsCustom ? (null, From, To) : (Range, null, null);

    /// <summary>Length of the selected range (a preset's nominal length).</summary>
    public TimeSpan Span => IsCustom ? To!.Value - From!.Value : TimeRange.SpanOf(Range) ?? (IsLive ? TimeSpan.FromMinutes(5) : TimeSpan.FromDays(1));

    private static DateTimeOffset? ParseUtc(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed) ? parsed : null;

    /// <summary>Localized label of a preset.</summary>
    public static string PresetLabel(IStringLocalizer localizer, string preset) => preset switch
    {
        Live => localizer["RangeLive5m"],
        "15m" => localizer["Range15m"],
        "1h" => localizer["Range1h"],
        "6h" => localizer["Range6h"],
        "24h" => localizer["Range24h"],
        "7d" => localizer["Range7d"],
        "30d" => localizer["Range30d"],
        "90d" => localizer["Range90d"],
        "1y" => localizer["RangeOneYear"],
        Custom => localizer["RangeCustom"],
        _ => preset,
    };

    /// <summary>"Hourly averages" etc.: what one point of a chart is at a resolution (minutes; 0 = raw samples).</summary>
    public static string ResolutionLabel(IStringLocalizer localizer, int resolutionMinutes, int sampleIntervalSeconds = 1) => resolutionMinutes switch
    {
        Resolution.Raw => localizer["ResolutionRawSamples", sampleIntervalSeconds],
        Resolution.Minute => localizer["ResolutionMinuteAverages"],
        Resolution.Hour => localizer["ResolutionHourlyAverages"],
        _ => localizer["ResolutionDailyAverages"],
    };
}

/// <summary>
/// Converts between stored UTC times and the date-time fields of the range picker, in the display time zone (the server's, as
/// every time on the pages). Daylight saving time only affects the display: a local time in the spring-forward gap moves to
/// the first valid minute after it, an ambiguous autumn time is read as standard time.
/// </summary>
public static class DisplayTime
{
    public const string InputFormat = "yyyy-MM-dd'T'HH:mm";

    public static string ToInput(DateTimeOffset utc, TimeZoneInfo? zone = null) =>
        TimeZoneInfo.ConvertTime(utc, zone ?? TimeZoneInfo.Local).ToString(InputFormat, CultureInfo.InvariantCulture);

    public static DateTimeOffset? FromInput(string? value, TimeZoneInfo? zone = null)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!DateTime.TryParseExact(value.Trim(), [InputFormat, "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.fff"], CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var local))
            return null;
        var tz = zone ?? TimeZoneInfo.Local;
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // Spring forward: the minutes of the gap do not exist; take the first minute after it.
        var guard = 0;
        while (tz.IsInvalidTime(local) && guard++ < 24 * 60) local = local.AddMinutes(1);
        var offset = tz.IsAmbiguousTime(local) ? tz.BaseUtcOffset : tz.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    /// <summary>A UTC time for the page ("g" pattern of the UI culture, in the display time zone).</summary>
    public static string Format(DateTimeOffset utc, TimeZoneInfo? zone = null) =>
        TimeZoneInfo.ConvertTime(utc, zone ?? TimeZoneInfo.Local).ToString("g", CultureInfo.CurrentCulture);
}
