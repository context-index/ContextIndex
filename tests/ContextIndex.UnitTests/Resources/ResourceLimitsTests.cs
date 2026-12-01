// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Resources;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;

namespace ContextIndex.UnitTests.Resources;

/// <summary>
/// Resolution of the resource limits (system default → feature → project; a device limit caps), the CPU thread counts that keep one processor
/// free, the warnings above 80 %, background priority and the usage keys.
/// </summary>
[Collection(ResourceLimitsCollection.Name)]
public sealed class ResourceLimitsTests : IDisposable
{
    public void Dispose()
    {
        ResourceLimits.Configure(ResourceLimitPolicy.Default);
        GpuDeviceAliases.Set([]);
    }

    [Fact]
    public void Defaults_are_eighty_percent_for_the_gpu_and_the_cpu_and_fifty_for_indexing()
    {
        var policy = ResourceLimitPolicy.From(new SystemSettings());
        Assert.Equal(80, policy.GpuPercent(ResourceFeature.Embedding, null, null));
        Assert.Equal(80, policy.GpuPercent(ResourceFeature.Chat, null, null));
        Assert.Equal(80, policy.CpuPercent(ResourceFeature.Chat, null));
        Assert.Equal(80, policy.CpuPercent(ResourceFeature.Embedding, null));
        Assert.Equal(50, policy.CpuPercent(ResourceFeature.Indexing, null));
        Assert.True(policy.BackgroundPriority);
        Assert.Equal((80, ResourceLimitSources.System), policy.ResolveGpu(ResourceFeature.Embedding, null, null));
    }

