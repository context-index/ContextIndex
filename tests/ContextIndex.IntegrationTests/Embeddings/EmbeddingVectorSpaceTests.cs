// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The vector-space guard with fake probes (no model or GPU): a space takes the device of its first vectors; a device with the same vectors
/// (at least the threshold) continues seamlessly; automatic moves back to the device of the space; a fallback follows the policy (pause,
/// continue and mark, switch the space); an unmeasured reference device counts as different. Also the device markers of switched spaces,
/// the reuse of an earlier space, the retention, the automatic device choice for every precision and the catalog's GPU variants.
/// </summary>
public sealed class EmbeddingVectorSpaceTests
{
    private const string Gpu = "gpu:uuid:00000000000000000000000000000001";

    private static readonly EmbeddingGpu Discrete = new()
    {
        StableId = "uuid:00000000000000000000000000000001", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 1, VulkanIndex = 0,
        Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu Integrated = new()
    {
        StableId = "uuid:00000000000000000000000000000002", Name = "AMD Radeon 890M Graphics", AdapterIndex = 0, VulkanIndex = 1,
        Kind = GpuDeviceKind.Integrated, VendorId = 0x1002, DedicatedMemoryBytes = 512L << 20, SharedMemoryBytes = 16L << 30,
    };

    private static EmbeddingProfile Profile(string model = ModelCatalog.EmbeddingGemmaId, string revision = "5090578d9565") => new()
    {
        Id = "p", Provider = "onnx", Model = model, Revision = revision, Dimensions = 768,
    };

    private static EmbeddingDevicePlan Planned(string choice, EmbeddingGpu? gpu = null) => new() { Choice = choice, Gpu = gpu };

    /// <summary>Probe vectors: unit vectors, rotated by <paramref name="angle"/> (radians) from the first axis (cosine = cos(angle)).</summary>
    private static EmbeddingProbe Probe(string device, double angle, string model = ModelCatalog.EmbeddingGemmaId, double? batch = null)
    {
        var vectors = Enumerable.Range(0, 4).Select(_ => new[] { (float)Math.Cos(angle), (float)Math.Sin(angle), 0f }).ToArray();
        return new EmbeddingProbe
        {
            Model = model, Device = device, Dimensions = 3, Vectors = EmbeddingProbe.Encode(vectors), BatchMinCosine = batch, MeasuredAt = DateTimeOffset.UnixEpoch,
        };
    }

    private static (EmbeddingVectorGuard Guard, EmbeddingVectorSpaceStore Store) Guard(string policy = EmbeddingFallbackPolicies.Pause, double? threshold = null)
    {
        var store = new EmbeddingVectorSpaceStore();
        return (new EmbeddingVectorGuard(store, () => new EmbeddingHardwareSettings { FallbackPolicy = policy, ConsistencyThreshold = threshold }), store);
    }

    private static readonly string[] Both = [EmbeddingDevices.Cpu, Gpu];

    [Fact]
    public void The_first_vectors_establish_the_space_and_its_device_proceeds()
    {
        var (guard, _) = Guard();
        var profile = Profile();
        var measured = new List<string>();
        var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto, Discrete), Gpu, Discrete.Name, false, Both),
            device => { measured.Add(device); return Probe(device, device == Gpu ? 0.27 : 0); });
        Assert.Equal(EmbeddingGuardAction.Proceed, verdict.Action);
        Assert.Equal(EmbeddingGuardReasons.Established, verdict.Reason);
        Assert.Equal(Gpu, guard.Space(profile.ModelKey)!.ReferenceDevice);
        // A GPU load measures the CPU as well: a later fallback is decided without loading anything.
        Assert.Equal([Gpu, EmbeddingDevices.Cpu], measured);
        Assert.NotNull(guard.Probe(profile.Model, EmbeddingDevices.Cpu));
        var again = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto, Discrete), Gpu, Discrete.Name, false, Both), _ => null);
        Assert.Equal(EmbeddingGuardReasons.SameDevice, again.Reason);
    }

    [Theory]
    [InlineData(EmbeddingFallbackPolicies.Pause, EmbeddingGuardAction.Pause)]
    [InlineData(EmbeddingFallbackPolicies.ContinueAndMark, EmbeddingGuardAction.ProceedAndMark)]
    [InlineData(EmbeddingFallbackPolicies.SwitchSpace, EmbeddingGuardAction.SwitchSpace)]
    public void A_fallback_to_a_device_with_other_vectors_follows_the_policy(string policy, EmbeddingGuardAction expected)
    {
        var (guard, _) = Guard(policy);
        var profile = Profile();
        guard.Establish(profile, Gpu, Discrete.Name, EmbeddingVectorSpaceOrigins.Established);
        guard.Record(Probe(Gpu, 0));
        // 4-bit EmbeddingGemma: minimum cosine 0.963 between the CPU and DirectML (measured).
        var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Gpu(Discrete), Discrete), EmbeddingDevices.Cpu, null, true, Both),
            device => Probe(device, Math.Acos(0.963)));
        Assert.Equal(expected, verdict.Action);
        Assert.Equal(EmbeddingGuardReasons.Inconsistent, verdict.Reason);
        Assert.Equal(policy, verdict.Policy);
        Assert.Equal(0.963, verdict.MinCosine!.Value, 3);
    }

    [Fact]
    public void A_fallback_to_a_device_with_the_same_vectors_continues_seamlessly()
    {
        var (guard, _) = Guard();
        var profile = Profile(ModelCatalog.EmbeddingGemmaFp32Id);
        guard.Establish(profile, Gpu, Discrete.Name, EmbeddingVectorSpaceOrigins.Established);
        guard.Record(Probe(Gpu, 0, profile.Model));
        // fp32 EmbeddingGemma: minimum cosine 1.000000 between the CPU and DirectML (measured).
        var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto, Discrete), EmbeddingDevices.Cpu, null, true, Both),
            device => Probe(device, Math.Acos(0.9999995), profile.Model));
        Assert.Equal(EmbeddingGuardAction.Proceed, verdict.Action);
        Assert.Equal(EmbeddingGuardReasons.Consistent, verdict.Reason);
    }

    [Fact]
    public void The_threshold_decides_and_is_configurable()
    {
        var profile = Profile();
        foreach (var (threshold, action) in new[] { (0.999, EmbeddingGuardAction.Pause), (0.99, EmbeddingGuardAction.Proceed) })
        {
            var (guard, _) = Guard(threshold: threshold);
            guard.Establish(profile, EmbeddingDevices.Cpu, null, EmbeddingVectorSpaceOrigins.Inferred);
            guard.Record(Probe(EmbeddingDevices.Cpu, 0));
            // e5-small int8: 0.993 between the CPU and DirectML (measured).
            var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Gpu(Discrete), Discrete), Gpu, Discrete.Name, false, Both),
                device => Probe(device, Math.Acos(0.993)));
            Assert.Equal(action, verdict.Action);
        }
    }

    [Fact]
    public void Automatic_keeps_the_device_that_made_the_space_when_the_planned_one_differs()
    {
        var (guard, _) = Guard();
        var profile = Profile();
        // The owner's case: a 4-bit EmbeddingGemma space made on the CPU (inferred), automatic now plans the RTX 5080.
        guard.Establish(profile, EmbeddingDevices.Cpu, null, EmbeddingVectorSpaceOrigins.Inferred);
        Assert.Null(guard.AutomaticKeeps(profile, Gpu));
        var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto, Discrete), Gpu, Discrete.Name, false, Both),
            device => Probe(device, device == Gpu ? Math.Acos(0.963) : 0));
        Assert.Equal(EmbeddingGuardAction.UseReference, verdict.Action);
        Assert.Equal(EmbeddingDevices.Cpu, verdict.ReferenceDevice);
        // Known now: the planner keeps the CPU without trying the GPU again.
        Assert.Equal(EmbeddingDevices.Cpu, guard.AutomaticKeeps(profile, Gpu));
        // An explicit GPU choice is no automatic decision: the policy applies.
        var pinned = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Gpu(Discrete), Discrete), Gpu, Discrete.Name, false, Both), _ => null);
        Assert.Equal(EmbeddingGuardAction.Pause, pinned.Action);
    }

    [Fact]
    public void An_unmeasured_reference_device_counts_as_different()
    {
        var (guard, _) = Guard();
        var profile = Profile();
        // A space made on a GPU before tracking began, never measured there; the GPU is gone and the CPU is all there is.
        guard.Establish(profile, Gpu, Discrete.Name, EmbeddingVectorSpaceOrigins.Inferred);
        var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto), EmbeddingDevices.Cpu, null, true, [EmbeddingDevices.Cpu]),
            device => Probe(device, 0));
        Assert.Equal(EmbeddingGuardReasons.Unmeasured, verdict.Reason);
        Assert.Equal(EmbeddingGuardAction.Pause, verdict.Action);
    }

    [Fact]
    public void Probes_of_another_runtime_or_probe_version_are_measured_again()
    {
        var (guard, _) = Guard();
        guard.Record(Probe(Gpu, 0) with { Runtime = "0.0.0" });
        Assert.Null(guard.Probe(ModelCatalog.EmbeddingGemmaId, Gpu));
        guard.Record(Probe(Gpu, 0) with { ProbeVersion = "0" });
        Assert.Null(guard.Probe(ModelCatalog.EmbeddingGemmaId, Gpu));
        guard.Record(Probe(Gpu, 0));
        Assert.NotNull(guard.Probe(ModelCatalog.EmbeddingGemmaId, Gpu));
    }

    [Fact]
    public void Switching_marks_the_revision_with_the_device_and_reuses_an_earlier_matching_space()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero));
        var store = new EmbeddingVectorSpaceStore();
        var guard = new EmbeddingVectorGuard(store, time: clock);
        var profile = Profile();
        guard.Establish(profile, EmbeddingDevices.Cpu, null, EmbeddingVectorSpaceOrigins.Inferred);
        guard.Record(Probe(EmbeddingDevices.Cpu, 0));
        guard.Record(Probe(Gpu, Math.Acos(0.963)));
        var cpuKey = profile.ModelKey;

        var revision = guard.RevisionFor(profile, Gpu);
        Assert.StartsWith("5090578d9565-on-gpu", revision, StringComparison.Ordinal);
        Assert.Equal("5090578d9565", EmbeddingVectorSpaceMarker.BaseRevision(revision));
        profile.Revision = revision;
        guard.Switched(profile, cpuKey, Gpu, Discrete.Name);
        Assert.NotEqual(cpuKey, profile.ModelKey);
        Assert.Equal(Gpu, guard.Space(profile.ModelKey)!.ReferenceDevice);
        Assert.Equal(EmbeddingVectorSpaceOrigins.Switched, guard.Space(profile.ModelKey)!.Origin);
        // The CPU space is kept (its vectors are not pruned) for the retention, and switching back reuses it.
        Assert.Contains(cpuKey, guard.RetainedKeys());
        Assert.Equal("5090578d9565", guard.RevisionFor(profile, EmbeddingDevices.Cpu));
        clock.Advance(TimeSpan.FromDays(EmbeddingVectorSpaceStore.RetentionDays + 1));
        Assert.DoesNotContain(cpuKey, guard.RetainedKeys());
        // Matryoshka sizes stay part of the revision.
        Assert.Equal("5090578d9565-d512-on-cpu", EmbeddingVectorSpaceMarker.RevisionFor("5090578d9565-d512-on-gpu0123abcd", EmbeddingDevices.Cpu));
    }

    [Fact]
    public void Stored_data_round_trips_and_invalid_entries_are_dropped()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new EmbeddingVectorSpaceData
        {
            Initialized = true, Probes = [Probe(Gpu, 0.1, batch: 0.993)],
            Spaces = [new EmbeddingVectorSpaceRecord { ModelKey = "onnx:x@1", Model = "x", ReferenceDevice = EmbeddingDevices.Cpu }, new EmbeddingVectorSpaceRecord { ModelKey = "", Model = "y", ReferenceDevice = "" }],
        }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var read = EmbeddingVectorSpaceStore.Read(json);
        Assert.True(read.Initialized);
        Assert.Single(read.Spaces);
        var probe = Assert.Single(read.Probes);
        Assert.False(probe.BatchIndependent);
        Assert.Equal(4, probe.Decode().Length);
        Assert.Equal(Math.Cos(0.1), probe.Decode()[0][0], 5);
        Assert.Empty(EmbeddingVectorSpaceStore.Read("{not json").Spaces);
    }

    [Fact]
    public void The_policy_and_threshold_settings_fall_back_to_safe_defaults()
    {
        var settings = EmbeddingHardwareStore.Read("""{"fallbackPolicy":"explode","consistencyThreshold":2,"sessionsPerGpu":9,"placement":{"p":{"strategy":"Not Valid!"}}}""");
        Assert.Equal(EmbeddingFallbackPolicies.Pause, settings.Policy);
        Assert.Equal(EmbeddingConsistency.DefaultThreshold, settings.Threshold);
        Assert.Null(settings.SessionsPerGpu);
        Assert.Empty(settings.Placement);
        var valid = EmbeddingHardwareStore.Read("""{"fallbackPolicy":"switch-space","consistencyThreshold":0.99,"sessionsPerGpu":3,"placement":{"p":{"strategy":"acme.gpu/replicas","settings":{"gpus":"a,b"}}}}""");
        Assert.Equal(EmbeddingFallbackPolicies.SwitchSpace, valid.Policy);
        Assert.Equal(0.99, valid.Threshold);
        Assert.Equal(3, valid.SessionsPerGpu);
        Assert.Equal("a,b", valid.Placement["p"].Settings["gpus"]);
    }

    // ----------------------------------------------------------------------------------------------- automatic device choice

    private static EmbeddingHardwareEnvironment Machine(EmbeddingAcceleration configured = EmbeddingAcceleration.Auto, string? unsupported = null, params EmbeddingGpu[] gpus) =>
        new() { Configured = configured, GpuUnsupported = unsupported, Gpus = unsupported is null ? gpus : [] };

    [Theory]
    // Every model that runs well on a GPU goes there automatically (owner decision), int8 models stay on the CPU (batch-dependent, slower).
    [InlineData(ModelCatalog.EmbeddingGemmaId, true)]
    [InlineData(ModelCatalog.EmbeddingGemmaFp32Id, true)]
    [InlineData(ModelCatalog.Fp16ModelId, true)]
    [InlineData(ModelCatalog.Qwen3EmbeddingId, true)]
    [InlineData(ModelCatalog.BgeM3Id, true)]
    [InlineData(ModelCatalog.DefaultModelId, false)]
    [InlineData(ModelCatalog.ArcticEmbedId, false)]
    public void Automatic_uses_a_discrete_gpu_for_every_model_that_runs_well_there(string model, bool gpu)
    {
        var plan = EmbeddingHardwareResolver.Resolve(Machine(gpus: [Integrated, Discrete]), new EmbeddingHardwareSettings(), "p", model);
        Assert.Equal(gpu ? Discrete : null, plan.Gpu);
        Assert.Equal(gpu ? null : EmbeddingHardwareReasons.AutoCpu, plan.Reason);
        // No usable GPU: the CPU, with the reason.
        Assert.Null(EmbeddingHardwareResolver.Resolve(Machine(gpus: [Integrated]), new EmbeddingHardwareSettings(), "p", model).Gpu);
        Assert.Null(EmbeddingHardwareResolver.Resolve(Machine(gpus: []), new EmbeddingHardwareSettings(), "p", model).Gpu);
        Assert.Null(EmbeddingHardwareResolver.Resolve(Machine(EmbeddingAcceleration.Cpu, gpus: [Discrete]), new EmbeddingHardwareSettings(), "p", model).Gpu);
        Assert.Null(EmbeddingHardwareResolver.Resolve(Machine(unsupported: EmbeddingHardwareReasons.UnsupportedOs, gpus: [Discrete]), new EmbeddingHardwareSettings(), "p", model).Gpu);
        // Explicit choices keep working for every model.
        Assert.Null(EmbeddingHardwareResolver.Resolve(Machine(gpus: [Discrete]), new EmbeddingHardwareSettings { Default = EmbeddingDeviceChoices.Cpu }, "p", model).Gpu);
        Assert.Same(Discrete, EmbeddingHardwareResolver.Resolve(Machine(gpus: [Discrete]), new EmbeddingHardwareSettings { Default = EmbeddingDeviceChoices.Gpu(Discrete) }, "p", model).Gpu);
        Assert.Equal(gpu, OnnxEmbeddingProvider.ShouldTryGpu(EmbeddingAcceleration.Auto, model));
    }

    [Fact]
    public void Sessions_follow_the_setting_or_the_memory_and_the_plan_counts_their_memory()
    {
        const long small = 252L << 20, large = 1255L << 20;
        Assert.Equal(4, EmbeddingSessionPolicy.Sessions(Discrete, small, physicalMemoryBytes: 32L << 30));
        Assert.Equal(2, EmbeddingSessionPolicy.Sessions(Discrete, large, physicalMemoryBytes: 32L << 30));
        Assert.Equal(2, EmbeddingSessionPolicy.Sessions(Discrete, small, physicalMemoryBytes: 4L << 30));
        Assert.Equal(1, EmbeddingSessionPolicy.Sessions(Integrated, small, physicalMemoryBytes: 32L << 30));
        Assert.Equal(1, EmbeddingSessionPolicy.Sessions(Discrete with { DedicatedMemoryBytes = 2L << 30 }, large, physicalMemoryBytes: 32L << 30));
        Assert.Equal(4, EmbeddingSessionPolicy.Sessions(Integrated, small, configured: 4));
        Assert.False(EmbeddingSessionPolicy.IsValid(5));
        Assert.True(EmbeddingSessionPolicy.IsValid(null));
        var plan = EmbeddingHardwareResolver.Resolve(Machine(gpus: [Discrete]), new EmbeddingHardwareSettings { SessionsPerGpu = 3 }, "p", ModelCatalog.EmbeddingGemmaFp32Id);
        Assert.Equal(3, plan.Sessions);
        Assert.Equal(EmbeddingHardwareResolver.GpuMemoryNeeded(ModelCatalog.Find(ModelCatalog.EmbeddingGemmaFp32Id)!.TotalBytes, 3), plan.GpuMemoryBytes);
        Assert.Equal("gpu:1x3", plan.PlacementKey);
        // Two sessions: as before session counts were configurable (the placement key is unchanged).
        Assert.Equal(2 * small + (256L << 20), EmbeddingHardwareResolver.GpuMemoryNeeded(small));
        Assert.Equal("gpu:1", (plan with { Sessions = 2 }).PlacementKey);
    }

    [Fact]
    public void Inferred_spaces_use_the_device_of_the_rules_before_tracking()
    {
        var machine = Machine(gpus: [Discrete]);
        Assert.Equal(EmbeddingDevices.Cpu, EmbeddingDevicePlanner.LegacyDevice(machine, new EmbeddingHardwareSettings(), Profile()).Device);
        Assert.Equal(Gpu, EmbeddingDevicePlanner.LegacyDevice(machine, new EmbeddingHardwareSettings(), Profile(ModelCatalog.Fp16ModelId)).Device);
        Assert.Equal(Gpu, EmbeddingDevicePlanner.LegacyDevice(machine, new EmbeddingHardwareSettings { Default = EmbeddingDeviceChoices.Gpu(Discrete) }, Profile()).Device);
        Assert.Equal(EmbeddingDevices.Cpu, EmbeddingDevicePlanner.LegacyDevice(machine, new EmbeddingHardwareSettings { Default = EmbeddingDeviceChoices.Cpu }, Profile(ModelCatalog.Fp16ModelId)).Device);
    }

    // ----------------------------------------------------------------------------------------------- catalog

    [Fact]
    public void The_catalog_has_an_fp32_gpu_variant_of_embeddinggemma_with_the_gemma_licence_flow()
    {
        var q4 = ModelCatalog.Find(ModelCatalog.EmbeddingGemmaId)!;
        var fp32 = ModelCatalog.Find(ModelCatalog.EmbeddingGemmaFp32Id)!;
        Assert.Equal(ModelCatalog.EmbeddingGemmaFp32Id, q4.GpuVariantId);
        Assert.Equal(ModelCatalog.EmbeddingGemmaId, fp32.CpuVariantId);
        Assert.Equal(EmbeddingPrecisions.Fp32, fp32.Precision);
        Assert.Equal(EmbeddingPrecisions.Q4, q4.Precision);
        Assert.True(fp32.PreferGpu);
        Assert.True(fp32.RequiresLicenseAcceptance);
        Assert.Equal(q4.License, fp32.License);
        Assert.Equal(q4.LicenseUrl, fp32.LicenseUrl);
        Assert.Equal(q4.Revision, fp32.Revision);
        Assert.Equal([ModelCatalog.ModelFileName, "model.onnx_data", ModelCatalog.TokenizerFileName], fp32.Files.Select(f => f.LocalName));
        Assert.InRange(fp32.TotalBytes, 1_200_000_000, 1_300_000_000);
        Assert.All(fp32.Files, f => Assert.Matches("^[0-9a-f]{64}$", f.Sha256));
        // Its own vector space: a profile of it never shares vectors with the 4-bit model.
        Assert.NotEqual(ModelCatalog.CreateProfile(q4, "a", "a").ModelKey, ModelCatalog.CreateProfile(fp32, "a", "a").ModelKey);
        Assert.Equal(ModelCatalog.Fp16ModelId, ModelCatalog.Find(ModelCatalog.DefaultModelId)!.GpuVariantId);
    }

    [Fact]
    public async Task Downloading_the_fp32_variant_requires_accepting_its_licence()
    {
        var downloads = new ModelDownloadService(null!, null!, null!, null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<ModelDownloadService>.Instance);
        var fp32 = ModelCatalog.Find(ModelCatalog.EmbeddingGemmaFp32Id)!;
        await Assert.ThrowsAsync<ModelLicenseNotAcceptedException>(() => downloads.DownloadAsync(fp32, CancellationToken.None, licenseAccepted: false));
        Assert.Throws<ModelLicenseNotAcceptedException>(() => downloads.StartDownload(fp32.Id, licenseAccepted: false));
    }
}
