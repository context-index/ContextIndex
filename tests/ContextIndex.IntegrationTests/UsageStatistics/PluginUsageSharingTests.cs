// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// "Share this plugin's usage statistics" (per-plugin switch): a plugin follows the global settings until its own switch is off; an excluded
/// plugin's meters (<c>feature:plugin.&lt;id&gt;.*</c>, or its share of the third-party totals) are not recorded, not stored, not reported, and
/// the counts it already made are discarded; the global settings still win; every change is audited with the plugin id and the old and new value.
/// </summary>
public sealed class PluginUsageSharingTests
{
    private const string GpuTopBar = "contextindex.gpu-top-bar";
    private const string Ocr = "contextindex.ocr";
    private const string ThirdParty = "acme.proto-analyzer";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IPluginUsage Usage(TestEnvironment env, string pluginId, params string[] declared) =>
        ((IPluginHost)new PluginHostServices(env.Services.GetRequiredService<PluginRuntime>(), pluginId, "sha-" + pluginId, null, declared,
            PluginUsageKeys.HasFirstPartyId(pluginId))).Usage;

    private static async Task<Dictionary<string, long>> PreviewCountsAsync(UsageStatisticsService service)
    {
        using var preview = JsonDocument.Parse(await service.PreviewJsonAsync(Ct));
        return preview.RootElement.TryGetProperty("features", out var features)
            ? features.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64())
            : [];
    }

    // ------------------------------------------------------------------ the pure key rules

    [Theory]
    [InlineData("contextindex.gpu-top-bar", "feature:plugin.gpu-top-bar.")]
    [InlineData("contextindex.parallel-indexing", "feature:plugin.parallel-indexing.")]
    [InlineData("acme.proto-analyzer", null)]
    [InlineData("contextindex.third-party", null)]
    [InlineData("contextindex.", null)]
    public void Only_first_party_plugins_have_a_key_prefix(string pluginId, string? prefix) =>
        Assert.Equal(prefix, PluginUsageSharing.KeyPrefix(pluginId));

    [Fact]
    public void Excluded_plugins_filter_only_their_own_keys_and_the_default_follows_the_global_setting()
    {
        var sharing = new PluginUsageSharing();
        // Nothing is excluded by default: every plugin follows the global settings.
        Assert.True(sharing.IsShared(GpuTopBar));
        Assert.True(sharing.IsShared(ThirdParty));
        Assert.Empty(sharing.Excluded);
        var counts = new Dictionary<string, long>
        {
            ["feature:plugin.gpu-top-bar.mode.selected"] = 3, ["feature:plugin.ocr.licence.valid"] = 2, ["feature:plugin.third-party.count"] = 9,
            ["feature:search.hybrid"] = 7, ["page:/search"] = 4,
        };
        Assert.Same(counts, sharing.WithoutExcluded(counts));

        sharing.Update([GpuTopBar, ThirdParty, " ", GpuTopBar]);
        Assert.False(sharing.IsShared(GpuTopBar));
        Assert.False(sharing.IsShared(ThirdParty));
        Assert.True(sharing.IsShared(Ocr));
        Assert.Equal([ThirdParty, GpuTopBar], sharing.Excluded);
        Assert.True(sharing.IsExcludedKey("feature:plugin.gpu-top-bar.mode.selected"));
        Assert.False(sharing.IsExcludedKey("feature:plugin.gpu-top-bar-extra.x"));
        var filtered = sharing.WithoutExcluded(counts);
        // The other plugin, the third-party totals and every core key stay; the result keeps the ordinal key order of a report.
        Assert.Equal(["feature:plugin.ocr.licence.valid", "feature:plugin.third-party.count", "feature:search.hybrid", "page:/search"], filtered.Keys);

        sharing.Update(null);
        Assert.True(sharing.IsShared(GpuTopBar));
    }

    // ------------------------------------------------------------------ the channel

    [Fact]
    public async Task An_excluded_plugin_records_nothing_and_the_others_keep_counting()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var first = Usage(env, GpuTopBar, "licence.valid", "mode.*");
        var other = Usage(env, Ocr, "licence.valid");
        var third = Usage(env, ThirdParty, "files");
        var otherThird = Usage(env, "acme.other-plugin", "runs");
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();

        await service.SetPluginSharingAsync(GpuTopBar, share: false, "admin", "u1", UsageAuditChannels.Ui, Ct);
        await service.SetPluginSharingAsync(ThirdParty, share: false, "admin", "u1", UsageAuditChannels.Ui, Ct);
        counters.Clear();
        first.Count("licence.valid");
        first.Set("mode", "all");
        third.Count("files", 7);
        other.Count("licence.valid");
        otherThird.Count("runs", 2);

        var snapshot = counters.Snapshot();
        Assert.DoesNotContain(snapshot.Keys, k => k.StartsWith("feature:plugin.gpu-top-bar.", StringComparison.Ordinal));
        Assert.Equal(1, snapshot["feature:plugin.ocr.licence.valid"]);
        // The excluded third-party plugin adds nothing to the totals; the other third-party plugin does.
        Assert.Equal(2, snapshot[FeatureKey(PluginUsageKeys.ThirdPartyCount)]);
        Assert.Equal(1, snapshot[FeatureKey(PluginUsageKeys.ThirdPartyPluginDays)]);

        // Switched on again: it counts again, including the state it set while it was excluded.
        await service.SetPluginSharingAsync(GpuTopBar, share: true, "admin", "u1", UsageAuditChannels.Ui, Ct);
        first.Count("licence.valid", 4);
        env.Services.GetRequiredService<PluginUsageChannel>().DailySnapshot();
        var again = counters.Snapshot();
        Assert.Equal(4, again["feature:plugin.gpu-top-bar.licence.valid"]);
        Assert.Equal(1, again["feature:plugin.gpu-top-bar.mode.all"]);
    }

    [Fact]
    public async Task The_global_settings_win_over_a_plugin_that_shares()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var first = Usage(env, GpuTopBar, "licence.valid");
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        // The plugin's own switch was never touched (the default), and feature usage is switched off: nothing is counted.
        await service.SetFeatureUsageAsync(false, "admin", null, UsageAuditChannels.Ui, Ct);
        first.Count("licence.valid");
        Assert.Empty(counters.Snapshot());
        // Switching the plugin explicitly on does not override the global setting either.
        await service.SetPluginSharingAsync(GpuTopBar, share: true, "admin", null, UsageAuditChannels.Ui, Ct);
        first.Count("licence.valid");
        Assert.Empty(counters.Snapshot());
        Assert.False((await PreviewCountsAsync(service)).Any());

        await service.SetFeatureUsageAsync(true, "admin", null, UsageAuditChannels.Ui, Ct);
        first.Count("licence.valid");
        Assert.Equal(1, (await PreviewCountsAsync(service))["feature:plugin.gpu-top-bar.licence.valid"]);
    }

    // ------------------------------------------------------------------ the setting and its audit

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Switching_a_plugin_off_is_persisted_audited_and_discards_what_it_counted(TestDatabase database)
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        var first = Usage(env, GpuTopBar, "licence.valid", "mode.*");
        var other = Usage(env, Ocr, "licence.valid");
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        first.Count("licence.valid", 2);
        other.Count("licence.valid");
        // Part of the counts is already stored (the preview flushes), part is still in memory.
        Assert.Equal(2, (await PreviewCountsAsync(service))["feature:plugin.gpu-top-bar.licence.valid"]);
        first.Set("mode", "all");

        Assert.True(await service.SetPluginSharingAsync(GpuTopBar, share: false, "Admin Ada", "user-1", UsageAuditChannels.Ui, Ct));
        Assert.False(await service.SetPluginSharingAsync(GpuTopBar, share: false, "Admin Ada", "user-1", UsageAuditChannels.Api, Ct));

        // Persisted, and the process copy knows it.
        Assert.Equal([GpuTopBar], (await service.GetSettingsAsync(Ct)).ExcludedPlugins);
        Assert.Equal([GpuTopBar], await service.GetExcludedPluginsAsync(Ct));
        Assert.Equal([GpuTopBar], env.Services.GetRequiredService<PluginUsageSharing>().Excluded);
        // Discarded: in memory, stored, and the report; the other plugin keeps its count.
        Assert.DoesNotContain(counters.Snapshot().Keys, k => k.StartsWith("feature:plugin.gpu-top-bar.", StringComparison.Ordinal));
        var counts = await PreviewCountsAsync(service);
        Assert.DoesNotContain(counts.Keys, k => k.StartsWith("feature:plugin.gpu-top-bar.", StringComparison.Ordinal));
        Assert.Equal(1, counts["feature:plugin.ocr.licence.valid"]);
        // The change itself is counted (a count, no name).
        Assert.Equal(1, counts["feature:plugins.usage-sharing.disabled"]);
        Assert.Empty(await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().FeatureUsage.AsNoTracking()
            .Where(f => f.Key.StartsWith("feature:plugin.gpu-top-bar.")).ToListAsync(Ct)));

        var audit = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("usage-statistics.plugin-usage-")).OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(2, audit.Count);
        Assert.All(audit, a =>
        {
            Assert.Equal("usage-statistics.plugin-usage-disabled", a.Action);
            Assert.Equal("Admin Ada", a.Actor);
            Assert.Equal("user-1", a.ActorId);
            Assert.Equal(GpuTopBar, a.Target);
            Assert.True(a.Success);
        });
        Assert.Equal("channel: ui; Share usage statistics: true → false; feature usage counts discarded: 2 keys", audit[0].Details);
        Assert.Equal("channel: api; Share usage statistics: false → false", audit[1].Details);

        // On again follows the global setting; audited as an enable with the old and new value.
        Assert.True(await service.SetPluginSharingAsync(GpuTopBar, share: true, "Admin Ada", "user-1", UsageAuditChannels.Api, Ct));
        Assert.Empty((await service.GetSettingsAsync(Ct)).ExcludedPlugins);
        var enabled = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .SingleAsync(a => a.Action == "usage-statistics.plugin-usage-enabled", Ct));
        Assert.Equal("channel: api; Share usage statistics: false → true", enabled.Details);
        Assert.Equal(GpuTopBar, enabled.Target);
    }

    [Fact]
    public async Task Counts_of_an_excluded_plugin_that_are_still_stored_never_reach_the_report_or_the_table()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        await service.SetPluginSharingAsync(GpuTopBar, share: false, "admin", null, UsageAuditChannels.Ui, Ct);
        // A row that got in anyway (another process, an older version): the preview leaves it out.
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.FeatureUsage.Add(new FeatureUsageCount { Key = "feature:plugin.gpu-top-bar.licence.valid", Count = 5 });
            db.FeatureUsage.Add(new FeatureUsageCount { Key = "feature:plugin.ocr.licence.valid", Count = 6 });
            await db.SaveChangesAsync(Ct);
            return 0;
        });
        var counts = await PreviewCountsAsync(service);
        Assert.False(counts.ContainsKey("feature:plugin.gpu-top-bar.licence.valid"));
        Assert.Equal(6, counts["feature:plugin.ocr.licence.valid"]);

        // A process that has not heard of the change yet: its flush reads the setting and does not store the excluded plugin's counts.
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        env.Services.GetRequiredService<PluginUsageSharing>().Update([]);
        counters.Clear();
        counters.Add("feature:plugin.gpu-top-bar.mode.selected", 3);
        counters.Add("feature:plugin.ocr.licence.valid", 1);
        Assert.Equal(1, await env.Services.GetRequiredService<FeatureUsageStore>().FlushAsync(Ct));
        Assert.Equal([GpuTopBar], env.Services.GetRequiredService<PluginUsageSharing>().Excluded);
        Assert.Equal(0, await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().FeatureUsage.CountAsync(f => f.Key == "feature:plugin.gpu-top-bar.mode.selected", Ct)));
    }

    [Fact]
    public async Task A_report_that_waits_for_its_delivery_loses_the_counts_of_a_plugin_switched_off_meanwhile()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        clock.Advance(TimeSpan.FromHours(2));
        var first = Usage(env, GpuTopBar, "licence.valid");
        var other = Usage(env, Ocr, "licence.valid");
        first.Count("licence.valid", 2);
        other.Count("licence.valid");
        // The receiver is down: the feature section is taken for the batch and waits for the retry.
        receiver.ReportFailures.Enqueue(System.Net.HttpStatusCode.ServiceUnavailable);
        await service.SendAsync(manual: false, "system", null, Ct);
        var pending = (await PreviewCountsAsync(service));
        Assert.Equal(2, pending["feature:plugin.gpu-top-bar.licence.valid"]);

        await service.SetPluginSharingAsync(GpuTopBar, share: false, "admin", null, UsageAuditChannels.Ui, Ct);
        var after = await PreviewCountsAsync(service);
        Assert.False(after.ContainsKey("feature:plugin.gpu-top-bar.licence.valid"));
        Assert.Equal(1, after["feature:plugin.ocr.licence.valid"]);
    }

    private static string FeatureKey(string name) => FeatureUsageKeys.Key(FeatureUsageKeys.Feature, name);
}
