// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.TokenAnalytics;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>Helpers of the token analytics pages (Monitoring > Token analytics, My usage > Tokens).</summary>
public static class TokenAnalyticsUi
{
    /// <summary>
    /// The service query of a range selection: a preset by name (the picker's 1y is the service's 365d), a custom range as its UTC days. The
    /// token analytics count whole UTC days, so the hour presets (1h, 24h) read today.
    /// </summary>
    public static TokenAnalyticsQuery Query(TimeRangeSelection selection, DateTimeOffset? now = null)
    {
        if (selection.IsCustom)
            return new TokenAnalyticsQuery { From = DateOnly.FromDateTime(selection.From!.Value.UtcDateTime), To = DateOnly.FromDateTime(selection.To!.Value.UtcDateTime) };
        if (selection.Range is "1h" or "24h" or "15m" or "6h" or TimeRangeSelection.Live)
        {
            var today = DateOnly.FromDateTime((now ?? DateTimeOffset.UtcNow).UtcDateTime);
            return new TokenAnalyticsQuery { From = today, To = today };
        }
        return new TokenAnalyticsQuery { Range = selection.Range == "1y" ? "365d" : selection.Range };
    }

    /// <summary>A UTC day in the short date format of the current culture.</summary>
    public static string Day(DateOnly day) => day.ToString("d", CultureInfo.CurrentCulture);

    public static string ClientKindLabel(IStringLocalizer localizer, string kind) => kind switch
    {
        TokenClientKinds.ApiKey => localizer["TokenClientApiKey"],
        TokenClientKinds.OAuth => localizer["TokenClientOAuth"],
        TokenClientKinds.McpClient => localizer["TokenClientMcp"],
        TokenClientKinds.Ui => localizer["TokenClientUi"],
        TokenClientKinds.Chat => localizer["TokenClientChat"],
        TokenClientKinds.Session => localizer["TokenClientSession"],
        TokenClientKinds.Local => localizer["TokenClientLocal"],
        TokenClientKinds.Anonymous => localizer["TokenClientAnonymous"],
        _ => kind,
    };
}
