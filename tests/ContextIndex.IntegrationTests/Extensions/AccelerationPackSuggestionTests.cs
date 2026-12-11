// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The suggestion to install the acceleration pack that serves a GPU or NPU (<see cref="AccelerationPackSuggestionService"/>): the mapping from a
/// device to a pack comes from the pack's hardware declaration (NVIDIA, AMD, Intel, NPU, nothing for an unknown vendor), nothing is suggested for
/// an active pack, while plugins are off or to a non-administrator, an installed pack leads to its activation and a pack that cannot be installed
/// here to its guide; a dismissal is kept per user, audited (old → new) and can be reset; the usage counts are allow-listed and de-duplicated.
/// </summary>
public sealed class AccelerationPackSuggestionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PluginRequirements Hardware(string kind, string[] vendors, string[]? systems = null) =>
        new(null, null, null, [new PluginHardwareRequirement(kind, vendors, systems)], null);

    private static AcceleratorPack Pack(string id, string name, PluginRequirements requirements, bool installed = false, bool canInstall = true) =>
        new(id, name, requirements, installed, canInstall, "/admin/plugins/store?plugin=" + id);

    /// <summary>The four official packs as their manifests declare them.</summary>
    private static readonly AcceleratorPack[] Packs =
    [
        Pack("test.nvidia", "NVIDIA acceleration", Hardware("gpu", ["nvidia"])),
        Pack("test.amd", "AMD acceleration", Hardware("gpu", ["amd"])),
        Pack("test.intel", "Intel acceleration", Hardware("gpu", ["intel"])),
        Pack("test.npu", "NPU acceleration", Hardware("npu", ["amd", "intel", "qualcomm", "apple"])),
    ];

    private static PluginHostPlatform Host(string os, params (string Kind, string Vendor, string Name)[] devices) =>
        new(os, "x64", 26200, devices.Select(d => new PluginHostDevice(d.Kind, d.Vendor, d.Name)).ToList());

    private static readonly IReadOnlySet<string> NoneActive = new HashSet<string>();

    [Theory]
    [InlineData("gpu", "nvidia", "NVIDIA GeForce RTX 5080", "test.nvidia")]
    [InlineData("gpu", "amd", "AMD Radeon RX 9070 XT", "test.amd")]
    [InlineData("gpu", "intel", "Intel Arc B580", "test.intel")]
    [InlineData("npu", "intel", "Intel AI Boost", "test.npu")]
    [InlineData("npu", "amd", "AMD Ryzen AI", "test.npu")]
    [InlineData("npu", "qualcomm", "Snapdragon X NPU", "test.npu")]
    public void A_device_maps_to_the_pack_that_declares_its_kind_and_vendor(string kind, string vendor, string name, string pluginId)
    {
        var suggestion = Assert.Single(AccelerationPackSuggestionService.Suggest(Host("windows", (kind, vendor, name)), Packs, NoneActive));
        Assert.Equal(pluginId, suggestion.PluginId);
        Assert.Equal(name, suggestion.DeviceName);
        Assert.Equal(AccelerationPackActions.Install, suggestion.Action);
        Assert.Equal("/admin/plugins/store?plugin=" + pluginId, suggestion.Link);
    }

    [Theory]
    [InlineData("gpu", "other", "Some GPU")]
    [InlineData("gpu", "apple", "Apple GPU")]
    [InlineData("npu", "other", "Some NPU")]
    [InlineData("gpu", "qualcomm", "Adreno")]
    public void A_device_of_an_unknown_vendor_or_a_kind_no_pack_declares_gets_no_suggestion(string kind, string vendor, string name) =>
        Assert.Empty(AccelerationPackSuggestionService.Suggest(Host("windows", (kind, vendor, name)), Packs, NoneActive));

    [Fact]
    public void Every_device_of_a_machine_is_suggested_its_own_pack_and_identical_devices_once()
    {
        var host = Host("windows", ("gpu", "nvidia", "NVIDIA GeForce RTX 5080"), ("gpu", "nvidia", "NVIDIA  GeForce RTX 5080"), ("gpu", "amd", "AMD Radeon Graphics"),
            ("npu", "amd", "AMD Ryzen AI"));
        var suggestions = AccelerationPackSuggestionService.Suggest(host, Packs, NoneActive);
        Assert.Equal(["test.nvidia", "test.amd", "test.npu"], suggestions.Select(s => s.PluginId));
        Assert.Equal(["nvidia", "amd", "npu"], suggestions.Select(s => s.Bucket));
    }

    [Fact]
    public void A_hardware_entry_limited_to_other_operating_systems_does_not_serve_the_device()
    {
        var linuxOnly = Pack("test.rocm", "ROCm", Hardware("gpu", ["amd"], ["linux"]));
        Assert.Empty(AccelerationPackSuggestionService.Suggest(Host("windows", ("gpu", "amd", "Radeon")), [linuxOnly], NoneActive));
        Assert.Single(AccelerationPackSuggestionService.Suggest(Host("linux", ("gpu", "amd", "Radeon")), [linuxOnly], NoneActive));
        // A pack that does not run on this operating system or architecture never serves a device.
        var windowsOnly = Pack("test.win", "Windows only", new PluginRequirements(["windows"], ["arm64"], null, [new PluginHardwareRequirement("gpu", ["amd"], null)], null));
        Assert.Empty(AccelerationPackSuggestionService.Suggest(Host("windows", ("gpu", "amd", "Radeon")), [windowsOnly], NoneActive));
    }

    [Fact]
    public void An_active_pack_is_not_suggested_an_installed_one_leads_to_its_activation_and_one_that_cannot_be_installed_to_its_guide()
    {
        var host = Host("windows", ("gpu", "nvidia", "NVIDIA GeForce RTX 5080"));
        Assert.Empty(AccelerationPackSuggestionService.Suggest(host, Packs, new HashSet<string> { "test.nvidia" }));

        var installed = Assert.Single(AccelerationPackSuggestionService.Suggest(host, [Pack("test.nvidia", "NVIDIA acceleration", Hardware("gpu", ["nvidia"]), installed: true)], NoneActive));
        Assert.Equal(AccelerationPackActions.Activate, installed.Action);
        Assert.Equal("/admin/plugins/test.nvidia", installed.Link);

        var closed = Assert.Single(AccelerationPackSuggestionService.Suggest(host, [Pack("test.nvidia", "NVIDIA acceleration", Hardware("gpu", ["nvidia"]), canInstall: false)], NoneActive));
        Assert.Equal(AccelerationPackActions.Docs, closed.Action);
        Assert.Null(closed.Link);
    }

    [Fact]
    public void A_device_is_identified_by_its_kind_vendor_and_normalized_name()
    {
        Assert.Equal("gpu:nvidia:nvidia geforce rtx 5080", AccelerationPackSuggestionService.DeviceKey(new PluginHostDevice("gpu", "nvidia", "  NVIDIA  GeForce\tRTX 5080 ")));
        Assert.Equal(AccelerationPackSuggestionService.DeviceKey(new PluginHostDevice("gpu", "amd", "Radeon")),
            AccelerationPackSuggestionService.DeviceKey(new PluginHostDevice("gpu", "amd", "RADEON")));
        Assert.NotEqual(AccelerationPackSuggestionService.DeviceKey(new PluginHostDevice("gpu", "amd", "Radeon")),
            AccelerationPackSuggestionService.DeviceKey(new PluginHostDevice("npu", "amd", "Radeon")));
    }

    private sealed class FakeOffers(IReadOnlyList<AcceleratorPack> packs) : IPluginOffers
    {
        public Task<IReadOnlyList<AcceleratorPack>> AcceleratorPacksAsync(AccessScope scope, CancellationToken cancellationToken) => Task.FromResult(packs);
        public Task<PluginOffer?> FindAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken) => Task.FromResult<PluginOffer?>(null);
    }

    private static readonly DateTimeOffset Start = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static Task<TestEnvironment> CreateAsync(ManualTimeProvider time, bool pluginsEnabled = true, IReadOnlyList<AcceleratorPack>? packs = null,
        PluginHostPlatform? host = null) =>
        TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = pluginsEnabled ? "true" : "false" },
            configureServices: services =>
            {
                services.AddSingleton<TimeProvider>(time);
                services.AddScoped<IPluginOffers>(_ => new FakeOffers(packs ?? Packs));
                services.AddSingleton<Func<PluginHostPlatform>>(_ => () => host ?? Host("windows", ("gpu", "nvidia", "NVIDIA GeForce RTX 5080"), ("gpu", "amd", "AMD Radeon Graphics")));
            });

    private static async Task<T> InScopeAsync<T>(TestEnvironment env, Func<IAccelerationPackSuggestions, Task<T>> action)
    {
        await using var scope = env.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IAccelerationPackSuggestions>());
    }

    private static AccessScope User(string id) => TestEnvironment.Admin with { UserId = id, DisplayName = id };

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action)
    {
        await using var scope = env.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct);
    }

    [Fact]
    public async Task The_suggestions_of_this_machine_are_listed_for_an_administrator_only_and_never_while_plugins_are_off()
    {
        var time = new ManualTimeProvider(Start);
        await using (var env = await CreateAsync(time))
        {
            var list = await InScopeAsync(env, s => s.ListAsync(User("alice"), Ct));
            Assert.Equal(["test.nvidia", "test.amd"], list.Suggestions.Select(s => s.PluginId));
            Assert.Equal(0, list.Hidden);
            var reader = TestEnvironment.Admin with { IsAdministrator = false, UserId = "reader" };
            Assert.Empty((await InScopeAsync(env, s => s.ListAsync(reader, Ct))).Suggestions);
        }
        await using var off = await CreateAsync(time, pluginsEnabled: false);
        Assert.Empty((await InScopeAsync(off, s => s.ListAsync(User("alice"), Ct))).Suggestions);
    }

    [Fact]
    public async Task A_dismissal_is_kept_per_user_and_audited_with_old_and_new_and_expires_only_for_not_now()
    {
        var time = new ManualTimeProvider(Start);
        await using var env = await CreateAsync(time);
        var alice = User("alice");
        var nvidia = (await InScopeAsync(env, s => s.ListAsync(alice, Ct))).Suggestions.First(s => s.PluginId == "test.nvidia");

        await InScopeAsync(env, async s => { await s.DismissAsync(alice, nvidia.Key, forever: false, Ct); return 0; });
        await InScopeAsync(env, async s => { await s.DismissAsync(alice, nvidia.Key, forever: false, Ct); return 0; });
        var hidden = await InScopeAsync(env, s => s.ListAsync(alice, Ct));
        Assert.Equal(["test.amd"], hidden.Suggestions.Select(s => s.PluginId));
        Assert.Equal(1, hidden.Hidden);
        var first = Assert.Single(await AuditAsync(env, "plugin.acceleration-suggestion-dismissed"));
        Assert.Equal("alice", first.Actor);
        Assert.Equal("suggestion: shown → not now", first.Details);
        Assert.Contains("NVIDIA GeForce RTX 5080", first.Target, StringComparison.Ordinal);

        // Another user still sees it; the dismissal is per user.
        Assert.Equal(2, (await InScopeAsync(env, s => s.ListAsync(User("bob"), Ct))).Suggestions.Count);

        // "Not now" comes back after a week; "Don't suggest again" does not.
        time.Advance(AccelerationPackSuggestionService.Snooze + TimeSpan.FromMinutes(1));
        Assert.Equal(2, (await InScopeAsync(env, s => s.ListAsync(alice, Ct))).Suggestions.Count);
        await InScopeAsync(env, async s => { await s.DismissAsync(alice, nvidia.Key, forever: true, Ct); return 0; });
        time.Advance(TimeSpan.FromDays(365));
        Assert.Equal(["test.amd"], (await InScopeAsync(env, s => s.ListAsync(alice, Ct))).Suggestions.Select(s => s.PluginId));
        var audit = await AuditAsync(env, "plugin.acceleration-suggestion-dismissed");
        Assert.Equal(["suggestion: shown → not now", "suggestion: shown → dismissed for good"], audit.Select(a => a.Details));
    }

    [Fact]
    public async Task Resetting_shows_every_dismissed_suggestion_again_and_is_audited_once()
    {
        var time = new ManualTimeProvider(Start);
        await using var env = await CreateAsync(time);
        var alice = User("alice");
        foreach (var s in (await InScopeAsync(env, x => x.ListAsync(alice, Ct))).Suggestions)
            await InScopeAsync(env, async x => { await x.DismissAsync(alice, s.Key, forever: true, Ct); return 0; });
        var none = await InScopeAsync(env, s => s.ListAsync(alice, Ct));
        Assert.Empty(none.Suggestions);
        Assert.Equal(2, none.Hidden);

        await InScopeAsync(env, async s => { await s.ResetAsync(alice, Ct); return 0; });
        await InScopeAsync(env, async s => { await s.ResetAsync(alice, Ct); return 0; });
        var again = await InScopeAsync(env, s => s.ListAsync(alice, Ct));
        Assert.Equal(2, again.Suggestions.Count);
        Assert.Equal(0, again.Hidden);
        var reset = Assert.Single(await AuditAsync(env, "plugin.acceleration-suggestion-reset"));
        Assert.Equal("alice", reset.Actor);
        Assert.Equal("dismissed suggestions: 2 → 0", reset.Details);
    }

    [Fact]
    public async Task Dismissing_a_suggestion_that_does_not_exist_is_refused_and_nothing_is_recorded()
    {
        var time = new ManualTimeProvider(Start);
        await using var env = await CreateAsync(time);
        await Assert.ThrowsAsync<NotFoundException>(() => InScopeAsync(env, async s => { await s.DismissAsync(User("alice"), "test.unknown|gpu:nvidia:x", true, Ct); return 0; }));
        Assert.Empty(await AuditAsync(env, "plugin.acceleration-suggestion-dismissed"));
    }

    [Fact]
    public void Usage_counts_use_allow_listed_keys_and_the_suggestion_is_counted_once_per_device_and_day()
    {
        Assert.Equal(14, AccelerationPackSuggestionUsage.Names.Count());
        Assert.All(AccelerationPackSuggestionUsage.Names, name => Assert.True(FeatureUsageKeys.IsAllowed("feature:" + name), name));

        var time = new ManualTimeProvider(Start);
        var counters = new FeatureUsageCounters { Enabled = true };
        var usage = new AccelerationPackSuggestionUsage(new ExtensionUsageMeter(counters), time);
        var nvidia = AccelerationPackSuggestionService.Suggest(Host("windows", ("gpu", "nvidia", "NVIDIA GeForce RTX 5080")), Packs, NoneActive).Single();
        var npu = AccelerationPackSuggestionService.Suggest(Host("windows", ("npu", "intel", "Intel AI Boost")), Packs, NoneActive).Single();
        usage.Shown(nvidia);
        usage.Shown(nvidia);
        usage.Shown(npu);
        time.Advance(TimeSpan.FromHours(30));
        usage.Shown(nvidia);
        usage.InstallClicked(nvidia);
        usage.DocsClicked();
        usage.Dismissed(forever: false);
        usage.Dismissed(forever: true);
        usage.Reset();
        var counts = counters.Drain();
        Assert.Equal(2, counts["feature:accelerators.pack-suggestion.shown.nvidia"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.shown.npu"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.install-clicked.nvidia"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.docs-clicked"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.not-now"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.dismissed"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.reset"]);
        Assert.All(counts.Keys, key => Assert.True(FeatureUsageKeys.IsAllowed(key), key));
    }
}