    [Fact]
    public void The_most_specific_limit_wins_project_model_feature_device_system()
    {
        var settings = new SystemSettings
        {
            GpuLimitPercent = 70, CpuLimitPercent = 60, ChatGpuLimitPercent = 40, ChatCpuLimitPercent = 30,
            GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Name = "RTX", Percent = 50 }],
            ModelResourceLimits =
            [
                new ModelResourceLimit
                {
                    Kind = ModelKinds.Embedding, Model = "e5-fp16", UseNpu = false,
                    Devices = [new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Percent = 90 }, new GpuDeviceLimit { DeviceKey = "cpu", Percent = 25 }],
                },
                new ModelResourceLimit { Kind = ModelKinds.Chat, Model = "local:qwen", Devices = [new GpuDeviceLimit { DeviceKey = "pci:0000:01:00.0", Percent = 65 }] },
            ],
        };
        var policy = ResourceLimitPolicy.From(settings);
        var rtx = new GpuDeviceRef(null, "0000:01:00.0", null, "Other name");
        var other = new GpuDeviceRef("0x0_0x9", null, null, "iGPU");

        // Device: the general limit of the device, else the system default.
        Assert.Equal((50, ResourceLimitSources.Device), policy.ResolveGpu(ResourceFeature.Embedding, null, rtx));
        Assert.Equal((50, ResourceLimitSources.Device), policy.ResolveGpu(ResourceFeature.Indexing, null, new GpuDeviceRef("0x0_0x1", null, null, "rtx")));
        Assert.Equal((70, ResourceLimitSources.System), policy.ResolveGpu(ResourceFeature.Embedding, null, other));
        // Feature over device; model over feature (for the devices it lists); project over everything.
        Assert.Equal((40, ResourceLimitSources.Feature), policy.ResolveGpu(ResourceFeature.Chat, null, rtx));
        Assert.Equal((65, ResourceLimitSources.Model), policy.ResolveGpu(ResourceFeature.Chat, null, rtx, "local:qwen"));
        Assert.Equal((40, ResourceLimitSources.Feature), policy.ResolveGpu(ResourceFeature.Chat, null, other, "local:qwen"));
        Assert.Equal((90, ResourceLimitSources.Model), policy.ResolveGpu(ResourceFeature.Embedding, null, rtx, "E5-FP16"));
        Assert.Equal((100, ResourceLimitSources.Project), policy.ResolveGpu(ResourceFeature.Embedding, 100, rtx, "e5-fp16"));
        // CPU: project (not chat) → model's cpu → feature → the CPU's general limit.
        Assert.Equal((60, ResourceLimitSources.System), policy.ResolveCpu(ResourceFeature.Embedding, null));
        Assert.Equal((25, ResourceLimitSources.Model), policy.ResolveCpu(ResourceFeature.Embedding, null, "e5-fp16"));
        Assert.Equal((20, ResourceLimitSources.Project), policy.ResolveCpu(ResourceFeature.Indexing, 20, "e5-fp16"));
        Assert.Equal((30, ResourceLimitSources.Feature), policy.ResolveCpu(ResourceFeature.Chat, 90, "local:other"));
        Assert.Equal((50, ResourceLimitSources.Feature), policy.ResolveCpu(ResourceFeature.Indexing, null));
        // The device's identities the monitor linked: DirectML knows only the LUID.
        var byLuid = new GpuDeviceRef("0x00000000_0x0000abcd", null, null, "DirectML name");
        Assert.Equal(70, policy.GpuPercent(ResourceFeature.Embedding, null, byLuid));
        GpuDeviceAliases.Set([["luid:0x00000000_0x0000abcd", "pci:0000:01:00.0", "name:RTX"]]);
        Assert.Equal(50, policy.GpuPercent(ResourceFeature.Embedding, null, byLuid));
        Assert.Equal(90, policy.GpuPercent(ResourceFeature.Embedding, null, byLuid, "e5-fp16"));
        // NPU: the model's own choice, else the general option.
        Assert.Equal((false, ResourceLimitSources.Model), policy.ResolveNpu(ModelKinds.Embedding, "e5-fp16"));
        Assert.Equal((false, ResourceLimitSources.System), policy.ResolveNpu(ModelKinds.Chat, "local:qwen"));
        Assert.True(ResourceLimitPolicy.From(new SystemSettings { UseNpu = true }).ResolveNpu(ModelKinds.Chat, "x").Enabled);
        Assert.Equal("embedding:e5-fp16 [pci:0000:01:00.0=90%, cpu=25%; npu off]", settings.ModelResourceLimits[0].ToString());
        Assert.Equal(["ModelResourceLimits.embedding:e5-fp16.pci:0000:01:00.0"], ResourceLimits.Warnings(settings).Select(w => w.Setting));
    }

    [Fact]
    public void Npu_support_is_never_claimed_without_an_npu_and_without_a_runtime_that_uses_it()
    {
        Assert.Equal(NpuSupportReasons.NoNpu, NpuSupport.For(ModelKinds.Embedding, npuDetected: false).Reason);
        Assert.False(NpuSupport.For(ModelKinds.Chat, npuDetected: false).Supported);
        NpuSupport.Register("test-kind", () => new NpuSupportStatus("x", false, NpuSupportReasons.NoLlamaNpuBackend, "detail"));
        var status = NpuSupport.For("test-kind", npuDetected: true);
        Assert.Equal(("test-kind", false, NpuSupportReasons.NoLlamaNpuBackend), (status.Kind, status.Supported, status.Reason));
        NpuSupport.Register("failing-kind", () => throw new InvalidOperationException("probe failed"));
        Assert.False(NpuSupport.For("failing-kind", npuDetected: true).Supported);
    }

    [Fact]
    public async Task The_project_scope_flows_into_background_work()
    {
        ResourceLimits.Configure(new SystemSettings { EmbeddingGpuLimitPercent = 70 });
        Assert.Equal(70, ResourceLimits.GpuPercent(ResourceFeature.Embedding));
        int inner;
        using (ResourceLimitScope.Enter("demo", 30, 20))
        {
            inner = await Task.Run(() => ResourceLimits.GpuPercent(ResourceFeature.Embedding), TestContext.Current.CancellationToken);
            Assert.Equal(20, ResourceLimits.CpuPercent(ResourceFeature.Indexing));
            Assert.Equal("demo", ResourceLimitScope.Current?.ProjectId);
        }
        Assert.Equal(30, inner);
        Assert.Null(ResourceLimitScope.Current);
        Assert.Equal(70, ResourceLimits.GpuPercent(ResourceFeature.Embedding));
    }

    [Theory]
    [InlineData(80, 24, 19)]
    [InlineData(80, 4, 3)]
    [InlineData(80, 1, 1)]
    [InlineData(95, 2, 1)] // one processor stays free
    [InlineData(100, 16, 16)]
    [InlineData(10, 8, 1)]
    [InlineData(50, 12, 6)]
    public void Cpu_threads_keep_one_processor_free_below_one_hundred_percent(int percent, int processors, int expected) =>
        Assert.Equal(expected, ResourceLimits.ThreadsFor(percent, processors));

    [Fact]
    public void Cpu_threads_never_exceed_what_the_caller_wanted()
    {
        ResourceLimits.Configure(new SystemSettings { ChatCpuLimitPercent = 100 });
        Assert.Equal(Math.Min(4, Environment.ProcessorCount), ResourceLimits.CpuThreads(ResourceFeature.Chat, 4));
        ResourceLimits.Configure(new SystemSettings { ChatCpuLimitPercent = 10 });
        Assert.Equal(Math.Min(4, ResourceLimits.ThreadsFor(10, Environment.ProcessorCount)), ResourceLimits.CpuThreads(ResourceFeature.Chat, 4));
        Assert.Equal(1, ResourceLimits.CpuThreads(ResourceFeature.Chat, 1));
    }

    [Fact]
    public void Limits_above_eighty_percent_are_warned_about()
    {
        Assert.Empty(ResourceLimits.Warnings(new SystemSettings()));
        var settings = new SystemSettings
        {
            GpuLimitPercent = 81, ChatCpuLimitPercent = 100, EmbeddingGpuLimitPercent = 80, IndexingMaxCpuPercent = 90,
            GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "name:iGPU", Percent = 95 }],
        };
        var warnings = ResourceLimits.Warnings(settings);
        Assert.Equal(["GpuLimitPercent", "IndexingMaxCpuPercent", "ChatCpuLimitPercent", "GpuDeviceLimits.name:iGPU"], warnings.Select(w => w.Setting));
        Assert.Contains("no limit", warnings.Single(w => w.Percent == 100).Message, StringComparison.Ordinal);
        Assert.Contains("80 %", warnings[0].Message, StringComparison.Ordinal);
        Assert.Equal(["GpuLimitPercent"], ResourceLimits.Warnings(85, 80).Select(w => w.Setting));
    }

    [Fact]
    public void Background_priority_lowers_the_thread_and_restores_it()
    {
        ResourceLimits.Configure(new SystemSettings());
        var thread = new Thread(() =>
        {
            using (BackgroundPriority.Enter()) Assert.Equal(ThreadPriority.BelowNormal, Thread.CurrentThread.Priority);
            Assert.Equal(ThreadPriority.Normal, Thread.CurrentThread.Priority);
            ResourceLimits.Configure(new SystemSettings { BackgroundPriority = false });
            using (BackgroundPriority.Enter()) Assert.Equal(ThreadPriority.Normal, Thread.CurrentThread.Priority);
        });
        thread.Start();
        thread.Join();
        var worker = new Thread(() => { });
        BackgroundPriority.Apply(worker);
        Assert.Equal(ThreadPriority.Normal, worker.Priority);
        ResourceLimits.Configure(new SystemSettings());
        BackgroundPriority.Apply(worker);
        Assert.Equal(ThreadPriority.BelowNormal, worker.Priority);
    }

    [Fact]
    public void Usage_keys_are_buckets_of_the_changes_and_all_allowed()
    {
        var withModel = new SystemSettings { UseNpu = true, ModelResourceLimits = [new ModelResourceLimit { Kind = ModelKinds.Chat, Model = "local:a", UseNpu = false }] };
        Assert.Equal(["resource-limits.npu.on", "resource-limits.model.chat", "resource-limits.model.npu.off"], ResourceLimitUsage.SettingsChanges(new SystemSettings(), withModel));
        Assert.All(ResourceLimitUsage.Names, name => Assert.True(FeatureUsageKeys.IsAllowed("feature:" + name), name));
        Assert.Equal(28, ResourceLimitUsage.Names.Count());
        var before = new SystemSettings();
        var after = new SystemSettings
        {
            GpuLimitPercent = 100, CpuLimitPercent = 60, ChatGpuLimitPercent = 50, BackgroundPriority = false,
            GpuDeviceLimits = [new GpuDeviceLimit { DeviceKey = "pci:1", Percent = 50 }],
        };
        Assert.Equal(["resource-limits.gpu.unlimited", "resource-limits.cpu.lowered", "resource-limits.feature.chat.gpu", "resource-limits.device",
            "resource-limits.background-priority.off"], ResourceLimitUsage.SettingsChanges(before, after));
        Assert.Empty(ResourceLimitUsage.SettingsChanges(after, after.Clone()));
        Assert.Equal("raised", ResourceLimitUsage.Bucket(90, 80));
        Assert.Equal("default", ResourceLimitUsage.Bucket(80, 80));
        Assert.Equal(["resource-limits.project.gpu"], ResourceLimitUsage.ProjectChanges(null, 60, 50, null));
        Assert.Equal("resource-limits.throttled.gpu.chat", ResourceLimitUsage.Throttled(ResourceFeature.Chat));
    }

    [Fact]
    public void Device_references_use_the_most_specific_key_and_never_store_the_luid()
    {
        var device = new GpuDeviceRef("0x00000000_0x0001B2C3", "0000:01:00.0", "ABC", "RTX");
        Assert.Equal("luid:0x00000000_0x0001b2c3", device.Key);
        Assert.Equal("pci:0000:01:00.0", device.StableKey);
        Assert.Equal("name:Name only", new GpuDeviceRef(Name: "Name only").StableKey);
        Assert.Equal(["luid:0x00000000_0x0001b2c3", "pci:0000:01:00.0", "uuid:abc", "name:RTX"], device.AllAliases());
        Assert.Equal("RTX=60%", new GpuDeviceLimit { DeviceKey = "pci:x", Name = "RTX", Percent = 60 }.ToString());
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ResourceLimitsCollection
{
    public const string Name = "Resource limits (process-wide policy, not parallel)";
}
