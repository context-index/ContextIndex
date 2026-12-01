// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using ContextIndex.Core.Indexing;
using ContextIndex.Mcp;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ModelContextProtocol.Server;

namespace ContextIndex.Web.Tests;

/// <summary>
/// UI texts that are looked up by an id at run time (run triggers, MCP tool names, usage channels) exist in English and in every other
/// language (where a missing one is a pending translation, see <see cref="PendingTranslations"/>), and hints that name another part of the
/// UI use that part's real label.
/// </summary>
public sealed class UiTextCoverageTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));

    private IStringLocalizer<SharedResource> L => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static HashSet<string> Keys(string code) =>
        XDocument.Load(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Resources",
                code == UiLanguages.DefaultCode ? "SharedResource.resx" : $"SharedResource.{code}.resx"))
            .Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The keys exist in English; a key another language lacks is pending there (the UI shows the English text): reported, and a failure
    /// in strict mode (<see cref="PendingTranslations"/>).
    /// </summary>
    private static void RequireKeys(string code, string what, IEnumerable<string> needed)
    {
        var list = needed.ToList();
        var english = Keys(UiLanguages.DefaultCode);
        Assert.All(list, key => Assert.True(english.Contains(key), $"{UiLanguages.DefaultCode}: {key} is missing"));
        if (code == UiLanguages.DefaultCode) return;
        var keys = Keys(code);
        PendingTranslations.Report($"{code}: {what}", list.Where(key => !keys.Contains(key)));
    }

    private void Use(string code) => CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(code);

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_index_trigger_has_a_name_in_every_language(string code)
    {
        RequireKeys(code, "index triggers", Enum.GetNames<IndexTrigger>().Select(name => "Trigger_" + name));
        Use(code);
        Assert.NotEqual(nameof(IndexTrigger.StorageMigration), MonitoringUi.TriggerName(L, nameof(IndexTrigger.StorageMigration)));
    }

    /// <summary>The live progress of a run shows its phase by name (a new run starts in "starting", which was shown raw).</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_indexing_phase_has_a_name_in_every_language(string code)
    {
        RequireKeys(code, "indexing phases", IndexPhases.All.Select(phase => "Phase_" + phase));
        Use(code);
        var cut = context.Render<IndexProgressView>(p => p.Add(v => v.Progress, new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "shop", Phase = IndexPhases.Starting, StartedAt = DateTimeOffset.UtcNow,
        }));
        Assert.Equal(L["Phase_starting"].Value, cut.Find(".ci-progress-phase").TextContent.Trim());
        Assert.DoesNotContain(">starting<", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>The Developers page shows a short text per MCP tool; without one it would fall back to the long English description.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_registered_mcp_tool_has_a_short_text_in_every_language(string code)
    {
        var tools = typeof(KnowledgeTools).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).OfType<string>().ToList();
        Assert.Contains("get_project_structure", tools);
        Assert.Contains("get_cross_project_map", tools);
        RequireKeys(code, "MCP tool texts", tools.Select(tool => "Tool_" + tool));
        Use(code);
        // Short: one line on the tool card, not the agent-facing description.
        Assert.All(tools, tool => Assert.InRange(L["Tool_" + tool].Value.Length, 10, 160));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Usage_channels_are_shown_by_name(string code)
    {
        Use(code);
        foreach (var channel in new[] { "ui", "api", "mcp", "cli", "evaluation" })
        {
            var name = MonitoringUi.UsageChannelName(L, channel);
            Assert.NotEqual(channel, name);
            Assert.False(string.IsNullOrWhiteSpace(name));
        }
        Assert.Equal("custom", MonitoringUi.UsageChannelName(L, "custom"));
    }

    /// <summary>Hints that point to a setting or a page quote its real label in every language.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Hints_name_the_real_setting_and_page(string code)
    {
        Use(code);
        var queryHint = L["QueryTextNotRecordedHint", L["RecordQueryText"]].Value;
        Assert.Contains(L["RecordQueryText"].Value, queryHint, StringComparison.Ordinal);

        var usageHint = L["UsageStatsSetupOptionHint", L["Administration"], L["NavUsageStatistics"]].Value;
        Assert.Contains(L["Administration"].Value, usageHint, StringComparison.Ordinal);
        Assert.Contains(L["NavUsageStatistics"].Value, usageHint, StringComparison.Ordinal);
        Assert.DoesNotContain(L["Settings"].Value, usageHint, StringComparison.Ordinal);

        var rendered = context.Render<UsageStatisticsSetupOption>();
        Assert.Contains(L["NavUsageStatistics"].Value, rendered.Find("#usageStatistics-desc").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Quiet_hours_show_the_time_zone_they_are_evaluated_in()
    {
        Use("en");
        var server = TimeZoneInfo.CreateCustomTimeZone("ci-test-server", TimeSpan.FromHours(3), "(UTC+03:00) Test server", "Test server");
        Assert.Equal("No time zone saved yet: quiet hours are evaluated in the server's time zone, (UTC+03:00) Test server.",
            NotificationUi.TimeZoneHint(L, null, server));
        Assert.Equal("No time zone saved yet: quiet hours are evaluated in the server's time zone, (UTC+03:00) Test server.",
            NotificationUi.TimeZoneHint(L, "No/Such_Zone", server));
        Assert.Equal($"Quiet hours are evaluated in {TimeZoneInfo.Utc.DisplayName}.", NotificationUi.TimeZoneHint(L, TimeZoneInfo.Utc.Id, server));
        // Without an explicit server zone the hint names the server's local time zone, like the delivery rule.
        Assert.Contains(TimeZoneInfo.Local.DisplayName, NotificationUi.TimeZoneHint(L, null), StringComparison.Ordinal);
        Assert.Same(server, QuietHours.FindZone(null, server));
    }
}
