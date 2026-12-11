// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The extension point top-bar-indicators with a fake contribution: without one nothing changes; with one its figures reach administrators
/// only, checked and shortened, with the monitoring module's devices (stable history keys) and the user's own settings; settings are validated
/// against the contribution's form, stored per user (kept while the contribution refuses) and audited with old → new; a contribution that
/// refuses shows nothing silently, one that fails or is too slow is reported as a fallback.
/// </summary>
public sealed class TopBarIndicatorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly AccessScope Admin = TestEnvironment.Admin;
    private static readonly AccessScope OtherAdmin = Admin with { UserId = "other-admin", DisplayName = "other-admin" };
    private const string Key = "test.plugin/gpu";

    /// <summary>A GPU contribution: "show" default / all / none, labels from the device names; refuses, fails or stalls on request.</summary>
    private sealed class TestTopBar() : TestExtension("gpu"), ITopBarIndicatorProvider
    {
        public string Behaviour { get; set; } = "ok";
        public List<TopBarIndicatorRequest> Requests { get; } = [];

        public async Task<TopBarIndicatorResult> GetFiguresAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken)
        {
            await BehaveAsync();
            lock (Requests) Requests.Add(request);
            var show = request.Settings.GetValueOrDefault("show")?.FirstOrDefault() ?? "default";
            var gpus = request.Devices.Where(d => d.Kind == "gpu").ToList();
            var shown = show switch { "all" => gpus, "none" => [], _ => gpus.Take(1).ToList() };
            var figures = shown.Select(g => new TopBarFigure(g.Key, g.Name, g.UtilizationPercent, null, $"{g.Name}: memory {g.MemoryPercent} %")).ToList();
            if (show == "all")
            {
                // Invalid keys and duplicates are dropped; texts are shortened and made plain.
                figures.Add(new TopBarFigure("Bad Key", "x", 1));
                figures.Add(new TopBarFigure(gpus[0].Key, "duplicate", 1));
                figures.Add(new TopBarFigure("long", new string('L', 60) + "\n<b>", 250, null, null, "warning"));
            }
            return new TopBarIndicatorResult(figures, [TopBarBuiltInFigures.Gpu, "unknown-figure"]);
        }

        public async Task<TopBarSettingsForm> GetSettingsAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken)
        {
            await BehaveAsync();
            return new TopBarSettingsForm("GPU usage", null,
            [
                new TopBarSettingField("show", "Show", TopBarSettingKinds.Choice, [new("default", "The default GPU"), new("all", "All GPUs"), new("none", "None")],
                    request.Settings.GetValueOrDefault("show") ?? ["default"]),
                new TopBarSettingField("devices", "GPUs", TopBarSettingKinds.MultiSelect,
                    request.Devices.Select(d => new TopBarSettingOption(d.Key, d.Name)).ToList(), request.Settings.GetValueOrDefault("devices") ?? []),
                new TopBarSettingField("Bad Key", "dropped", TopBarSettingKinds.Choice, [new("a", "A")], ["a"]),
            ]);
        }

        private async Task BehaveAsync()
        {
            switch (Behaviour)
            {
                case "refuse": throw new PluginWorkRefusedException("trial-ended");
                case "fail": throw new InvalidOperationException("broken");
                case "slow": await Task.Delay(TimeSpan.FromSeconds(5)); break;
            }
        }
    }

    private static ResourceSnapshot Snapshot() => new()
    {
        Timestamp = DateTimeOffset.UtcNow, Platform = "windows", Architecture = "x64", OperatingSystem = "Windows", Runtime = ".NET 11",
        Cpu = new CpuMetrics { LogicalCores = 8 }, Memory = new MemoryMetrics(), Process = new ProcessMetrics(),
        Gpus =
        [
            new GpuMetrics
            {
                Id = "luid:0x00000000_0x0001", Name = "NVIDIA GeForce RTX 4090", Source = "dxcore+pdh", DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia,
                UtilizationPercent = 42, MemoryUsedBytes = 6L << 30, MemoryTotalBytes = 24L << 30, PciAddress = "0000:01:00.0",
            },
            new GpuMetrics
            {
                Id = "luid:0x00000000_0x0002", Name = "Intel(R) UHD Graphics 770", Source = "dxcore+pdh", DeviceType = GpuDeviceTypes.Integrated, Vendor = GpuVendorCodes.Intel,
                UtilizationPercent = 3, SharedMemoryUsedBytes = 1L << 30, SharedMemoryTotalBytes = 16L << 30,
            },
            new GpuMetrics
            {
                Id = "luid:0x00000000_0x0003", Name = "NPU Compute Accelerator Device", Source = "dxcore", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu,
                Vendor = GpuVendorCodes.Amd, UtilizationPercent = 12,
            },
        ],
    };

    private static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver, TopBarIndicatorService Service, TestTopBar Plugin)> CreateAsync(
        TestDatabase database = TestDatabase.Sqlite, bool withContribution = true)
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(database: database, configureServices: s => s.AddSingleton<IExtensionPointResolver>(resolver));
        var plugin = new TestTopBar();
        if (withContribution) resolver.Add(PluginExtensionPoints.TopBarIndicators, plugin);
        var service = new TopBarIndicatorService(resolver, env.Services.GetRequiredService<ExtensionStateStore>(), env.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<TopBarIndicatorService>.Instance) { Snapshot = Snapshot };
        return (env, resolver, service, plugin);
    }

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "top-bar.settings-changed").OrderBy(a => a.Id).ToListAsync(Ct));

    [Fact]
    public async Task Without_a_contribution_nothing_changes_and_the_host_registers_the_point()
    {
        var (env, _, service, _) = await CreateAsync(withContribution: false);
        await using var _env = env;
        Assert.Same(TopBarIndicatorsView.Empty, await service.GetAsync(Admin, Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetSettingsAsync(Admin, Key, Ct));
        Assert.IsType<TopBarIndicatorService>(env.Services.GetRequiredService<ITopBarIndicators>());
        Assert.NotNull(PluginExtensionPoints.Find(PluginExtensionPoints.TopBarIndicators));
    }

    [Fact]
    public async Task Administrators_get_the_checked_figures_with_the_monitored_devices_and_the_built_in_gpu_figure_is_replaced()
    {
        var (env, _, service, plugin) = await CreateAsync();
        await using var _env = env;
        var view = await service.GetAsync(Admin, Ct);
        var contribution = Assert.Single(view.Contributions);
        Assert.Equal((Key, "Test gpu"), (contribution.Key, contribution.DisplayName));
        var figure = Assert.Single(contribution.Figures);
        var keys = GpuDeviceHistory.Keys(Snapshot().Gpus);
        Assert.Equal((keys["luid:0x00000000_0x0001"], "NVIDIA GeForce RTX 4090", 42d), (figure.Key, figure.Label, figure.Percent));
        Assert.Equal([TopBarBuiltInFigures.Gpu], view.Replaced);

        // The devices the contribution got: every GPU and NPU with its stable key, memory figure and history metric names.
        var request = plugin.Requests[^1];
        Assert.Equal(3, request.Devices.Count);
        var igpu = request.Devices[1];
        Assert.Equal((keys["luid:0x00000000_0x0002"], "integrated", true, 6.2), (igpu.Key, igpu.DeviceType, igpu.SharedMemory, igpu.MemoryPercent));
        Assert.Equal(GpuDeviceHistory.Utilization(igpu.Key), igpu.UtilizationMetric);
        Assert.Equal("npu", request.Devices[2].Kind);
        Assert.Empty(request.Settings);

        // Nobody else sees anything.
        Assert.Empty((await service.GetAsync(Admin with { IsAdministrator = false }, Ct)).Contributions);
        Assert.Empty((await service.GetAsync(AccessScope.Anonymous, Ct)).Contributions);
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.GetSettingsAsync(Admin with { IsAdministrator = false }, Key, Ct));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Settings_are_validated_against_the_form_stored_per_user_and_audited(TestDatabase database)
    {
        var (env, _, service, plugin) = await CreateAsync(database);
        await using var _env = env;
        var form = (await service.GetSettingsAsync(Admin, Key, Ct)).Form;
        // The invalid field is dropped.
        Assert.Equal(["show", "devices"], form.Fields.Select(f => f.Key));

        await AssertInvalidAsync(new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["sometimes"] }, "show");
        await AssertInvalidAsync(new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["all", "none"] }, "show");
        await AssertInvalidAsync(new Dictionary<string, IReadOnlyList<string>> { ["colour"] = ["red"] }, "colour");
        await AssertInvalidAsync(new Dictionary<string, IReadOnlyList<string>> { ["devices"] = ["not-a-device"] }, "devices");
        Assert.Empty(await AuditAsync(env));

        var saved = await service.SaveSettingsAsync(Admin, new TopBarSettingsRequest(Key, new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["all"] }), Ct);
        Assert.Equal(["all"], saved.Form.Fields[0].Values);
        var view = await service.GetAsync(Admin, Ct);
        var figures = Assert.Single(view.Contributions).Figures;
        // Two GPUs, the duplicate and the invalid key dropped, the long label shortened to plain text, the percentage clamped.
        Assert.Equal(3, figures.Count);
        var longFigure = figures[2];
        Assert.Equal(TopBarIndicatorService.MaxLabel, longFigure.Label.Length);
        Assert.EndsWith("…", longFigure.Label);
        Assert.DoesNotContain("\n", longFigure.Label);
        Assert.Equal((100d, "warning"), (longFigure.Percent, longFigure.Status));
        Assert.Equal(["all"], plugin.Requests[^1].Settings["show"]);

        // Another administrator keeps his own (default) settings.
        Assert.Single(Assert.Single((await service.GetAsync(OtherAdmin, Ct)).Contributions).Figures);

        var audit = Assert.Single(await AuditAsync(env));
        Assert.Equal((Key, "local-admin"), (audit.Target, audit.Actor));
        Assert.Contains("Show", audit.Details);
        Assert.Contains("The default GPU (default)", audit.Details);
        Assert.Contains("All GPUs (all)", audit.Details);

        // The same values again: no new audit entry. Devices chosen: the entry names them.
        await service.SaveSettingsAsync(Admin, new TopBarSettingsRequest(Key, new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["all"] }), Ct);
        Assert.Single(await AuditAsync(env));
        var gpu = form.Fields[1].Options[0];
        await service.SaveSettingsAsync(Admin, new TopBarSettingsRequest(Key, new Dictionary<string, IReadOnlyList<string>> { ["devices"] = [gpu.Value] }), Ct);
        var second = (await AuditAsync(env))[^1];
        Assert.Contains($"+{gpu.Label} ({gpu.Value})", second.Details);
        // Fields that were left out kept their values.
        Assert.Equal(["all"], (await service.GetSettingsAsync(Admin, Key, Ct)).Form.Fields[0].Values);

        // Read-only API keys and accounts without a user id change nothing.
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.SaveSettingsAsync(Admin with { ApiKeyId = "key-1", ApiKeyScopes = [ApiKeyScopes.Read] },
            new TopBarSettingsRequest(Key, new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["none"] }), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.SaveSettingsAsync(Admin with { UserId = null },
            new TopBarSettingsRequest(Key, new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["none"] }), Ct));

        async Task AssertInvalidAsync(Dictionary<string, IReadOnlyList<string>> values, string field)
        {
            var error = await Assert.ThrowsAsync<ValidationException>(() => service.SaveSettingsAsync(Admin, new TopBarSettingsRequest(Key, values), Ct));
            Assert.Contains(field, error.Errors.Keys);
        }
    }

    [Fact]
    public async Task A_refusing_contribution_shows_nothing_silently_and_keeps_the_settings_failures_and_timeouts_are_fallbacks()
    {
        var (env, resolver, service, plugin) = await CreateAsync();
        await using var _env = env;
        await service.SaveSettingsAsync(Admin, new TopBarSettingsRequest(Key, new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["none"] }), Ct);
        var none = await service.GetAsync(Admin, Ct);
        // "None": the contribution is in use (its settings stay reachable) but shows no figure, and the built-in GPU figure stays replaced.
        Assert.Empty(Assert.Single(none.Contributions).Figures);
        Assert.Equal([TopBarBuiltInFigures.Gpu], none.Replaced);

        plugin.Behaviour = "refuse";
        Assert.Same(TopBarIndicatorsView.Empty, await service.GetAsync(Admin, Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetSettingsAsync(Admin, Key, Ct));
        Assert.Empty(resolver.Fallbacks);

        plugin.Behaviour = "fail";
        Assert.Same(TopBarIndicatorsView.Empty, await service.GetAsync(Admin, Ct));
        Assert.Contains(resolver.Fallbacks, f => f.Point == PluginExtensionPoints.TopBarIndicators && f.Reason.Contains("broken", StringComparison.Ordinal));

        plugin.Behaviour = "slow";
        Assert.Same(TopBarIndicatorsView.Empty, await service.GetAsync(Admin, Ct));
        Assert.Contains(resolver.Fallbacks, f => f.Reason.StartsWith("slower than", StringComparison.Ordinal));

        // Back (a licence was added): the stored settings apply again.
        plugin.Behaviour = "ok";
        Assert.Equal(["none"], (await service.GetSettingsAsync(Admin, Key, Ct)).Form.Fields[0].Values);
    }
}
