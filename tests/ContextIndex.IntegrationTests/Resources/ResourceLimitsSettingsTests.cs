// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Resources;

/// <summary>
/// The resource limits as stored settings and project fields: saving applies them to the process at once, they are validated (10-100 %,
/// device keys), every change is audited with old → new and counted in the usage statistics, and the status report merges the monitor's
/// devices with what the GPU limit's controller did. Not parallel: the policy is process-wide.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class ResourceLimitsSettingsTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        ResourceLimits.Configure(ResourceLimitPolicy.Default);
        Core.Indexing.IndexingCpuBudget.Configure(Core.Indexing.IndexingCpuBudget.DefaultPercent);
    }

    private static Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync());

    [Fact]
    public async Task Saving_applies_the_limits_audits_old_and_new_values_and_counts_the_change()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var usage = env.Services.GetRequiredService<FeatureUsageCounters>();
        usage.Enabled = true;
        var settings = await store.GetAsync(Ct);
        Assert.Equal((80, 80, true), (settings.GpuLimitPercent, settings.CpuLimitPercent, settings.BackgroundPriority));
        Assert.Equal(80, ResourceLimits.GpuPercent(ResourceFeature.Embedding));

        settings.GpuLimitPercent = 95;
        settings.ChatGpuLimitPercent = 50;
        settings.BackgroundPriority = false;
        settings.GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Name = "RTX", Percent = 60 }];
        await store.SaveAsync(settings, "Alice Admin", Ct);

        // Applied to the running process at once.
        Assert.Equal(95, ResourceLimits.GpuPercent(ResourceFeature.Embedding));
        Assert.Equal(50, ResourceLimits.GpuPercent(ResourceFeature.Chat));
        Assert.False(ResourceLimits.BackgroundPriority);
        Assert.Equal(60, ResourceLimits.GpuPercent(ResourceFeature.Embedding, new GpuDeviceRef(PciAddress: "0000:01:00.0")));

        var entry = Assert.Single(await AuditAsync(env, "settings.updated"));
        Assert.Contains("GpuLimitPercent: 80 → 95", entry.Details, StringComparison.Ordinal);
        Assert.Contains("ChatGpuLimitPercent: (none) → 50", entry.Details, StringComparison.Ordinal);
        Assert.Contains("BackgroundPriority: true → false", entry.Details, StringComparison.Ordinal);
        Assert.Contains("GpuDeviceLimits: +RTX=60%", entry.Details, StringComparison.Ordinal);
        var counts = usage.Snapshot();
        Assert.Contains("feature:resource-limits.gpu.raised", counts.Keys);
        Assert.Contains("feature:resource-limits.feature.chat.gpu", counts.Keys);
        Assert.Contains("feature:resource-limits.device", counts.Keys);
        Assert.Contains("feature:resource-limits.background-priority.off", counts.Keys);

        // The stored values come back; an unchanged save writes no audit entry.
        var stored = await store.GetAsync(Ct);
        Assert.Equal(95, stored.GpuLimitPercent);
        Assert.Equal("RTX=60%", Assert.Single(stored.GpuDeviceLimits).ToString());
        await store.SaveAsync(stored, "Alice Admin", Ct);
        Assert.Single(await AuditAsync(env, "settings.updated"));
        Assert.Equal(["GpuLimitPercent"], ResourceLimits.Warnings(stored).Select(w => w.Setting));
    }

    [Fact]
    public async Task Invalid_limits_are_refused_per_field()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var store = env.Services.GetRequiredService<ISettingsStore>();

        async Task<IReadOnlyDictionary<string, string[]>> Refused(Action<SystemSettings> change)
        {
            var settings = await store.GetAsync(Ct);
            change(settings);
            return (await Assert.ThrowsAsync<ValidationException>(() => store.SaveAsync(settings, "test", Ct))).Errors;
        }

        Assert.Contains("GpuLimitPercent", (await Refused(s => s.GpuLimitPercent = 5)).Keys);
        Assert.Contains("CpuLimitPercent", (await Refused(s => s.CpuLimitPercent = 101)).Keys);
        Assert.Contains("ChatCpuLimitPercent", (await Refused(s => s.ChatCpuLimitPercent = 0)).Keys);
        var luid = await Refused(s => s.GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "luid:0x0_0x1", Percent = 50 }]);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.SettingsGpuDeviceKeyInvalid, "luid:0x0_0x1"), Assert.Single(luid["GpuDeviceLimits"]));
        Assert.Contains("GpuDeviceLimits", (await Refused(s => s.GpuDeviceLimits =
            [new GpuDeviceLimit { DeviceKey = "pci:1", Percent = 50 }, new GpuDeviceLimit { DeviceKey = "PCI:1", Percent = 60 }])).Keys);
        Assert.Contains("GpuDeviceLimits", (await Refused(s => s.GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "name:GPU", Percent = 120 }])).Keys);
        Assert.Contains("GpuDeviceLimits", (await Refused(s => s.GpuDeviceLimits =
            Enumerable.Range(0, 33).Select(i => new GpuDeviceLimit { DeviceKey = "name:GPU " + i, Percent = 50 }).ToList())).Keys);
        Assert.Empty(await AuditAsync(env, "settings.updated"));
    }

    [Fact]
    public async Task Project_limits_are_validated_audited_and_returned()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var folder = Path.Combine(env.Root, "docs");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "a.md"), "# A", Ct);
        var project = new Project
        {
            Id = "limits", Name = "Limits", IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation }],
        };
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, project));

        var stored = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "limits"));
        stored!.GpuLimitPercent = 60;
        stored.CpuLimitPercent = 100;
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(TestEnvironment.Admin, stored));
        var entry = (await AuditAsync(env, "project.updated")).Last();
        Assert.Contains("GpuLimitPercent: (global) → 60 %", entry.Details, StringComparison.Ordinal);
        Assert.Contains("CpuLimitPercent: (global) → 100 % (no limit)", entry.Details, StringComparison.Ordinal);
        var again = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "limits"));
        Assert.Equal((60, 100), (again!.GpuLimitPercent, again.CpuLimitPercent));

        again.GpuLimitPercent = 150;
        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(TestEnvironment.Admin, again)));
        Assert.Contains("GpuLimitPercent", refused.Errors.Keys);
    }

    [Fact]
    public void Windows_counters_give_the_process_its_own_share_of_each_adapter()
    {
        const string nvidia = "luid_0x00000000_0x00017216_phys_0";
        (string, double)[] engines =
        [
            ($"pid_100_{nvidia}_eng_0_engtype_3D", 30), // another program
            ($"pid_4242_{nvidia}_eng_0_engtype_3D", 10),
            ($"pid_4242_{nvidia}_eng_4_engtype_Compute_0", 55),
            ($"pid_42_{nvidia}_eng_4_engtype_Compute_0", 20), // a pid that only starts like ours
        ];
        var adapter = Assert.Single(WindowsGpu.Aggregate(engines, [], [], null, processId: 4242));
        Assert.Equal(75, adapter.Utilization);
        Assert.Equal(55, adapter.ProcessUtilization);
    }

    [Fact]
    public void The_status_merges_the_monitor_devices_with_the_controller_and_names_the_scopes()
    {
        var settings = new SystemSettings
        {
            EmbeddingGpuLimitPercent = 70, ChatCpuLimitPercent = 90,
            GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Name = "RTX", Percent = 60 }],
        };
        var discrete = new GpuMetrics
        {
            Id = "luid:0x00000000_0x0001b2c3", Name = "RTX", Source = "dxcore+pdh", DeviceType = GpuDeviceTypes.Discrete, UtilizationPercent = 64,
            ProcessUtilizationPercent = 58, Luid = "0x00000000_0x0001b2c3", PciAddress = "0000:01:00.0",
        };
        var npu = new GpuMetrics { Id = "accel:accel0", Name = "NPU", Source = "sysfs", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu, HasUtilization = false };
        var budget = new[]
        {
            new GpuBudgetDeviceStatus("luid:0x00000000_0x0001b2c3", "RTX", ["luid:0x00000000_0x0001b2c3", "name:RTX"], 60, 60, 59.5, 64, 58, 3.5, 12, 40, 1,
                true, new Dictionary<ResourceFeature, double> { [ResourceFeature.Embedding] = 12 }),
            new GpuBudgetDeviceStatus("name:Remote GPU", "Remote GPU", ["name:Remote GPU"], 100, 100, 0, null, null, 0, 0, 0, 1, false,
                new Dictionary<ResourceFeature, double>()),
        };
        var report = ResourceLimitStatusService.Build(settings, new GpuUtilizationReading(DateTimeOffset.UtcNow, [discrete, npu], "available"), budget, 16);

        var embedding = report.Features.Single(f => f.Feature == "embedding");
        Assert.Equal((70, ResourceLimitSources.Feature, 80, ResourceLimitSources.System, 12.0), (embedding.GpuLimitPercent, embedding.GpuSource, embedding.CpuLimitPercent,
            embedding.CpuSource, embedding.ThrottledSecondsTotal));
        var indexing = report.Features.Single(f => f.Feature == "indexing");
        Assert.Null(indexing.GpuLimitPercent);
        Assert.Equal((50, 8), (indexing.CpuLimitPercent, indexing.CpuThreads));
        Assert.Equal((90, 14), (report.Features.Single(f => f.Feature == "chat").CpuLimitPercent, report.Features.Single(f => f.Feature == "chat").CpuThreads));

        Assert.Equal(["luid:0x00000000_0x0001b2c3", "accel:accel0", "name:Remote GPU"], report.Devices.Select(d => d.Id));
        var rtx = report.Devices[0];
        Assert.Equal(("pci:0000:01:00.0", 60, 58.0, 59.5, 3.5, true), (rtx.StableKey, rtx.DeviceLimitPercent, rtx.ProcessUtilizationPercent, rtx.ContextIndexBusyPercent,
            rtx.ThrottledSecondsLastMinute, rtx.Active));
        Assert.Equal(("name:NPU", false, null), (report.Devices[1].StableKey, report.Devices[1].HasUtilization, report.Devices[1].ContextIndexBusyPercent));
        Assert.Equal("name:Remote GPU", report.Devices[2].StableKey);
        Assert.Equal(["ChatCpuLimitPercent"], report.Warnings.Select(w => w.Setting));
    }

    [Fact]
    public async Task Model_settings_and_the_npu_option_are_validated_audited_and_reported_honestly()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        Assert.False(settings.UseNpu);
        settings.UseNpu = true;
        settings.ModelResourceLimits =
        [
            new ModelResourceLimit
            {
                Kind = ModelKinds.Chat, Model = "local:qwen", UseNpu = false,
                Devices = [new GpuDeviceLimit { DeviceKey = "cpu", Percent = 40 }, new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Name = "RTX", Percent = 70 }],
            },
        ];
        await store.SaveAsync(settings, "Alice Admin", Ct);
        Assert.Equal(40, ResourceLimits.CpuPercent(ResourceFeature.Chat, "local:qwen"));
        Assert.Equal(70, ResourceLimits.GpuPercent(ResourceFeature.Chat, new GpuDeviceRef(PciAddress: "0000:01:00.0"), "local:qwen"));
        var entry = Assert.Single(await AuditAsync(env, "settings.updated"));
        Assert.Contains("UseNpu: false → true", entry.Details, StringComparison.Ordinal);
        Assert.Contains("ModelResourceLimits: +chat:local:qwen [cpu=40%, RTX=70%; npu off]", entry.Details, StringComparison.Ordinal);

        async Task<string[]> Refused(ModelResourceLimit model)
        {
            var value = await store.GetAsync(Ct);
            value.ModelResourceLimits.Add(model);
            return (await Assert.ThrowsAsync<ValidationException>(() => store.SaveAsync(value, "test", Ct))).Errors["ModelResourceLimits"];
        }
        Assert.Single(await Refused(new ModelResourceLimit { Kind = "image", Model = "x" }));
        Assert.Single(await Refused(new ModelResourceLimit { Kind = ModelKinds.Chat, Model = "local:qwen" })); // listed twice
        Assert.Single(await Refused(new ModelResourceLimit { Kind = ModelKinds.Embedding, Model = "e5", Devices = [new GpuDeviceLimit { DeviceKey = "luid:0x1", Percent = 50 }] }));
        Assert.Single(await Refused(new ModelResourceLimit { Kind = ModelKinds.Embedding, Model = "e5", Devices = [new GpuDeviceLimit { DeviceKey = "cpu", Percent = 5 }] }));

        // The report: the option, whether an NPU exists, and per kind of model why it cannot use it (this build has no NPU runtime).
        var npu = new GpuMetrics { Id = "luid:0x0_0x2", Name = "NPU", Source = "dxcore", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu };
        var report = ResourceLimitStatusService.Build(await store.GetAsync(Ct), new GpuUtilizationReading(DateTimeOffset.UtcNow, [npu], "available"), [], 8);
        Assert.True(report.UseNpu);
        Assert.True(report.NpuDetected);
        Assert.Equal([ModelKinds.Embedding, ModelKinds.Chat], report.NpuSupport!.Select(n => n.Kind));
        Assert.All(report.NpuSupport!, n => Assert.False(n.Supported));
        Assert.Equal(NpuSupportReasons.NoLlamaNpuBackend, report.NpuSupport![1].Reason);
        Assert.Equal("local:qwen", Assert.Single(report.Models!).Model);
        var none = ResourceLimitStatusService.Build(new SystemSettings(), new GpuUtilizationReading(DateTimeOffset.UtcNow, [], "available"), [], 8);
        Assert.All(none.NpuSupport!, n => Assert.Equal(NpuSupportReasons.NoNpu, n.Reason));
    }

    [Fact]
    public void Embedding_npu_support_is_decided_from_the_onnx_runtime_execution_providers()
    {
        var plain = global::ContextIndex.Infrastructure.Resources.EmbeddingNpuSupport.Evaluate(["DmlExecutionProvider", "CPUExecutionProvider"]);
        Assert.Equal((false, NpuSupportReasons.NoOnnxNpuProvider), (plain.Supported, plain.Reason));
        Assert.Contains("Dml, CPU", plain.Detail, StringComparison.Ordinal);
        var openVino = global::ContextIndex.Infrastructure.Resources.EmbeddingNpuSupport.Evaluate(["OpenVINOExecutionProvider", "CPUExecutionProvider"]);
        Assert.Equal((false, NpuSupportReasons.OnnxNpuProviderNotUsed), (openVino.Supported, openVino.Reason));
        // This process's own ONNX Runtime: never claimed as supported.
        Assert.False(global::ContextIndex.Infrastructure.Resources.EmbeddingNpuSupport.Evaluate(global::ContextIndex.Infrastructure.Embeddings.EmbeddingGpuSupport.AvailableProviders).Supported);
    }
}
