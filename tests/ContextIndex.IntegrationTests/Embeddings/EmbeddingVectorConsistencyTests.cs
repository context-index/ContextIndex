// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>A machine with settable identity: its fingerprint, operating system and the driver of every GPU.</summary>
public sealed class FakeDeviceIdentities : IEmbeddingDeviceIdentities
{
    public string Machine { get; set; } = "machine-a";
    public string Os { get; set; } = "Windows 11 26300";
    public Dictionary<string, string> Drivers { get; } = new(StringComparer.Ordinal);

    public string? Driver(string device) => Drivers.GetValueOrDefault(device);
}

/// <summary>
/// The second step of the vector-space guard with fake devices, identities and clock (no model or GPU): every comparison is made against the
/// space's reference probe (the vectors as made); a new GPU driver (or runtime, system, machine) measures the probe texts again - matching
/// vectors continue, drifted ones follow the policy; the periodic spot check; a data folder moved to another machine (re-homed when a device
/// here makes the same vectors, else a decision); a device missing for the configured days; the three answers to a decision; a fresh space
/// marker for the same device; spaces recorded before reference probes existed.
/// </summary>
public sealed class EmbeddingVectorConsistencyTests
{
    private const string Gpu = "gpu:uuid:00000000000000000000000000000001";
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static readonly EmbeddingGpu Discrete = new()
    {
        StableId = "uuid:00000000000000000000000000000001", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 1, Kind = GpuDeviceKind.Discrete,
        VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
    };

    private static EmbeddingProfile Profile(string revision = "5090578d9565") => new()
    {
        Id = "p", Provider = "onnx", Model = ModelCatalog.EmbeddingGemmaFp32Id, Revision = revision, Dimensions = 768, Enabled = true,
    };

    private static EmbeddingDevicePlan Planned(string choice, EmbeddingGpu? gpu = null) => new() { Choice = choice, Gpu = gpu };

    private static EmbeddingProbe Probe(string device, double cosine) => new()
    {
        Model = ModelCatalog.EmbeddingGemmaFp32Id, Device = device, Dimensions = 3, MeasuredAt = Start,
        Vectors = EmbeddingProbe.Encode(Enumerable.Range(0, 4).Select(_ => new[] { (float)cosine, (float)Math.Sqrt(1 - cosine * cosine), 0f }).ToArray()),
    };

    private sealed record Setup(EmbeddingVectorGuard Guard, FakeDeviceIdentities Identities, ManualTimeProvider Clock, Func<EmbeddingHardwareSettings> Settings);

    private static Setup Create(string policy = EmbeddingFallbackPolicies.Pause, int? spotCheckHours = null, int? deviceGoneDays = null)
    {
        var identities = new FakeDeviceIdentities();
        identities.Drivers[Gpu] = "32.0.15.6094";
        var clock = new ManualTimeProvider(Start);
        EmbeddingHardwareSettings Settings() => new() { FallbackPolicy = policy, SpotCheckHours = spotCheckHours, DeviceGoneDays = deviceGoneDays };
        return new Setup(new EmbeddingVectorGuard(new EmbeddingVectorSpaceStore(), Settings, clock, identities), identities, clock, Settings);
    }

    private static readonly string[] Both = [EmbeddingDevices.Cpu, Gpu];

    private static EmbeddingGuardRequest OnGpu(EmbeddingProfile profile, bool fallback = false) =>
        new(profile, Planned(EmbeddingDeviceChoices.Gpu(Discrete), Discrete), Gpu, Discrete.Name, fallback, Both);

    /// <summary>A space made on the GPU with driver 32.0.15.6094 (its reference probe the first measurement).</summary>
    private static EmbeddingProfile SpaceOnGpu(Setup setup)
    {
        var profile = Profile();
        var verdict = setup.Guard.Check(OnGpu(profile), device => Probe(device, 1));
        Assert.Equal(EmbeddingGuardReasons.Established, verdict.Reason);
        var space = setup.Guard.Space(profile.ModelKey)!;
        Assert.Equal("32.0.15.6094", space.ReferenceProbe!.Driver);
        Assert.Equal("machine-a", space.Machine);
        return profile;
    }

