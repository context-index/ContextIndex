// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Captures the runtime's audit entries.</summary>
public sealed class CapturingAuditLog : IAuditLog
{
    public ConcurrentQueue<AuditEvent> Events { get; } = new();

    public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        Events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}

/// <summary>Strategies of test plugins (no plugin host: the registrations are given directly).</summary>
public sealed class StaticStrategySource(params PlacementStrategyRegistration[] registrations) : IModelPlacementStrategySource
{
    public List<PlacementStrategyRegistration> Registrations { get; } = [.. registrations];
    public IReadOnlyList<PlacementStrategyRegistration> Strategies => Registrations.ToList();
}

/// <summary>A placement strategy whose plan is a delegate (and, optionally, a router and status rows).</summary>
public sealed class DelegateStrategy(string id, Func<PlacementRequest, PlacementContext, CancellationToken, Task<PlacementPlan>> plan) : IModelPlacementStrategy,
    IInstanceRouter, IPlacementStatusProvider
{
    public int Calls;
    public PlacementRequest? LastRequest { get; private set; }
    public PlacementContext? LastContext { get; private set; }
    public Func<InstanceRoutingRequest, string?>? Router { get; init; }
    public Func<PlacementStatusRequest, IReadOnlyList<PlacementStatusRow>>? Rows { get; init; }
    public string Id => id;
    public string DisplayName => "Test " + id;
    public int ContractVersion => ModelPlacementApi.Version;
    public IReadOnlyList<PlacementSettingField> SettingsSchema { get; init; } = [];

    public Task<PlacementPlan> PlanAsync(PlacementRequest request, PlacementContext context, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Calls);
        LastRequest = request;
        LastContext = context;
        return plan(request, context, cancellationToken);
    }

    public string? Route(InstanceRoutingRequest request) => Router?.Invoke(request);

    public IReadOnlyList<PlacementStatusRow> DescribeStatus(PlacementStatusRequest request) => Rows?.Invoke(request) ?? [];

    public static PlacementStrategyRegistration Register(IModelPlacementStrategy strategy, bool licensed = false, PluginLicenseStatus? license = null) =>
        new("acme.placement", "Acme placement", strategy, null, licensed, () => license);
}

