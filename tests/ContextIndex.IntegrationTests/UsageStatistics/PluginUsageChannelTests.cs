// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The plugin usage channel (plugin API 1.6, <see cref="IPluginHost.Usage"/>): first-party meters reach the preview and the report by name, other
/// plugins only as the totals <c>plugin.third-party.*</c>; undeclared and malformed names are dropped; the per-plugin cap; daily states once per
/// day; nothing is recorded while usage statistics or their feature usage are off; the allow-list holds the first-party plugins' meters; a plugin
/// is first-party only when its package is signed with a first-party publisher key, never because of its id.
/// </summary>
public sealed class PluginUsageChannelTests
{
    private const string GpuTopBar = "contextindex.gpu-top-bar";
    private const string ThirdParty = "acme.proto-analyzer";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The usage channel the runtime gives a plugin; first-party ids are taken as signed with a first-party key here.</summary>
    private static IPluginUsage Usage(TestEnvironment env, string pluginId, params string[] declared) =>
        Usage(env, pluginId, PluginUsageKeys.HasFirstPartyId(pluginId), declared);

    private static IPluginUsage Usage(TestEnvironment env, string pluginId, bool signedFirstParty, params string[] declared) =>
        ((IPluginHost)new PluginHostServices(env.Services.GetRequiredService<PluginRuntime>(), pluginId, "sha-" + pluginId, null, declared, signedFirstParty)).Usage;

    private static async Task<Dictionary<string, long>> PreviewCountsAsync(UsageStatisticsService service)
    {
        var json = await service.PreviewJsonAsync(Ct);
        using var preview = JsonDocument.Parse(json);
        return preview.RootElement.TryGetProperty("features", out var features)
            ? features.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64())
            : [];
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task First_party_meters_reach_the_preview_by_name_and_undeclared_names_are_dropped(TestDatabase database)
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        var usage = Usage(env, GpuTopBar, "licence.valid", "shown.memory", "mode.*");
        Assert.True(usage.IsEnabled);

        usage.Count("licence.valid");
        usage.Count("shown.memory", 5);
        usage.Set("mode", "selected");
        usage.Set("mode", "selected");               // the same state on the same day: counted once
        usage.Count("shown.temperature");            // on the allow-list, but not declared by this manifest
        usage.Count("mode");                         // "mode.*" declares the classes, not "mode" itself
        usage.Count("Licence.Valid");                // upper case
        usage.Count(@"C:\Users\sentinel\notes.txt"); // a path can never be a meter name
        usage.Count("licence.valid", 0);             // amounts below 1 are dropped
        usage.Set("mode", "selected path");