    [Fact]
    public void A_new_gpu_driver_measures_the_probes_again_and_matching_vectors_continue()
    {
        var setup = Create();
        var profile = SpaceOnGpu(setup);
        var measured = new List<string>();
        // Same driver: the stored probe is current, nothing is measured.
        Assert.Equal(EmbeddingGuardReasons.SameDevice, setup.Guard.Check(OnGpu(profile), d => { measured.Add(d); return Probe(d, 1); }).Reason);
        Assert.Empty(measured);

        setup.Identities.Drivers[Gpu] = "32.0.15.7000";
        var verdict = setup.Guard.Check(OnGpu(profile), d => { measured.Add(d); return Probe(d, 0.99999); });
        Assert.Equal([Gpu], measured);
        Assert.Equal(EmbeddingGuardAction.Proceed, verdict.Action);
        Assert.Equal(EmbeddingVectorCheckTriggers.Reprobe, verdict.Trigger);
        Assert.Equal(EmbeddingProbeChanges.Driver, verdict.Change);
        Assert.Equal("driver 32.0.15.6094", verdict.ChangedFrom);
        Assert.Equal("driver 32.0.15.7000", verdict.ChangedTo);
        var check = setup.Guard.Space(profile.ModelKey)!.LastCheck!;
        Assert.True(check.Consistent);
        Assert.Equal(EmbeddingProbeChanges.Driver, check.Change);
        // The reference probe stays the vectors as made (driver 32.0.15.6094).
        Assert.Equal("32.0.15.6094", setup.Guard.Space(profile.ModelKey)!.ReferenceProbe!.Driver);
        Assert.Equal("32.0.15.7000", setup.Guard.Probe(profile.Model, Gpu)!.Driver);
    }