/// <summary>
/// Placement of local models (with the fake resident backend): stable device identities and pins that survive a changed loader order, a missing
/// pinned GPU falling back to automatic placement with the reason, CPU-only pins, a GPU's video memory shared by the models on it, plan
/// validation, replicas with routing, eject and energy saving across instances, and the fallbacks when a placement plugin is missing,
/// unlicensed, throws, is slow, returns an invalid plan or a plan that cannot be loaded.
/// </summary>
public sealed class ModelPlacementTests
{
    private const long Gb = 1L << 30;
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");
    private static readonly ChatModelRef Beta = new(FakeResidentBackend.ProviderName, "beta");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    private readonly FakeResidentBackend backend = new();
    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 21, 10, 0, 0, TimeSpan.Zero));
    private readonly CapturingAuditLog audit = new();
    private readonly StaticStrategySource strategies = new();
    private readonly ChatModelRuntime runtime;

    public ModelPlacementTests()
    {
        var services = new ServiceCollection().AddSingleton<IAuditLog>(audit).BuildServiceProvider();
        runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, clock, services.GetRequiredService<IServiceScopeFactory>(), strategies: strategies);
    }

    internal static GpuDevice Gpu(int index, string name, string? uuid, long memory = 16 * Gb, long? free = null, GpuDeviceKind kind = GpuDeviceKind.Discrete,
        string? pci = null) =>
        new()
        {
            Index = index, Name = name, Kind = kind, MemoryBytes = memory, FreeMemoryBytes = free ?? memory - Gb, ApiVersion = "1.4.0", VendorId = 0x10DE,
            DeviceId = 0x2c58, Uuid = uuid, PciAddress = pci,
        };

    /// <summary>These tests were written for idle models making room (off by default since the setting is opt-in): they switch it on.</summary>
    private static ChatRuntimeSettings MakeRoomOn => new() { UnloadIdleForRoom = true };

    private static ChatSettings Settings(Func<ChatRuntimeSettings, ChatRuntimeSettings>? change = null) => new()
    {
        Enabled = true, DefaultModel = Alpha.ToString(), ActiveModels = [Beta.ToString()], MaxConcurrentGenerations = 8, MaxQueueLength = 8,
        Runtime = change is null ? MakeRoomOn : change(MakeRoomOn),
    };

    private static ChatRuntimeSettings With(ChatRuntimeSettings runtime, ChatModelRef model, ModelRuntimeOverride own) =>
        runtime with { Models = new Dictionary<string, ModelRuntimeOverride>(runtime.Models, StringComparer.Ordinal) { [model.ToString()] = own } };

    private async Task<string> RunAsync(ChatModelRef model, ChatSettings settings, string text = "hello")
    {
        var parts = new List<string>();
        await foreach (var token in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = model, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, text)],
                       }, new GenerationStats(), new GenerationProgress(), CancellationToken.None))
            parts.Add(token);
        return string.Concat(parts);
    }

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for: " + what);
            await Task.Delay(10);
        }
    }

    private async Task<string[]> DrainAsync(params Task<string>[] tasks)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!tasks.All(t => t.IsCompleted))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out draining the generations");
            backend.Release();
            await Task.Delay(20);
        }
        return await Task.WhenAll(tasks);
    }

    private ModelRuntimeStatus StatusOf(ChatModelRef model, ChatSettings settings) => Assert.Single(runtime.GetStatus(settings).Models, m => m.Ref == model.ToString());

    // ------------------------------------------------------------------ device identity

    [Fact]
    public void Stable_ids_prefer_the_device_uuid_then_the_pci_address_and_never_use_the_loader_index()
    {
        var withUuid = Gpu(0, "NVIDIA GeForce RTX 5080 Laptop GPU", "8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b", pci: "0000:01:00.0");
        Assert.Equal("uuid:8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b", withUuid.StableId);
        Assert.Equal(withUuid.StableId, (withUuid with { Index = 3, FreeMemoryBytes = 2 * Gb }).StableId);
        var withPci = Gpu(1, "AMD Radeon(TM) 890M Graphics", null, pci: "0000:c5:00.0");
        Assert.Equal("pci:0000:c5:00.0", withPci.StableId);
        var nameOnly = Gpu(2, "Some GPU", null);
        Assert.StartsWith("name:10de:2c58:some-gpu", nameOnly.StableId, StringComparison.Ordinal);
        Assert.Equal(nameOnly.StableId, (nameOnly with { Index = 0 }).StableId);
        // Identical cards without hardware ids are told apart by their order among themselves.
        var numbered = DeviceIdentity.Number([nameOnly, nameOnly with { Index = 3 }]);
        Assert.NotEqual(numbered[0].StableId, numbered[1].StableId);
        Assert.EndsWith("#2", numbered[1].StableId, StringComparison.Ordinal);
        Assert.Null(DeviceIdentity.Hex(new byte[16]));
        Assert.Equal("0000:01:00.0", DeviceIdentity.Pci(0, 1, 0, 0));
    }

    [Fact]
    public void A_pin_finds_its_gpu_after_the_loader_order_changed_and_never_another_card_with_the_same_name()
    {
        var a = Gpu(0, "GPU A", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        var b = Gpu(1, "GPU B", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
        var pin = ModelDevicePins.Gpu(b);
        // A driver update reorders the devices: B is index 0 now; the pin still names B.
        IReadOnlyList<GpuDevice> reordered = [b with { Index = 0 }, a with { Index = 1 }];
        var found = DeviceIdentity.Find(reordered, ModelDevicePins.DeviceIdOf(pin), "GPU B");
        Assert.Equal(("GPU B", 0), (found!.Name, found.Index));
        var plan = GpuPlanner.Plan(new ChatSettings(), new GpuProbeResult { LoaderFound = true, Devices = reordered }, new ModelShape(36, 2 * Gb, Gb / 2), 8,
            choice: new DeviceChoice(b));
        Assert.Equal(("GPU B", 0, (string?)null), (plan.Device!.Name, plan.Device.Index, plan.Reason));
        // A replaced card of the same model is a different device: the hardware id does not match it.
        Assert.Null(DeviceIdentity.Find([Gpu(0, "GPU B", "cccccccccccccccccccccccccccccccc")], ModelDevicePins.DeviceIdOf(pin), "GPU B"));
        // A pin recorded with a name-only id finds the single name-only device of that name again.
        var nameOnly = Gpu(0, "Old GPU", null);
        Assert.Equal("Old GPU", DeviceIdentity.Find([nameOnly with { DeviceId = 0x1111 }], nameOnly.StableId, "Old GPU")!.Name);
        Assert.True(ModelDevicePins.IsValid(pin));
        Assert.True(ModelDevicePins.IsValid(ModelDevicePins.Cpu));
        Assert.True(ModelDevicePins.IsValid(null));
        Assert.False(ModelDevicePins.IsValid("gpu:"));
        Assert.False(ModelDevicePins.IsValid("vulkan0"));
    }

    [Fact]
    public void The_planner_uses_a_pinned_gpu_and_falls_back_to_automatic_when_it_is_missing()
    {
        var rtx = Gpu(0, "RTX", "11111111111111111111111111111111");
        var other = Gpu(1, "Other", "22222222222222222222222222222222", memory: 8 * Gb);
        var probe = new GpuProbeResult { LoaderFound = true, Devices = [rtx] };
        var shape = new ModelShape(36, 2 * Gb, Gb / 2);
        var missing = GpuPlanner.Plan(new ChatSettings(), probe, shape, 8, choice: new DeviceChoice(other));
        Assert.Equal(("RTX", GpuFallbackReasons.DeviceMissing), (missing.Device!.Name, missing.Reason));
        Assert.Contains("'Other'", missing.Detail, StringComparison.Ordinal);
        var cpu = GpuPlanner.Plan(new ChatSettings(), probe, shape, 8, choice: DeviceChoice.Cpu);
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.PinnedCpu), (cpu.Backend, cpu.Reason));
        var none = GpuPlanner.Plan(new ChatSettings(), probe with { Devices = [] , Reason = GpuFallbackReasons.NoDevice }, shape, 8, choice: new DeviceChoice(other));
        Assert.Equal(GpuBackends.Cpu, none.Backend);
    }

    // ------------------------------------------------------------------ pinning in the runtime

    [Fact]
    public async Task A_model_pinned_to_a_gpu_or_the_cpu_loads_there_and_the_status_says_so()
    {
        var rtx = Gpu(0, "NVIDIA GeForce RTX 5080 Laptop GPU", "8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b");
        backend.Gpus.Add(rtx);
        var settings = Settings(r => With(r, Alpha, new ModelRuntimeOverride { Device = ModelDevicePins.Gpu(rtx), DeviceName = rtx.Name }));
        await RunAsync(Alpha, settings);
        var target = backend.TargetOf("alpha")!;
        Assert.Equal((PlacementKinds.Device, rtx.StableId, true), (target.Kind, target.Device!.StableId, target.Pinned));
        var status = StatusOf(Alpha, settings);
        Assert.Equal((ModelDevicePins.Gpu(rtx), rtx.Name), (status.DevicePin, status.DevicePinName));
        Assert.Null(status.PinNotice);
        Assert.Equal((true, rtx.StableId, true), (status.Placement!.UsesGpu, status.Placement.DeviceId, status.Placement.Pinned));
        var instance = Assert.Single(status.Instances);
        Assert.Equal((ModelInstances.Default, ModelRuntimeStates.Ready), (instance.Id, instance.State));
        Assert.Contains("(pinned)", instance.Target, StringComparison.Ordinal);

        // Pinned to the CPU: a new load (the pin is part of the load key), on the CPU, and the reason says it is the pin.
        var cpu = Settings(r => With(r, Alpha, new ModelRuntimeOverride { Device = ModelDevicePins.Cpu }));
        Assert.True(StatusOf(Alpha, cpu).ReloadPending);
        await RunAsync(Alpha, cpu);
        Assert.Equal((PlacementKinds.Cpu, true), (backend.TargetOf("alpha")!.Kind, backend.TargetOf("alpha")!.Pinned));
        var onCpu = StatusOf(Alpha, cpu);
        Assert.Equal((false, GpuFallbackReasons.PinnedCpu), (onCpu.Placement!.UsesGpu, onCpu.Placement.Reason));
        Assert.Equal(ModelRuntimeEventKinds.Reloaded, onCpu.Events[0].Kind);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task A_missing_pinned_gpu_falls_back_to_automatic_placement_with_the_reason_in_the_status_events_and_audit()
    {
        backend.Gpus.Add(Gpu(0, "RTX", "11111111111111111111111111111111"));
        var settings = Settings(r => With(r, Alpha, new ModelRuntimeOverride { Device = "gpu:uuid:99999999999999999999999999999999", DeviceName = "Unplugged eGPU" }));
        Assert.Equal("first t0 t1 t2 ", await RunAsync(Alpha, settings));
        Assert.Equal(PlacementKinds.Automatic, backend.TargetOf("alpha")!.Kind);
        var status = StatusOf(Alpha, settings);
        Assert.Equal((GpuFallbackReasons.DeviceMissing, "Unplugged eGPU"), (status.PinNotice!.Reason, status.PinNotice.DeviceName));
        Assert.Contains("RTX", status.PinNotice.Detail, StringComparison.Ordinal);
        Assert.Contains(status.Events, e => e.Kind == ModelRuntimeEventKinds.DevicePinFallback && e.Reason == GpuFallbackReasons.DeviceMissing);
        Assert.Contains(audit.Events, e => e.Action == "chat.model-device-pin-fell-back" && e.Details!.Contains("Unplugged eGPU", StringComparison.Ordinal));
        // GPU acceleration switched off: a GPU pin cannot apply either, and says why.
        var off = settings with { GpuAcceleration = GpuAccelerationModes.Off };
        await RunAsync(Alpha, off);
        Assert.Equal(GpuFallbackReasons.Off, StatusOf(Alpha, off).PinNotice!.Reason);
    }

    [Fact]
    public void Device_pins_and_placement_settings_are_validated()
    {
        new ChatSettings { Runtime = With(new ChatRuntimeSettings(), Alpha, new ModelRuntimeOverride { Device = ModelDevicePins.Cpu }) }.Validate();
        new ChatSettings
        {
            Runtime = With(new ChatRuntimeSettings(), Alpha, new ModelRuntimeOverride { Device = "gpu:uuid:abc", DeviceName = "RTX", PlacementStrategy = "acme.gpu/split" }),
        }.Validate();
        var invalid = Assert.Throws<ValidationException>(() => new ChatSettings
        {
            Runtime = With(new ChatRuntimeSettings(), Alpha, new ModelRuntimeOverride
            {
                Device = "vulkan0", PlacementStrategy = "Not A Strategy", PlacementSettings = new Dictionary<string, string> { ["Bad Key"] = "x" },
            }),
        }.Validate());
        Assert.Contains($"Runtime.Models[{Alpha}].Device", invalid.Errors.Keys);
        Assert.Contains($"Runtime.Models[{Alpha}].PlacementStrategy", invalid.Errors.Keys);
        Assert.Contains($"Runtime.Models[{Alpha}].PlacementSettings", invalid.Errors.Keys);
        Assert.False(new ModelRuntimeOverride { Device = ModelDevicePins.Cpu }.IsEmpty);
        Assert.True(new ModelRuntimeOverride { PlacementSettings = new Dictionary<string, string>() }.IsEmpty);
    }

    // ------------------------------------------------------------------ video memory per device

    [Fact]
    public async Task Two_models_pinned_to_one_gpu_share_its_video_memory_and_an_idle_one_makes_room()
    {
        // 16 GB GPU, 15 GB free; every instance reserves 9 GB; the whole model needs about 6.9 GB with its cache and buffers.
        var rtx = Gpu(0, "RTX", "11111111111111111111111111111111");
        var other = Gpu(1, "Other", "22222222222222222222222222222222");
        backend.Gpus.AddRange([rtx, other]);
        backend.VramBytes = 9 * Gb;
        backend.Shape = new ModelShape(36, 6 * Gb, Gb / 2);
        var pinned = new ModelRuntimeOverride { Device = ModelDevicePins.Gpu(rtx), DeviceName = rtx.Name };
        var settings = Settings(r => With(With(r, Alpha, pinned), Beta, pinned) with { MaxLoadedModels = 4 });
        await RunAsync(Alpha, settings);
        var budgets = await backend.DeviceBudgetsAsync(settings, CancellationToken.None);
        Assert.Equal(9 * Gb, budgets.Single(b => b.Device.StableId == rtx.StableId).ReservedBytes);
        Assert.Equal(6 * Gb, budgets.Single(b => b.Device.StableId == rtx.StableId).FreeBytes);

        // Beta does not fit next to alpha on the RTX (6 GB left, about 5 GB usable): idle alpha is unloaded to make room there.
        await RunAsync(Beta, settings);
        Assert.Equal(["beta"], backend.Loaded);
        var alpha = StatusOf(Alpha, settings);
        Assert.Contains(alpha.Events, e => e.Kind == ModelRuntimeEventKinds.UnloadedForRoom && e.Reason!.Contains("GPU", StringComparison.Ordinal) && e.ForModel == Beta.ToString());

        // Never-unload models stay: the second one is loaded anyway (the backend offloads what fits) - never refused.
        var keep = Settings(r => With(With(r, Alpha, pinned with { NeverUnload = true }), Beta, pinned) with { MaxLoadedModels = 4 });
        await RunAsync(Alpha, keep);
        Assert.Equal(["alpha"], backend.Loaded);
        await RunAsync(Beta, keep);
        Assert.Equal(["alpha", "beta"], backend.Loaded);

        // On another GPU there is room: nothing is unloaded.
        var apart = Settings(r => With(With(r, Alpha, pinned), Beta, new ModelRuntimeOverride { Device = ModelDevicePins.Gpu(other), DeviceName = other.Name }) with { MaxLoadedModels = 4 });
        var before = backend.Unloads.Count;
        await RunAsync(Alpha, apart);
        await RunAsync(Beta, apart);
        Assert.Equal(["alpha", "beta"], backend.Loaded);
        Assert.Equal(0, backend.Violations);
        Assert.True(backend.Unloads.Count - before <= 2, "only the reloads of the changed pins unload");
    }

    // ------------------------------------------------------------------ plan validation

    [Fact]
    public void Placement_plans_are_validated()
    {
        PlacementDevice Device(string id, bool usable = true) => new(id, "GPU " + id, "discrete", "NVIDIA", 16 * Gb, 12 * Gb, 0, usable, usable ? null : "failed before");
        var request = new PlacementRequest { Model = new PlacementModel("local:m", "M", 4 * Gb, 36, Gb / 4, 1, 8192), Devices = [Device("a"), Device("b"), Device("x", usable: false)] };
        Assert.Empty(PlacementPlanValidator.Validate(PlacementPlan.Single(PlacementTarget.Device("a")), request));
        Assert.Empty(PlacementPlanValidator.Validate(PlacementPlan.Single(PlacementTarget.LayerSplit("a", new DeviceShare("a", 3), new DeviceShare("b", 2))), request));
        Assert.Empty(PlacementPlanValidator.Validate(PlacementPlan.Replicas([PlacementTarget.Device("a"), PlacementTarget.Device("b"), PlacementTarget.Cpu()]), request));
        string Problem(PlacementPlan? plan, PlacementRequest? other = null) => string.Join(" ", PlacementPlanValidator.Validate(plan, other ?? request));
        Assert.Contains("null", Problem(null), StringComparison.Ordinal);
        Assert.Contains("no instance", Problem(new PlacementPlan { Instances = [] }), StringComparison.Ordinal);
        Assert.Contains("at most", Problem(PlacementPlan.Replicas(Enumerable.Repeat(PlacementTarget.Cpu(), ModelPlacementApi.MaxInstances + 1))), StringComparison.Ordinal);
        Assert.Contains("unknown device", Problem(PlacementPlan.Single(PlacementTarget.Device("zzz"))), StringComparison.Ordinal);
        Assert.Contains("cannot be used", Problem(PlacementPlan.Single(PlacementTarget.Device("x"))), StringComparison.Ordinal);
        Assert.Contains("2 to", Problem(PlacementPlan.Single(PlacementTarget.LayerSplit("a", new DeviceShare("a", 1)))), StringComparison.Ordinal);
        Assert.Contains("twice", Problem(PlacementPlan.Single(PlacementTarget.LayerSplit("a", new DeviceShare("a", 1), new DeviceShare("a", 1)))), StringComparison.Ordinal);
        Assert.Contains("positive", Problem(PlacementPlan.Single(PlacementTarget.LayerSplit("a", new DeviceShare("a", 1), new DeviceShare("b", -1)))), StringComparison.Ordinal);
        Assert.Contains("positive", Problem(PlacementPlan.Single(PlacementTarget.LayerSplit("a", new DeviceShare("a", 1), new DeviceShare("b", double.NaN)))), StringComparison.Ordinal);
        Assert.Contains("main device", Problem(PlacementPlan.Single(PlacementTarget.LayerSplit("x", new DeviceShare("a", 1), new DeviceShare("b", 1)))), StringComparison.Ordinal);
        Assert.Contains("unknown kind", Problem(PlacementPlan.Single(new PlacementTarget { Kind = "row-split" })), StringComparison.Ordinal);
        Assert.Contains("weight", Problem(new PlacementPlan { Instances = [new PlacementInstance(PlacementTarget.Cpu(), 0)] }), StringComparison.Ordinal);
        Assert.Contains("names no device", Problem(PlacementPlan.Single(new PlacementTarget { Kind = PlacementKinds.Cpu, DeviceId = "a" })), StringComparison.Ordinal);
        Assert.Contains("GPU acceleration is off", Problem(PlacementPlan.Single(PlacementTarget.Device("a")), request with { GpuEnabled = false }), StringComparison.Ordinal);

        // Settings schemas and values.
        IReadOnlyList<PlacementSettingField> schema =
        [
            new() { Key = "share", Label = "Share", Type = PlacementSettingTypes.Number, Min = 10, Max = 90 },
            new() { Key = "mode", Label = "Mode", Type = PlacementSettingTypes.Choice, Choices = [new("fast", "Fast"), new("even", "Even")], Required = true },
            new() { Key = "gpu", Label = "GPU", Type = PlacementSettingTypes.Device },
            new() { Key = "on", Label = "On", Type = PlacementSettingTypes.Boolean },
        ];
        Assert.Empty(PlacementPlanValidator.ValidateSchema(schema));
        Assert.NotEmpty(PlacementPlanValidator.ValidateSchema([new PlacementSettingField { Key = "Bad Key", Label = "", Type = "slider" }]));
        Assert.Empty(PlacementPlanValidator.ValidateSettings(schema, new Dictionary<string, string> { ["share"] = "60", ["mode"] = "even", ["gpu"] = "a", ["on"] = "true" }, ["a"]));
        var problems = PlacementPlanValidator.ValidateSettings(schema, new Dictionary<string, string> { ["share"] = "95", ["gpu"] = "zzz", ["on"] = "yes", ["extra"] = "1" }, ["a"]);
        Assert.Equal(["extra", "gpu", "mode", "on", "share"], problems.Keys.Order(StringComparer.Ordinal));
        Assert.True(ModelPlacementApi.IsValidStrategyId("acme.gpu/layer-split"));
        Assert.False(ModelPlacementApi.IsValidStrategyId("Acme Split"));
    }

    // ------------------------------------------------------------------ instances and routing

    private DelegateStrategy Replicas(int count = 2, Func<InstanceRoutingRequest, string?>? router = null) =>
        new("acme.replicas", (_, _, _) => Task.FromResult(PlacementPlan.Replicas(Enumerable.Repeat(PlacementTarget.Automatic(), count))))
        {
            Router = router,
            Rows = request => [new PlacementStatusRow("Replicas", request.Instances.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                .. request.Instances.Select(i => new PlacementStatusRow("Busy", i.Running.ToString(System.Globalization.CultureInfo.InvariantCulture), i.InstanceId))],
        };

    private ChatSettings UsingStrategy(string id, Func<ChatRuntimeSettings, ChatRuntimeSettings>? change = null) =>
        Settings(r => With(change?.Invoke(r) ?? r, Alpha, new ModelRuntimeOverride { PlacementStrategy = id }));

    [Fact]
    public async Task Two_replicas_answer_side_by_side_and_the_status_lists_both_instances()
    {
        var strategy = Replicas();
        strategies.Registrations.Add(DelegateStrategy.Register(strategy));
        var settings = UsingStrategy(strategy.Id);
        var first = RunAsync(Alpha, settings, "hold");
        var second = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 2, "both replicas generate");
        // One slot per replica: a third question waits for one of them.
        var third = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => runtime.Load.Waiting == 1, "the third question waits");
        var status = StatusOf(Alpha, settings);
        Assert.Equal((ModelRuntimeStates.Generating, 2, 1), (status.State, status.Running, status.Queued));
        Assert.Equal(["0", "1"], status.Instances.Select(i => i.Id));
        Assert.All(status.Instances, i => Assert.Equal((ModelRuntimeStates.Generating, 1, 0.5), (i.State, i.Running, i.QueueShare)));
        Assert.Equal((strategy.Id, "Test acme.replicas", (PlacementFallback?)null), (status.PlacementStrategy, status.PlacementStrategyName, status.PlacementFallback));
        Assert.Equal([("Replicas", "2")], status.PluginRows.Select(r => (r.Label, r.Value)));
        // The model lists (chat picker) see the slots of both instances.
        Assert.Equal(new ModelLoadState(ModelRuntimeStates.Generating, 2, 1, 2), runtime.ModelStates()[Alpha.ToString()]);
        Assert.All(status.Instances, i => Assert.Equal("Busy", Assert.Single(i.PluginRows).Label));
        await DrainAsync(first, second, third);
        Assert.Equal(1, backend.MaxRunningInstance["alpha"]);
        Assert.Equal(1, backend.MaxRunningInstance["alpha#1"]);
        Assert.Equal(["alpha", "alpha#1"], backend.Loaded);
        Assert.Equal(1, strategy.Calls);
        // The strategy saw the model, its slots and the settings.
        Assert.Equal((Alpha.ToString(), 1), (strategy.LastRequest!.Model.Ref, strategy.LastRequest.Model.ParallelSlots));
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task The_router_picks_the_instance_and_a_failing_router_falls_back_to_the_least_loaded_one()
    {
        var always = Replicas(router: _ => "1");
        strategies.Registrations.Add(DelegateStrategy.Register(always));
        var settings = UsingStrategy(always.Id);
        for (var i = 0; i < 4; i++) await RunAsync(Alpha, settings);
        Assert.Equal(4, backend.Answered["alpha#1"]);
        Assert.False(backend.Answered.ContainsKey("alpha"));

        strategies.Registrations.Clear();
        var broken = new DelegateStrategy("acme.broken-router", (_, _, _) => Task.FromResult(PlacementPlan.Replicas([PlacementTarget.Automatic(), PlacementTarget.Automatic()])))
        {
            Router = _ => throw new InvalidOperationException("router bug"),
            Rows = _ => throw new InvalidOperationException("status bug"),
        };
        strategies.Registrations.Add(DelegateStrategy.Register(broken));
        var other = UsingStrategy(broken.Id);
        Assert.Equal("first t0 t1 t2 ", await RunAsync(Alpha, other));
        var status = StatusOf(Alpha, other);
        Assert.Equal(2, status.Instances.Count);
        Assert.Empty(status.PluginRows);
    }

    [Fact]
    public async Task Eject_and_energy_saving_unload_every_instance_of_a_model()
    {
        var strategy = Replicas(3);
        strategies.Registrations.Add(DelegateStrategy.Register(strategy));
        var settings = UsingStrategy(strategy.Id, r => r with { IdleUnloadMinutes = 30 });
        await RunAsync(Alpha, settings);
        Assert.Equal(["alpha", "alpha#1", "alpha#2"], backend.Loaded);
        var result = await runtime.EjectAsync(Alpha, force: false, "Admin", null);
        Assert.True(result.Unloaded);
        Assert.Empty(backend.Loaded);
        var ejected = StatusOf(Alpha, settings);
        Assert.Equal(ModelRuntimeStates.NotLoaded, ejected.State);
        Assert.Equal(ModelRuntimeStates.NotLoaded, Assert.Single(ejected.Instances).State);
        Assert.Contains(audit.Events, e => e.Action == "chat.model-unloaded" && e.Details!.Contains("3 instances", StringComparison.Ordinal));

        // Loaded again on the next question; idle for 30 minutes: energy saving unloads all three instances.
        await RunAsync(Alpha, settings);
        Assert.Equal(3, backend.Loaded.Count);
        clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(1, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Empty(backend.Loaded);
        Assert.Equal(ModelRuntimeEventKinds.UnloadedIdle, StatusOf(Alpha, settings).Events[0].Kind);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task A_forced_eject_stops_the_answers_on_every_instance()
    {
        var strategy = Replicas();
        strategies.Registrations.Add(DelegateStrategy.Register(strategy));
        var settings = UsingStrategy(strategy.Id);
        var first = RunAsync(Alpha, settings, "hold");
        var second = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 2, "both replicas generate");
        await runtime.EjectAsync(Alpha, force: true, "Admin", null);
        await Assert.ThrowsAsync<ChatModelEjectedException>(() => first);
        await Assert.ThrowsAsync<ChatModelEjectedException>(() => second);
        Assert.Empty(backend.Loaded);
        Assert.Equal(0, runtime.Load.Active);
        Assert.Equal(0, backend.Violations);
    }

    // ------------------------------------------------------------------ plugin fallbacks

    private async Task<ModelRuntimeStatus> FallbackAsync(IModelPlacementStrategy strategy, bool licensed = false, PluginLicenseStatus? license = null)
    {
        strategies.Registrations.Add(DelegateStrategy.Register(strategy, licensed, license));
        var settings = UsingStrategy(strategy.Id);
        Assert.Equal("first t0 t1 t2 ", await RunAsync(Alpha, settings));
        Assert.Equal(PlacementKinds.Automatic, backend.TargetOf("alpha")!.Kind);
        Assert.Equal(["alpha"], backend.Loaded);
        var status = StatusOf(Alpha, settings);
        Assert.Single(status.Instances);
        Assert.Contains(status.Events, e => e.Kind == ModelRuntimeEventKinds.PlacementFallback);
        Assert.Contains(audit.Events, e => e.Action == "chat.model-placement-fell-back" && e.Details!.Contains("using automatic placement", StringComparison.Ordinal));
        return status;
    }

    [Fact]
    public async Task An_unlicensed_plugin_is_not_called_and_the_model_runs_with_automatic_placement()
    {
        var strategy = Replicas();
        var expired = new PluginLicenseStatus(PluginLicenseStates.Expired, "Expired on 2026-10-01.", clock.GetUtcNow());
        var status = await FallbackAsync(strategy, licensed: true, expired);
        Assert.Equal(0, strategy.Calls);
        Assert.Equal((PlacementFallbackReasons.Unlicensed, "Acme placement", PluginLicenseStates.Expired),
            (status.PlacementFallback!.Reason, status.PlacementFallback.PluginName, status.PlacementFallback.Detail));
        Assert.Equal("Acme placement is not licensed (expired): using automatic placement", status.PlacementFallback.Describe());
    }

    [Fact]
    public async Task A_plugin_that_refuses_throws_or_returns_an_invalid_plan_falls_back_to_automatic_placement()
    {
        var refusing = new DelegateStrategy("acme.refuses", (_, _, _) => throw new PluginWorkRefusedException("acme.placement: no valid license (missing)."));
        Assert.Equal(PlacementFallbackReasons.Unlicensed, (await FallbackAsync(refusing)).PlacementFallback!.Reason);

        strategies.Registrations.Clear();
        var throwing = new DelegateStrategy("acme.throws", (_, _, _) => throw new InvalidOperationException("planner bug"));
        var failed = (await FallbackAsync(throwing)).PlacementFallback!;
        Assert.Equal(PlacementFallbackReasons.Failed, failed.Reason);
        Assert.Contains("planner bug", failed.Detail, StringComparison.Ordinal);

        strategies.Registrations.Clear();
        var invalid = new DelegateStrategy("acme.invalid", (_, _, _) => Task.FromResult(PlacementPlan.Single(PlacementTarget.Device("uuid:not-here"))));
        var rejected = (await FallbackAsync(invalid)).PlacementFallback!;
        Assert.Equal(PlacementFallbackReasons.Invalid, rejected.Reason);
        Assert.Contains("unknown device", rejected.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_plugin_or_a_plan_that_cannot_be_loaded_falls_back_to_automatic_placement()
    {
        var missing = UsingStrategy("acme.uninstalled");
        await RunAsync(Alpha, missing);
        var status = StatusOf(Alpha, missing);
        Assert.Equal((PlacementFallbackReasons.Unavailable, "acme.uninstalled"), (status.PlacementFallback!.Reason, status.PlacementFallback.StrategyId));
        Assert.Equal(PlacementKinds.Automatic, backend.TargetOf("alpha")!.Kind);
        await runtime.EjectAsync(Alpha, false, "Admin", null);

        // A split the backend cannot load: the loaded part is released, the automatic placement is loaded instead.
        var a = Gpu(0, "A", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        var b = Gpu(1, "B", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
        backend.Gpus.AddRange([a, b]);
        var split = new DelegateStrategy("acme.split", (request, _, _) => Task.FromResult(PlacementPlan.Replicas([PlacementTarget.Device(a.StableId),
            PlacementTarget.LayerSplit(a.StableId, new DeviceShare(a.StableId, 1), new DeviceShare(b.StableId, 1))])));
        strategies.Registrations.Add(DelegateStrategy.Register(split));
        var target = new InstanceTarget
        {
            Kind = PlacementKinds.Split, Main = a, Shares = [new SplitShare(a, 0.5), new SplitShare(b, 0.5)],
        };
        backend.Failures[target.Key] = "llama.cpp's Vulkan backend did not initialize B";
        var settings = UsingStrategy(split.Id);
        Assert.Equal("first t0 t1 t2 ", await RunAsync(Alpha, settings));
        Assert.Equal(["alpha"], backend.Loaded);
        Assert.Equal(PlacementKinds.Automatic, backend.TargetOf("alpha")!.Kind);
        var fallback = StatusOf(Alpha, settings).PlacementFallback!;
        Assert.Equal(PlacementFallbackReasons.LoadFailed, fallback.Reason);
        Assert.Contains("did not initialize B", fallback.Detail, StringComparison.Ordinal);
        Assert.Contains("alpha", backend.Unloads);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task A_slow_plugin_is_abandoned_after_its_time_limit()
    {
        var slow = new DelegateStrategy("acme.slow", async (_, _, _) =>
        {
            // Ignores the cancellation, like a buggy plugin: the host does not wait for it.
            await Task.Delay(TimeSpan.FromSeconds(30), CancellationToken.None);
            return PlacementPlan.Single(PlacementTarget.Cpu());
        });
        var started = DateTime.UtcNow;
        var status = await FallbackAsync(slow);
        Assert.Equal(PlacementFallbackReasons.TimedOut, status.PlacementFallback!.Reason);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task The_strategy_receives_the_devices_the_pin_the_settings_and_the_license_context()
    {
        var rtx = Gpu(0, "RTX", "11111111111111111111111111111111");
        backend.Gpus.Add(rtx);
        var valid = new PluginLicenseStatus(PluginLicenseStates.Valid, "OK", clock.GetUtcNow());
        var strategy = new DelegateStrategy("acme.inspect", (_, _, _) => Task.FromResult(PlacementPlan.Single(PlacementTarget.Device(rtx.StableId), "note from the plugin")));
        strategies.Registrations.Add(DelegateStrategy.Register(strategy, licensed: true, valid));
        var settings = Settings(r => With(r, Alpha, new ModelRuntimeOverride
        {
            PlacementStrategy = strategy.Id, Device = ModelDevicePins.Gpu(rtx), DeviceName = rtx.Name, PlacementSettings = new Dictionary<string, string> { ["mode"] = "fast" },
        }));
        await RunAsync(Alpha, settings);
        var request = strategy.LastRequest!;
        var device = Assert.Single(request.Devices);
        Assert.Equal((rtx.StableId, "RTX", "discrete", true), (device.Id, device.Name, device.Kind, device.Usable));
        Assert.Equal((rtx.StableId, "fast", ModelPlacementApi.Version), (request.PinnedDeviceId, request.Settings["mode"], request.ApiVersion));
        Assert.Same(valid, strategy.LastContext!.License);
        var status = StatusOf(Alpha, settings);
        Assert.Equal(("note from the plugin", (PlacementFallback?)null), (status.PlacementNote, status.PlacementFallback));
        Assert.Equal((PlacementKinds.Device, true), (backend.TargetOf("alpha")!.Kind, backend.TargetOf("alpha")!.Pinned));
    }

    private sealed class CapturingPublisher : ContextIndex.Core.Notifications.INotificationPublisher
    {
        public ConcurrentQueue<ContextIndex.Core.Notifications.NotificationEvent> Events { get; } = new();

        public Task PublishAsync(ContextIndex.Core.Notifications.NotificationEvent notification, CancellationToken cancellationToken = default)
        {
            Events.Enqueue(notification);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Notifications_carry_the_instance_id_and_keep_the_core_texts_for_the_only_instance()
    {
        var publisher = new CapturingPublisher();
        var notifications = new ContextIndex.Core.Notifications.AiModelNotifications(publisher);
        await notifications.ModelLoadedAsync("alpha", "GPU RTX");
        await notifications.InstanceLoadedAsync("alpha", ModelInstances.Default, "GPU RTX");
        await notifications.InstanceLoadedAsync("alpha", "1", "GPU 4070");
        await notifications.InstanceUnloadedAsync("alpha", "1", "Ejected by an administrator.");
        var events = publisher.Events.ToList();
        Assert.Equal(events[0].Body, events[1].Body);
        Assert.Equal(events[0].EffectiveDedupKey, events[1].EffectiveDedupKey);
        Assert.Null(events[0].Data);
        Assert.Equal(("alpha", "0"), (events[1].Data!["model"], events[1].Data!["instance"]));
        Assert.Equal("The model runs on GPU 4070 (instance 1).", events[2].Body);
        Assert.Equal("1", events[2].Data!["instance"]);
        Assert.NotEqual(events[1].EffectiveDedupKey, events[2].EffectiveDedupKey);
        Assert.Equal(["alpha", "GPU 4070"], events[2].Arguments);
        Assert.Equal("Ejected by an administrator. Instance 1.", events[3].Body);
    }

    // ------------------------------------------------------------------ concurrency

    [Fact]
    public async Task Several_users_on_two_instances_never_run_an_instance_that_is_being_loaded_or_unloaded()
    {
        backend.WeightBytes = 3L << 30;
        var strategy = Replicas();
        strategies.Registrations.Add(DelegateStrategy.Register(strategy));
        var settings = UsingStrategy(strategy.Id, r => r with { DefaultParallelChats = 2, MaxLoadedModels = 2, MemoryBudgetPercent = 80, IdleUnloadMinutes = 1 });
        var models = new[] { Alpha, Beta };
        // Eight users ask again and again while an administrator ejects every 15 ms and maintenance unloads idle models. A load of alpha (two
        // instances one after the other) takes longer than the time between two of its ejects, so whether two of these short questions ever
        // overlap (the second instance answers only then) is luck. Some rounds therefore hold two questions on alpha until two of its answers
        // run at once (the second one always goes to the idle second instance), eject (alpha in half of these rounds, once forced) while they
        // run and then let them finish: the second instance answers, and is unloaded during an answer, in every run on any machine.
        using var stop = new CancellationTokenSource();
        var users = Enumerable.Range(0, 8).Select(user => Task.Run(async () =>
        {
            var random = new Random(7 + user);
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(random.Next(0, 40));
                try { await RunAsync(models[user % 2], settings); }
                catch (ChatModelNoRoomException) { }
                catch (ChatBusyException) { }
                catch (ChatModelEjectedException) { }
            }
        })).ToList();
        async Task<string> HeldAsync()
        {
            try { return await RunAsync(Alpha, settings, "hold"); }
            catch (ChatModelEjectedException) { return "ejected"; }
        }
        var chaos = Task.Run(async () =>
        {
            try
            {
                for (var i = 0; i < 20; i++)
                {
                    await Task.Delay(15);
                    Task<string>[] held = [];
                    if (i % 5 == 2)
                    {
                        held = [HeldAsync(), HeldAsync()];
                        await UntilAsync(() => backend.Running("alpha") >= 2, "two answers of alpha at once");
                    }
                    try { await runtime.EjectAsync(models[i % 2], force: i % 4 == 0, "Admin", null); }
                    catch (InvalidOperationException) { }
                    // Releases until both held questions ended (one may still have been waiting for a load and hold after a release).
                    await DrainAsync(held);
                    clock.Advance(TimeSpan.FromMinutes(2));
                    await runtime.RunMaintenanceAsync(settings, CancellationToken.None);
                }
            }
            finally
            {
                await stop.CancelAsync();
            }
        });
        await Task.WhenAll(users.Append(chaos)).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(0, backend.Violations);
        Assert.Equal(0, runtime.Load.Active);
        Assert.Equal(0, runtime.Load.Waiting);
        // Alpha's two instances never ran more than their two slots each; both were used.
        Assert.True(backend.MaxRunningInstance.GetValueOrDefault("alpha") <= 2);
        Assert.True(backend.MaxRunningInstance.GetValueOrDefault("alpha#1") <= 2);
        Assert.True(backend.Answered.ContainsKey("alpha#1"), "the second instance answered");
        Assert.True(backend.MaxRunning.GetValueOrDefault("alpha") <= 4);
    }
}
