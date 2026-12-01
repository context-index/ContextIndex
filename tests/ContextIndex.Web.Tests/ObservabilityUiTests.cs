// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Tests;

/// <summary>Administration → Observability and → Logs: every metric group, set, level and channel has a text in every UI language.</summary>
public sealed class ObservabilityUiTests
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));

    [Theory]
    [MemberData(nameof(Languages))]
    public void Metric_groups_sets_levels_and_channels_are_translated(string code)
    {
        var culture = CultureInfo.GetCultureInfo(code);
        var keys = TelemetryCatalog.Groups.SelectMany(g => new[] { "ObsGroup_" + g.Id, "ObsGroupHint_" + g.Id })
            .Concat(TelemetryCatalog.Sets.SelectMany(s => new[] { "ObsSet_" + s.Id.Replace('.', '_'), "ObsSetHint_" + s.Id.Replace('.', '_') }))
            .Concat(ObservabilityLogLevels.All.Select(l => "LogLevel_" + l))
            .Concat(new[] { "ui", "api", "mcp", "oauth", "background" }.Select(c => "LogsChannel_" + c))
            .Concat(["NavObservability", "NavLogs"]).ToList();
        // A text that is pending in the language shows the English one (checked by the English row): reported, not checked here.
        var pending = PendingTranslations.PendingKeys("SharedResource", code, keys);
        PendingTranslations.Report($"{code}: observability texts", pending);
        var english = CultureInfo.GetCultureInfo("en");
        foreach (var key in keys.Except(pending))
        {
            var text = Resources.GetString(key, culture);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{code}: {key} missing");
            if (code != "en" && key.StartsWith("ObsSetHint_", StringComparison.Ordinal))
                Assert.NotEqual(Resources.GetString(key, english), text);
        }
    }

    [Fact]
    public void The_pages_are_administrator_entries_of_the_administration_section()
    {
        var administration = NavCatalog.Sections.Single(s => s.LabelKey == "Administration");
        Assert.Contains(administration.Entries, e => e.Href == "/admin/observability" && e.AdminOnly);
        Assert.Contains(administration.Entries, e => e.Href == "/admin/logs" && e.AdminOnly);
    }

    /// <summary>The fixed texts of the "What is exported" section: never-exported items, the notes, the instrument kinds and the column headers.</summary>
    private static readonly string[] ExportedSignalsKeys =
    [
        "ObsExportedTitle", "ObsExportedHint", "ObsExportedLoadFailed", "ObsExportedInactive", "ObsExportedSignalsTitle", "ObsExportedSent",
        "ObsExportedNotSent", "ObsExportedNotSelected", "ObsExportedMetricCount", "ObsExportedTracesDetail", "ObsExportedLogsDetail",
        "ObsExportedSecurityAll", "ObsExportedSecurityPartial", "ObsExportedSecurityOff", "ObsNeverExportedTitle",
        "ObsNeverExported_file_contents", "ObsNeverExported_prompts", "ObsNeverExported_answers", "ObsNeverExported_search_texts", "ObsNeverExported_secrets",
        "ObsExportedNotesTitle", "ObsExportedNote_metric_labels", "ObsExportedNote_user_names", "ObsExportedNote_trace_urls", "ObsExportedNote_log_records",
        "ObsExportedShowMetrics", "ObsExportedNoMetrics", "ObsExportedTableCaption", "ObsExportedColName", "ObsExportedColType", "ObsExportedColUnit",
        "ObsExportedColDescription", "ObsInstrument_counter", "ObsInstrument_up_down_counter", "ObsInstrument_histogram", "ObsInstrument_gauge",
        "ObsInstrument_observable_counter", "ObsInstrument_observable_up_down_counter", "ObsInstrument_observable_gauge", "ObsInstrument_other",
    ];

    /// <summary>Settings → Privacy &amp; retention: the scope notice at the top of the section and the per-field helper texts it links to.</summary>
    private static readonly string[] PrivacyScopeKeys =
    [
        "PrivacyScopeTitle", "PrivacyScopeLocal", "PrivacyScopeWho", "PrivacyScopeShared", "PrivacyScopeChatRetention", "PrivacyScopeLogRetention",
        "UsageRetentionHint", "DiagnosticsRetentionHint", "AuditRetentionHint", "TokenAnalyticsRawRetentionHint",
    ];

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_what_is_exported_texts_are_translated(string code) => AssertTranslated(code, ExportedSignalsKeys);

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_privacy_scope_notice_texts_are_translated(string code) => AssertTranslated(code, PrivacyScopeKeys);

    private static void AssertTranslated(string code, IReadOnlyList<string> keys)
    {
        var culture = CultureInfo.GetCultureInfo(code);
        var pending = PendingTranslations.PendingKeys("SharedResource", code, keys);
        PendingTranslations.Report($"{code}: observability/privacy-scope texts", pending);
        var english = CultureInfo.GetCultureInfo("en");
        foreach (var key in keys.Except(pending))
        {
            var text = Resources.GetString(key, culture);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{code}: {key} missing");
            if (code != "en") Assert.NotEqual(Resources.GetString(key, english), text);
        }
    }
}
