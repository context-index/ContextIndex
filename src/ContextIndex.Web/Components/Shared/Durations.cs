// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// The formatter of every duration the UI shows, compact and in the UI language: "1h 05m", "29m 56s", "4.2s" and latencies "850 ms",
/// "1.2 s" in English, "29 min 56 s" in German, "29 د 56 ث" in Arabic. The units are resources (<c>Dur*</c>);
/// the numbers use the formatting culture (Latin digits in Arabic, see <see cref="UiLanguages.FormattingCulture"/>). "–" when unknown.
/// </summary>
public static class Durations
{
    /// <summary>A duration in seconds: hours and minutes from one hour, minutes and seconds from one minute, else seconds with one decimal.</summary>
    public static string Format(IStringLocalizer localizer, double? seconds)
    {
        if (seconds is not { } value) return "–";
        var culture = CultureInfo.CurrentCulture;
        var span = TimeSpan.FromSeconds(value);
        if (span.TotalHours >= 1) return localizer["DurHoursMinutes", ((long)span.TotalHours).ToString(culture), span.Minutes.ToString("00", culture)];
        if (span.TotalMinutes >= 1) return localizer["DurMinutesSeconds", ((long)span.TotalMinutes).ToString(culture), span.Seconds.ToString("00", culture)];
        return localizer["DurSeconds", span.TotalSeconds.ToString("0.0", culture)];
    }

    /// <summary>An estimate: "&lt; 1m" below one minute, else rounded up to whole minutes ("≈ 3h 05m" in the sentences that use it).</summary>
    public static string Estimate(IStringLocalizer localizer, TimeSpan duration) =>
        duration.TotalMinutes < 1 ? localizer["DurUnderMinute"] : Format(localizer, Math.Ceiling(duration.TotalMinutes) * 60);

    /// <summary>A latency given in milliseconds: "0.4 ms", "850 ms", from one second "1.2 s", from ten seconds "12 s".</summary>
    public static string Milliseconds(IStringLocalizer localizer, double? milliseconds)
    {
        if (milliseconds is not { } value) return "–";
        var culture = CultureInfo.CurrentCulture;
        return value switch
        {
            >= 10_000 => localizer["DurLatencySeconds", (value / 1000).ToString("0", culture)],
            >= 1_000 => localizer["DurLatencySeconds", (value / 1000).ToString("0.0", culture)],
            >= 10 => localizer["DurMilliseconds", value.ToString("0", culture)],
            _ => localizer["DurMilliseconds", value.ToString("0.#", culture)],
        };
    }
}