    [Theory]
    [InlineData(EmbeddingFallbackPolicies.Pause, EmbeddingGuardAction.Pause)]
    [InlineData(EmbeddingFallbackPolicies.ContinueAndMark, EmbeddingGuardAction.ProceedAndMark)]
    [InlineData(EmbeddingFallbackPolicies.SwitchSpace, EmbeddingGuardAction.SwitchSpace)]
    public void A_driver_whose_vectors_drifted_follows_the_policy(string policy, EmbeddingGuardAction expected)
    {
        var setup = Create(policy);
        var profile = SpaceOnGpu(setup);
        setup.Identities.Drivers[Gpu] = "33.0.0.1";
        var verdict = setup.Guard.Check(OnGpu(profile), d => Probe(d, 0.995));
        Assert.Equal(EmbeddingGuardReasons.Drifted, verdict.Reason);
        Assert.Equal(expected, verdict.Action);
        Assert.Equal(policy, verdict.Policy);
        Assert.Equal(0.995, verdict.MinCosine!.Value, 4);
        Assert.False(setup.Guard.Space(profile.ModelKey)!.LastCheck!.Consistent);
        // Automatic does not move away from the device that made the vectors: it is the one that drifted.
        var automatic = setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto, Discrete), Gpu, Discrete.Name, false, Both), _ => null);
        Assert.Equal(expected, automatic.Action);
    }

    [Fact]
    public void Another_device_is_compared_with_the_vectors_as_made_not_with_the_reference_devices_latest_probe()
    {
        var setup = Create();
        var profile = SpaceOnGpu(setup);
        // The GPU's new driver drifted; the CPU matches the vectors the space holds, not the GPU's new probe.
        setup.Identities.Drivers[Gpu] = "33.0.0.1";
        setup.Guard.Check(OnGpu(profile), d => Probe(d, 0.99));
        var cpu = setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Gpu(Discrete), Discrete), EmbeddingDevices.Cpu, null, true, Both),
            d => Probe(d, 1));
        Assert.Equal(EmbeddingGuardAction.Proceed, cpu.Action);
        Assert.Equal(EmbeddingGuardReasons.Consistent, cpu.Reason);
        Assert.Equal(1, setup.Guard.CompareWithSpace(setup.Guard.Space(profile.ModelKey)!, EmbeddingDevices.Cpu)!.Value.Min, 6);
    }

    [Fact]
    public void The_spot_check_is_due_after_its_interval_and_a_drop_applies_the_policy()
    {
        var setup = Create(EmbeddingFallbackPolicies.ContinueAndMark, spotCheckHours: 24);
        var profile = SpaceOnGpu(setup);
        Assert.False(setup.Guard.SpotCheckDue(profile.ModelKey));
        setup.Clock.Advance(TimeSpan.FromHours(25));
        Assert.True(setup.Guard.SpotCheckDue(profile.ModelKey));

        var ok = setup.Guard.SpotCheck(profile, Probe(Gpu, 0.999995), Discrete.Name);
        Assert.Equal(EmbeddingGuardAction.Proceed, ok.Action);
        Assert.Equal(EmbeddingVectorCheckTriggers.SpotCheck, ok.Trigger);
        Assert.False(setup.Guard.SpotCheckDue(profile.ModelKey));

        setup.Clock.Advance(TimeSpan.FromHours(25));
        var drop = setup.Guard.SpotCheck(profile, Probe(Gpu, 0.98), Discrete.Name, EmbeddingVectorCheckTriggers.Manual);
        Assert.Equal(EmbeddingGuardAction.ProceedAndMark, drop.Action);
        Assert.Equal(EmbeddingGuardReasons.Drifted, drop.Reason);
        var check = setup.Guard.Space(profile.ModelKey)!.LastCheck!;
        Assert.False(check.Consistent);
        Assert.Equal(EmbeddingVectorCheckTriggers.Manual, check.Trigger);
        Assert.Equal(setup.Clock.GetUtcNow(), check.At);

        // A due spot check at load time measures again although the probe is current.
        setup.Clock.Advance(TimeSpan.FromHours(25));
        var measured = 0;
        var load = setup.Guard.Check(OnGpu(profile), d => { measured++; return Probe(d, 1); }, remeasure: setup.Guard.SpotCheckDue(profile.ModelKey));
        Assert.Equal(1, measured);
        Assert.Equal(EmbeddingVectorCheckTriggers.SpotCheck, load.Trigger);
        Assert.Equal(EmbeddingGuardAction.Proceed, load.Action);
        // 0 turns the periodic spot check off.
        Assert.False(Create(spotCheckHours: 0).Guard.SpotCheckDue(profile.ModelKey));
    }

    [Fact]
    public void Another_machine_without_the_gpu_asks_for_a_decision_and_the_answers_are_recorded()
    {
        var setup = Create(deviceGoneDays: 5);
        var profile = SpaceOnGpu(setup);
        setup.Identities.Machine = "machine-b";
        setup.Identities.Drivers.Clear();
        var raised = Assert.Single(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
        Assert.Equal(EmbeddingVectorSpaceDecisionKinds.MachineChanged, raised.Kind);
        var decision = setup.Guard.Space(profile.ModelKey)!.Decision!;
        Assert.Equal(Gpu, decision.Device);
        // Asked once.
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));

        setup.Guard.Decide(profile.ModelKey, EmbeddingVectorSpaceDecisions.KeepWaiting);
        Assert.Null(setup.Guard.Space(profile.ModelKey)!.Decision);
        Assert.Equal(Start.AddDays(5), setup.Guard.Space(profile.ModelKey)!.WaitUntil);
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
        setup.Clock.Advance(TimeSpan.FromDays(5));
        Assert.Single(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));

        setup.Guard.Decide(profile.ModelKey, EmbeddingVectorSpaceDecisions.ContinueAndMark);
        var space = setup.Guard.Space(profile.ModelKey)!;
        Assert.Equal(EmbeddingFallbackPolicies.ContinueAndMark, space.Policy);
        Assert.Null(space.Decision);
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
        // The space's own policy applies to a fallback here (the CPU's vectors differ).
        var cpu = setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto), EmbeddingDevices.Cpu, null, true, [EmbeddingDevices.Cpu]),
            d => Probe(d, 0.97));
        Assert.Equal(EmbeddingGuardAction.ProceedAndMark, cpu.Action);
    }

    [Fact]
    public void Another_machine_whose_device_makes_the_same_vectors_takes_over_the_space()
    {
        var setup = Create();
        var profile = SpaceOnGpu(setup);
        setup.Identities.Machine = "machine-b";
        var verdict = setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto), EmbeddingDevices.Cpu, null, true, [EmbeddingDevices.Cpu]),
            d => Probe(d, 1));
        Assert.Equal(EmbeddingGuardAction.Proceed, verdict.Action);
        Assert.True(verdict.Rehomed);
        var space = setup.Guard.Space(profile.ModelKey)!;
        Assert.Equal(EmbeddingDevices.Cpu, space.ReferenceDevice);
        Assert.Equal("machine-b", space.Machine);
        Assert.Equal(EmbeddingVectorSpaceOrigins.Rehomed, space.Origin);
        Assert.Equal(Gpu, space.ReferenceProbe!.Device);
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
    }

    [Fact]
    public void The_cpu_of_another_machine_with_other_vectors_asks_for_a_decision_and_pauses()
    {
        var setup = Create();
        var profile = Profile();
        var cpu = new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Cpu), EmbeddingDevices.Cpu, null, false, [EmbeddingDevices.Cpu]);
        setup.Guard.Check(cpu, d => Probe(d, 1));
        setup.Identities.Machine = "machine-b";
        // Watched first: the CPU is here, its vectors are compared when the model loads.
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
        var verdict = setup.Guard.Check(cpu, d => Probe(d, 0.995));
        Assert.Equal(EmbeddingGuardReasons.Drifted, verdict.Reason);
        Assert.Equal(EmbeddingProbeChanges.Machine, verdict.Change);
        Assert.Equal(EmbeddingGuardAction.Pause, verdict.Action);
        Assert.Equal(EmbeddingVectorSpaceDecisionKinds.MachineChanged, verdict.DecisionRaised);
        Assert.NotNull(setup.Guard.Space(profile.ModelKey)!.Decision);
    }

    [Fact]
    public void A_device_missing_for_the_configured_days_asks_for_a_decision_and_its_return_clears_it()
    {
        var setup = Create(deviceGoneDays: 7);
        var profile = SpaceOnGpu(setup);
        Assert.Empty(setup.Guard.Watch([profile], Both));
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
        Assert.Equal(Start, setup.Guard.Space(profile.ModelKey)!.ReferenceMissingSince);
        setup.Clock.Advance(TimeSpan.FromDays(6));
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
        setup.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(EmbeddingVectorSpaceDecisionKinds.DeviceGone, Assert.Single(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu])).Kind);
        // The GPU is back: nothing to decide any more.
        Assert.Empty(setup.Guard.Watch([profile], Both));
        Assert.Null(setup.Guard.Space(profile.ModelKey)!.Decision);
        Assert.Null(setup.Guard.Space(profile.ModelKey)!.ReferenceMissingSince);
    }

    [Fact]
    public void A_device_here_with_the_same_vectors_keeps_a_missing_device_from_asking()
    {
        var setup = Create(deviceGoneDays: 1);
        var profile = SpaceOnGpu(setup);
        setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]);
        setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Auto), EmbeddingDevices.Cpu, null, true, [EmbeddingDevices.Cpu]), d => Probe(d, 1));
        setup.Clock.Advance(TimeSpan.FromDays(2));
        Assert.Empty(setup.Guard.Watch([profile], [EmbeddingDevices.Cpu]));
    }

    [Fact]
    public void Re_embedding_on_the_same_device_gets_a_new_space_marker()
    {
        var setup = Create();
        var profile = Profile("5090578d9565-on-cpu");
        setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Cpu), EmbeddingDevices.Cpu, null, false, [EmbeddingDevices.Cpu]), d => Probe(d, 1));
        // The CPU drifted (another machine): its vectors no longer match the space's, so the same marker cannot be reused.
        setup.Identities.Machine = "machine-b";
        setup.Guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Cpu), EmbeddingDevices.Cpu, null, false, [EmbeddingDevices.Cpu]), d => Probe(d, 0.99));
        var revision = setup.Guard.RevisionFor(profile, EmbeddingDevices.Cpu);
        Assert.Equal("5090578d9565-on-cpu-g2", revision);
        Assert.Equal("5090578d9565", EmbeddingVectorSpaceMarker.BaseRevision(revision));
        var previous = profile.ModelKey;
        profile.Revision = revision;
        setup.Guard.Switched(profile, previous, EmbeddingDevices.Cpu, null);
        var space = setup.Guard.Space(profile.ModelKey)!;
        Assert.Equal("machine-b", space.Machine);
        Assert.Equal(0.99, EmbeddingConsistency.Compare(space.ReferenceProbe!.Decode(), Probe(EmbeddingDevices.Cpu, 1).Decode())!.Value.Min, 4);
        Assert.NotNull(setup.Guard.Space(previous)!.RetiredAt);
    }

    [Fact]
    public void A_space_recorded_before_reference_probes_adopts_its_devices_probe_without_reporting_a_change()
    {
        var identities = new FakeDeviceIdentities();
        var store = new EmbeddingVectorSpaceStore();
        var guard = new EmbeddingVectorGuard(store, time: new ManualTimeProvider(Start), identities: identities);
        var profile = Profile();
        // As the first version stored them: no machine, system, driver or reference probe.
        store.Update(data => data with
        {
            Probes = [Probe(EmbeddingDevices.Cpu, 1)],
            Spaces = [new EmbeddingVectorSpaceRecord { ModelKey = profile.ModelKey, Model = profile.Model, Revision = profile.Revision, ReferenceDevice = EmbeddingDevices.Cpu }],
        });
        var measured = 0;
        var verdict = guard.Check(new EmbeddingGuardRequest(profile, Planned(EmbeddingDeviceChoices.Cpu), EmbeddingDevices.Cpu, null, false, [EmbeddingDevices.Cpu]),
            d => { measured++; return Probe(d, 1); });
        Assert.Equal(1, measured);
        Assert.Equal(EmbeddingGuardReasons.SameDevice, verdict.Reason);
        Assert.Null(verdict.Change);
        var space = guard.Space(profile.ModelKey)!;
        Assert.Equal("machine-a", space.Machine);
        Assert.Null(space.ReferenceProbe!.Machine);
    }

    [Fact]
    public void The_check_settings_and_the_new_space_fields_fall_back_to_safe_defaults()
    {
        var invalid = EmbeddingHardwareStore.Read("""{"spotCheckHours":-1,"deviceGoneDays":0}""");
        Assert.Null(invalid.SpotCheckHours);
        Assert.Equal(EmbeddingVectorChecks.DefaultSpotCheckHours, invalid.SpotCheckInterval);
        Assert.Equal(EmbeddingVectorChecks.DefaultDeviceGoneDays, invalid.DeviceGoneAfter);
        var valid = EmbeddingHardwareStore.Read("""{"spotCheckHours":0,"deviceGoneDays":30}""");
        Assert.Equal(0, valid.SpotCheckInterval);
        Assert.Equal(30, valid.DeviceGoneAfter);
        var read = EmbeddingVectorSpaceStore.Read("""{"spaces":[{"modelKey":"onnx:x@1","model":"x","referenceDevice":"cpu","policy":"explode","decision":{"kind":"what"}}]}""");
        var space = Assert.Single(read.Spaces);
        Assert.Null(space.Policy);
        Assert.Null(space.Decision);
        Assert.Equal("1.2.3.4", DxgiAdapters.Format(0x0001_0002_0003_0004));
    }
}