        var counts = await PreviewCountsAsync(service);
        Assert.Equal(1, counts["feature:plugin.gpu-top-bar.licence.valid"]);
        Assert.Equal(5, counts["feature:plugin.gpu-top-bar.shown.memory"]);
        Assert.Equal(1, counts["feature:plugin.gpu-top-bar.mode.selected"]);
        Assert.Equal(2, counts[FeatureKey(PluginUsageKeys.DroppedUndeclared)]);
        Assert.Equal(4, counts[FeatureKey(PluginUsageKeys.DroppedInvalid)]);
        Assert.False(counts.ContainsKey("feature:plugin.gpu-top-bar.shown.temperature"));
        Assert.DoesNotContain(counts.Keys, k => k.Contains("sentinel", StringComparison.OrdinalIgnoreCase));
        // The settings preview lists exactly these plugin meters.
        Assert.Equal(["feature:plugin.gpu-top-bar.licence.valid", "feature:plugin.gpu-top-bar.mode.selected", "feature:plugin.gpu-top-bar.shown.memory"],
            UsagePluginMeters.FromReportJson(await service.PreviewJsonAsync(Ct))!.Select(m => m.Key));
        // Stored like every feature count (the preview flushed them), so a send carries them.
        Assert.Equal(1, await env.WithScopeAsync(async sp =>
            (await sp.GetRequiredService<ContextIndexDbContext>().FeatureUsage.AsNoTracking().SingleAsync(f => f.Key == "feature:plugin.gpu-top-bar.licence.valid", Ct)).Count));
    }

    [Fact]
    public async Task Third_party_meters_are_only_totals_without_any_plugin_or_meter_name()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var usage = Usage(env, ThirdParty, "files.parsed", "dialect.*");
        var other = Usage(env, "acme.other-plugin", "runs");

        usage.Count("files.parsed", 3);
        usage.Count("files.parsed");
        usage.Set("dialect", "proto3");
        usage.Set("dialect", "proto3");
        usage.Count("secret-meter");                 // undeclared
        other.Count("runs");

        var json = await service.PreviewJsonAsync(Ct);
        var counts = await PreviewCountsAsync(service);
        Assert.Equal(5, counts[FeatureKey(PluginUsageKeys.ThirdPartyCount)]);
        Assert.Equal(1, counts[FeatureKey(PluginUsageKeys.ThirdPartyState)]);
        Assert.Equal(2, counts[FeatureKey(PluginUsageKeys.ThirdPartyPluginDays)]);
        Assert.Equal(1, counts[FeatureKey(PluginUsageKeys.DroppedUndeclared)]);
        foreach (var leak in new[] { "acme", "proto", "files.parsed", "dialect", "secret-meter", "runs" })
            Assert.DoesNotContain(leak, json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task With_usage_statistics_or_feature_usage_off_nothing_is_recorded()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        var channel = env.Services.GetRequiredService<PluginUsageChannel>();
        var first = Usage(env, GpuTopBar, "licence.valid", "mode.*");
        var third = Usage(env, ThirdParty, "files");

        await service.SetEnabledAsync(false, "admin", null, UsageAuditChannels.Ui, Ct);
        Assert.False(first.IsEnabled);
        first.Count("licence.valid");
        first.Set("mode", "all");
        third.Count("files", 10);
        first.Count("undeclared");
        Assert.Empty(counters.Snapshot());
        await env.Services.GetRequiredService<FeatureUsageStore>().FlushAsync(Ct);
        Assert.Equal(0, await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().FeatureUsage.CountAsync(Ct)));

        // On again, but without feature usage: still nothing.
        await service.SetEnabledAsync(true, "admin", null, UsageAuditChannels.Ui, Ct);
        await service.SetFeatureUsageAsync(false, "admin", null, UsageAuditChannels.Ui, Ct);
        first.Count("licence.valid");
        first.Set("mode", "all");
        third.Count("files");
        Assert.Empty(counters.Snapshot());
        channel.DailySnapshot();
        Assert.Empty(counters.Snapshot());

        // Feature usage on again: a state set while it was off is not reported later, only new meters are.
        await service.SetFeatureUsageAsync(true, "admin", null, UsageAuditChannels.Ui, Ct);
        channel.DailySnapshot();
        Assert.Empty(counters.Snapshot());
        first.Count("licence.valid");
        Assert.Equal(new Dictionary<string, long> { ["feature:plugin.gpu-top-bar.licence.valid"] = 1 }, counters.Snapshot());
    }

    [Fact]
    public void A_first_party_name_that_is_not_allow_listed_is_dropped_and_the_cap_bounds_the_names()
    {
        var counters = new FeatureUsageCounters();
        var channel = new PluginUsageChannel(counters);
        var newer = channel.For(GpuTopBar, ["future.meter", "licence.*"], signedFirstParty: true);
        newer.Count("future.meter");
        newer.Count("licence.valid");
        Assert.Equal(1, counters.Snapshot()[FeatureKey(PluginUsageKeys.DroppedNotAllowListed)]);
        Assert.Equal(1, counters.Snapshot()["feature:plugin.gpu-top-bar.licence.valid"]);

        counters.Clear();
        var many = channel.For(ThirdParty, ["run.*"]);
        for (var i = 0; i < PluginUsageMeters.MaxNamesPerPlugin + 44; i++) many.Count($"run.n{i}");
        many.Count("run.n0");                         // a name already counted stays countable after the cap
        var snapshot = counters.Snapshot();
        Assert.Equal(PluginUsageMeters.MaxNamesPerPlugin + 1, snapshot[FeatureKey(PluginUsageKeys.ThirdPartyCount)]);
        Assert.Equal(44, snapshot[FeatureKey(PluginUsageKeys.DroppedLimit)]);
        Assert.Equal(PluginUsageMeters.MaxNamesPerPlugin, channel.Snapshot()[ThirdParty].Count);
        // A plugin id whose short form would be one of the channel's own names never gets keys of its own.
        Assert.Null(PluginUsageKeys.FirstPartyName("contextindex.third-party", "count", signedFirstParty: true));
        Assert.Null(PluginUsageKeys.FirstPartyName("contextindex.", "count", signedFirstParty: true));
        Assert.Null(PluginUsageKeys.FirstPartyName(ThirdParty, "count", signedFirstParty: true));
        Assert.Equal("plugin.gpu-top-bar.mode.all", PluginUsageKeys.FirstPartyName(GpuTopBar, "mode.all", signedFirstParty: true));
        // The id alone is not enough: without the first-party publisher key the plugin is a third party.
        Assert.Null(PluginUsageKeys.FirstPartyName(GpuTopBar, "mode.all", signedFirstParty: false));
    }

    [Fact]
    public void A_daily_state_counts_once_per_day_while_it_is_current()
    {
        var counters = new FeatureUsageCounters();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 27, 22, 0, 0, TimeSpan.Zero));
        var channel = new PluginUsageChannel(counters, clock);
        var usage = channel.For(GpuTopBar, ["mode.*"], signedFirstParty: true);
        const string Selected = "feature:plugin.gpu-top-bar.mode.selected";
        const string All = "feature:plugin.gpu-top-bar.mode.all";

        usage.Set("mode", "selected");
        usage.Set("mode", "selected");
        channel.DailySnapshot();
        Assert.Equal(1, counters.Snapshot()[Selected]);

        clock.Advance(TimeSpan.FromHours(3));         // the next UTC day
        channel.DailySnapshot();
        Assert.Equal(2, counters.Snapshot()[Selected]);

        usage.Set("mode", "all");                     // a change counts the new class for the day; the snapshot then counts only it
        clock.Advance(TimeSpan.FromDays(1));
        channel.DailySnapshot();
        Assert.Equal(2, counters.Snapshot()[Selected]);
        Assert.Equal(2, counters.Snapshot()[All]);
    }

    [Fact]
    public void The_allow_list_holds_every_first_party_plugin_meter_and_the_channel_keys()
    {
        foreach (var key in PluginUsageKeys.ChannelKeys) Assert.True(FeatureUsageKeys.IsAllowed(FeatureKey(key)), key);
        var plugin = FeatureUsageKeys.Allowed[FeatureUsageKeys.Feature].Where(n => n.StartsWith(PluginUsageKeys.Prefix, StringComparison.Ordinal)).ToList();
        // The first-party plugins' meters (the premium repository's tests check each plugin's names against this list), plus the three
        // third-party totals.
        var families = new Dictionary<string, int>
        {
            ["parallel-indexing"] = 74, ["gpu-top-bar"] = 36, ["token-analytics"] = 101, ["ocr"] = 73, ["npu-acceleration"] = 28,
            ["nvidia-acceleration"] = 36, ["amd-acceleration"] = 13, ["intel-acceleration"] = 13, ["qdrant-vector-search"] = 77, ["chat-attachments"] = 10,
        };
        foreach (var (family, count) in families)
            Assert.True(count == plugin.Count(n => n.StartsWith("plugin." + family + ".", StringComparison.Ordinal)), family);
        Assert.Equal(3, plugin.Count(n => n.StartsWith("plugin.third-party.", StringComparison.Ordinal)));
        foreach (var name in plugin)
        {
            var meter = name[(name.IndexOf('.', PluginUsageKeys.Prefix.Length) + 1)..];
            if (!name.StartsWith("plugin.third-party.", StringComparison.Ordinal))
                Assert.Contains(families.Keys, f => name.StartsWith("plugin." + f + ".", StringComparison.Ordinal));
            Assert.True(PluginUsageMeters.IsValidName(meter), name);
            // The receiver's key grammar: category:name, at most 100 characters for the name.
            Assert.True(name.Length <= 100, name);
        }
    }

    [Fact]
    public async Task A_plugin_that_only_calls_itself_contextindex_is_counted_in_the_third_party_totals()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        // The same id and names as the real GPU top-bar plugin, but not signed with a first-party publisher key.
        var impostor = Usage(env, GpuTopBar, signedFirstParty: false, "licence.valid", "mode.*");
        impostor.Count("licence.valid", 7);
        impostor.Set("mode", "selected");

        var json = await service.PreviewJsonAsync(Ct);
        var counts = await PreviewCountsAsync(service);
        Assert.Equal(7, counts[FeatureKey(PluginUsageKeys.ThirdPartyCount)]);
        Assert.Equal(1, counts[FeatureKey(PluginUsageKeys.ThirdPartyState)]);
        Assert.Equal(1, counts[FeatureKey(PluginUsageKeys.ThirdPartyPluginDays)]);
        Assert.DoesNotContain(counts.Keys, k => k.StartsWith("feature:plugin.gpu-top-bar.", StringComparison.Ordinal));
        Assert.DoesNotContain("gpu-top-bar", json, StringComparison.Ordinal);
        Assert.DoesNotContain(UsagePluginMeters.FromReportJson(json)!, m => m.Key.StartsWith("feature:plugin.gpu-top-bar.", StringComparison.Ordinal));

        // The daily snapshot keeps it a third party.
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Clear();
        env.Services.GetRequiredService<PluginUsageChannel>().DailySnapshot();
        Assert.DoesNotContain(counters.Snapshot().Keys, k => k.StartsWith("feature:plugin.gpu-top-bar.", StringComparison.Ordinal));
    }

    private static string FeatureKey(string name) => FeatureUsageKeys.Key(FeatureUsageKeys.Feature, name);
}
