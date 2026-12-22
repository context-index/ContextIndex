// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>Instance ids of a model in the shared runtime. The core always creates exactly one instance: <see cref="Default"/>.</summary>
public static class ModelInstances
{
    /// <summary>The first (in the core: the only) instance of a model.</summary>
    public const string Default = "0";

    /// <summary>The id of the instance at a position of the plan ("0", "1", ...).</summary>
    public static string IdAt(int index) => index.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// Where one instance runs, resolved against the detected devices: automatic, CPU only, one GPU, or a layer split (main device, devices
/// and ratios). The core produces automatic, CPU and single-GPU targets; splits come only from placement plugins.
/// </summary>
public sealed record InstanceTarget
{
    /// <summary><see cref="PlacementKinds"/>.</summary>
    public required string Kind { get; init; }
    public GpuDevice? Device { get; init; }
    /// <summary>A split's main device.</summary>
    public GpuDevice? Main { get; init; }
    /// <summary>A split's devices and their ratios (normalized to a sum of 1), in priority order.</summary>
    public IReadOnlyList<SplitShare> Shares { get; init; } = [];
    /// <summary>An administrator pinned the model to this device (or the CPU).</summary>
    public bool Pinned { get; init; }

    public static InstanceTarget Automatic { get; } = new() { Kind = PlacementKinds.Automatic };

    public static InstanceTarget Cpu(bool pinned = false) => new() { Kind = PlacementKinds.Cpu, Pinned = pinned };

    public static InstanceTarget OnDevice(GpuDevice device, bool pinned = false) => new() { Kind = PlacementKinds.Device, Device = device, Pinned = pinned };

    /// <summary>The device choice of a single-device or CPU target (null: automatic or a split).</summary>
    public DeviceChoice? Choice => Kind switch
    {
        PlacementKinds.Cpu => DeviceChoice.Cpu with { Pinned = Pinned },
        PlacementKinds.Device when Device is not null => new DeviceChoice(Device, Pinned: Pinned),
        _ => null,
    };

    public bool IsSplit => Kind == PlacementKinds.Split && Shares.Count > 1;

    /// <summary>The devices the target uses (none for automatic and CPU).</summary>
    public IEnumerable<GpuDevice> Devices => IsSplit ? Shares.Select(s => s.Device) : Device is { } device ? [device] : [];

    /// <summary>A stable text for load keys and the log: "automatic", "cpu", "device:uuid:…", "split:uuid:a=0.6,uuid:b=0.4".</summary>
    public string Key => Kind switch
    {
        PlacementKinds.Device => "device:" + Device?.StableId,
        PlacementKinds.Split => "split:" + Main?.StableId + ">" + string.Join(',', Shares.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Device.StableId}={s.Ratio:0.###}"))),
        _ => Kind,
    };

    /// <summary>"automatic", "CPU (pinned)", "GPU NVIDIA RTX 5080 (pinned)", "split RTX 5080 60 % + RTX 4070 40 %".</summary>
    public string Describe() => Kind switch
    {
        PlacementKinds.Cpu => "CPU" + (Pinned ? " (pinned)" : ""),
        PlacementKinds.Device => "GPU " + Device?.Name + (Pinned ? " (pinned)" : ""),
        PlacementKinds.Split => "split " + string.Join(" + ", Shares.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Device.Name} {s.Ratio * 100:0} %"))),
        _ => "automatic",
    };

    public PlacementTarget ToSdk() => Kind switch
    {
        PlacementKinds.Cpu => PlacementTarget.Cpu(),
        PlacementKinds.Device when Device is not null => PlacementTarget.Device(Device.StableId),
        PlacementKinds.Split when Main is not null => PlacementTarget.LayerSplit(Main.StableId, Shares.Select(s => new DeviceShare(s.Device.StableId, s.Ratio)).ToArray()),
        _ => PlacementTarget.Automatic(),
    };
}

/// <summary>A device's share of a split (ratio 0..1).</summary>
public sealed record SplitShare(GpuDevice Device, double Ratio);

/// <summary>One instance of a resolved placement.</summary>
public sealed record ResolvedInstance(string Id, InstanceTarget Target, double Weight = 1.0);

/// <summary>Why the runtime did not use the model's placement strategy (codes; the UI localizes them).</summary>
public static class PlacementFallbackReasons
{
    /// <summary>The strategy's plugin is not installed, disabled or not approved.</summary>
    public const string Unavailable = "unavailable";
    /// <summary>The plugin's license is not usable (missing, invalid, expired, ...).</summary>
    public const string Unlicensed = "unlicensed";
    /// <summary>The strategy threw.</summary>
    public const string Failed = "failed";
    /// <summary>The strategy did not answer within <see cref="ModelPlacementApi.PlanTimeout"/>.</summary>
    public const string TimedOut = "timed-out";
    /// <summary>The plan did not pass <see cref="PlacementPlanValidator"/>.</summary>
    public const string Invalid = "invalid";
    /// <summary>Loading the model with the plugin's plan failed; the automatic placement was loaded instead.</summary>
    public const string LoadFailed = "load-failed";

    public static IReadOnlyList<string> All { get; } = [Unavailable, Unlicensed, Failed, TimedOut, Invalid, LoadFailed];
}

/// <summary>The model's strategy was not used: why, which plugin, and the technical detail (English).</summary>
public sealed record PlacementFallback(string Reason, string StrategyId, string? PluginName, string? Detail)
{
    /// <summary>"Plugin X unavailable: using automatic placement" (English, for the log, the audit and the events).</summary>
    public string Describe() => (PluginName ?? StrategyId) + Reason switch
    {
        PlacementFallbackReasons.Unavailable => " unavailable",
        PlacementFallbackReasons.Unlicensed => " is not licensed",
        PlacementFallbackReasons.TimedOut => " did not answer in time",
        PlacementFallbackReasons.Invalid => " returned an invalid placement",
        PlacementFallbackReasons.LoadFailed => ": its placement could not be loaded",
        _ => " failed",
    } + (Detail is null ? "" : $" ({Detail})") + ": using automatic placement";
}

/// <summary>The model's own device could not be used as pinned (missing or unusable): automatic placement is used.</summary>
/// <param name="Reason"><see cref="GpuFallbackReasons.DeviceMissing"/> or another <see cref="GpuFallbackReasons"/> code.</param>
public sealed record DevicePinNotice(string Reason, string DeviceName, string DeviceId, string Detail);

/// <summary>What the runtime loads for a model: the strategy that decided, its instances, and why something else was used.</summary>
public sealed record ResolvedPlacement
{
    public const string CoreStrategyId = AutomaticPlacementStrategy.StrategyId;

    public required IReadOnlyList<ResolvedInstance> Instances { get; init; }
    /// <summary>The strategy that made the plan (<see cref="CoreStrategyId"/> for the built-in one).</summary>
    public string StrategyId { get; init; } = CoreStrategyId;
    public string? StrategyName { get; init; }
    /// <summary>The plugin of the strategy (null: the built-in one).</summary>
    public string? PluginId { get; init; }
    public string? PluginName { get; init; }
    public PlacementFallback? Fallback { get; init; }
    public DevicePinNotice? PinNotice { get; init; }
    public string? Note { get; init; }
    public IInstanceRouter? Router { get; init; }
    public IPlacementStatusProvider? StatusProvider { get; init; }
    /// <summary>The strategy's observer of instance events (plugin API 1.3), or null.</summary>
    public IInstanceLifecycleObserver? Observer { get; init; }
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>The device budgets the plan was made with (the runtime sets them; for the load's <see cref="ModelLoadSignal"/>).</summary>
    public IReadOnlyList<DeviceBudget> Budgets { get; init; } = [];
    /// <summary>The model's shape the plan was made with (null: unknown).</summary>
    public ModelShape? Shape { get; init; }

    public bool FromPlugin => PluginId is not null;

    /// <summary>A stable text for the load key: the strategy and every instance's target.</summary>
    public string Key => StrategyId + "[" + string.Join(';', Instances.Select(i => i.Target.Key)) + "]";
}

/// <summary>A strategy of an active plugin with what the host knows about the plugin's license.</summary>
/// <param name="Licensed">The plugin registered a license check (it is a licensed plugin).</param>
/// <param name="License">The latest license status the plugin reported (null: none yet).</param>
public sealed record PlacementStrategyRegistration(string PluginId, string PluginName, IModelPlacementStrategy Strategy, IPluginHost? Host, bool Licensed,
    Func<PluginLicenseStatus?> License);

/// <summary>The placement strategies of the active <c>model-placement</c> plugins (the host's plugin runtime; empty without plugins).</summary>
public interface IModelPlacementStrategySource
{
    IReadOnlyList<PlacementStrategyRegistration> Strategies { get; }
}

/// <summary>Video memory of a device for the placement: what the loaded models reserve on it and what is left (the probe's free memory minus that).</summary>
/// <param name="Reason">Why the device is not usable (<see cref="GpuFallbackReasons"/>), when it is not.</param>
/// <param name="MeasuredAt">
/// When the device's free memory was measured (the probe); null: unknown. Memory other parts of the process allocated after that (a local
/// embedding model, <see cref="IGpuMemoryNeighbor"/>) is not in <paramref name="FreeBytes"/> yet.
/// </param>
public sealed record DeviceBudget(GpuDevice Device, long ReservedBytes, long FreeBytes, bool Usable, string? Note = null, string? Reason = null,
    DateTimeOffset? MeasuredAt = null);

/// <summary>The built-in placement (option 1): the model's pinned GPU or the CPU, else the automatic choice.</summary>
public sealed class AutomaticPlacementStrategy : IModelPlacementStrategy
{
    public const string StrategyId = "core.automatic";
    public static AutomaticPlacementStrategy Instance { get; } = new();

    public string Id => StrategyId;
    public string DisplayName => "Automatic";
    public int ContractVersion => ModelPlacementApi.Version;
    public IReadOnlyList<PlacementSettingField> SettingsSchema => [];

    public Task<PlacementPlan> PlanAsync(PlacementRequest request, PlacementContext context, CancellationToken cancellationToken) =>
        Task.FromResult(PlacementPlan.Single(request.PinnedDeviceId switch
        {
            null => PlacementTarget.Automatic(),
            ModelDevicePins.Cpu => PlacementTarget.Cpu(),
            var id when request.Devices.Any(d => d.Id == id && d.Usable) => PlacementTarget.Device(id),
            _ => PlacementTarget.Automatic(),
        }));
}

/// <summary>The input of <see cref="ModelPlacementResolver.ResolveAsync"/>.</summary>
public sealed record PlacementInput
{
    public required ChatModelRef Model { get; init; }
    public required ChatSettings Settings { get; init; }
    public string? DisplayName { get; init; }
    public ModelShape? Shape { get; init; }
    public int Slots { get; init; } = 1;
    public IReadOnlyList<DeviceBudget> Devices { get; init; } = [];
    public IReadOnlyList<PlacementCurrentInstance> Current { get; init; } = [];
    /// <summary>Resolve with the built-in strategy even when the model has another one (after its plan failed to load).</summary>
    public bool ForceAutomatic { get; init; }
}

/// <summary>
/// Turns a model's settings into the instances to load: the device pin (by stable identity; a missing or unusable pinned GPU falls back to
/// automatic placement with the reason), and the model's placement strategy - the built-in one, or a plugin's, which is called with a time
/// limit and exception guard and whose plan is validated. Whenever a plugin's strategy is missing, unlicensed, slow, throws or returns an
/// invalid plan, the built-in placement is used and <see cref="ResolvedPlacement.Fallback"/> says why; the resolver never throws (except
/// for cancellation).
/// </summary>
public sealed class ModelPlacementResolver(IModelPlacementStrategySource? strategies, ILogger logger, TimeProvider time)
{
    /// <summary>The strategies of active plugins (empty without plugins).</summary>
    public IReadOnlyList<PlacementStrategyRegistration> Available
    {
        get
        {
            try { return strategies?.Strategies ?? []; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Listing the placement strategies failed"); return []; }
        }
    }

    public async Task<ResolvedPlacement> ResolveAsync(PlacementInput input, CancellationToken cancellationToken)
    {
        var key = input.Model.ToString();
        var own = input.Settings.Runtime.For(key);
        var probed = input.Devices.Select(d => d.Device).ToList();
        var (pinned, notice) = ResolvePin(own, probed, input.Devices, input.Settings);
        var automatic = new ResolvedPlacement { Instances = [new ResolvedInstance(ModelInstances.Default, pinned)], PinNotice = notice, StrategyName = "Automatic" };
        if (own.PlacementStrategy is not { } strategyId || strategyId == AutomaticPlacementStrategy.StrategyId || input.ForceAutomatic) return automatic;

        var registration = Available.FirstOrDefault(s => SafeId(s) == strategyId);
        if (registration is null)
            return automatic with { Fallback = new PlacementFallback(PlacementFallbackReasons.Unavailable, strategyId, null, "not installed, disabled or not approved") };
        var plugin = registration.PluginName;
        PluginLicenseStatus? license = null;
        try { license = registration.License(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the license status of {Plugin} failed", registration.PluginId); }
        if (registration.Licensed && license is { IsUsable: false })
            return automatic with { Fallback = new PlacementFallback(PlacementFallbackReasons.Unlicensed, strategyId, plugin, license.State) };

        var request = Request(input, own, probed);
        PlacementPlan? plan;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ModelPlacementApi.PlanTimeout);
            // Plugin code runs on the thread pool: a strategy that blocks synchronously cannot hold up the caller beyond the time limit.
            var call = Task.Run(() => registration.Strategy.PlanAsync(request, new PlacementContext(license, registration.Host, time), timeout.Token), CancellationToken.None);
            plan = await call.WaitAsync(ModelPlacementApi.PlanTimeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            return automatic with { Fallback = new PlacementFallback(PlacementFallbackReasons.TimedOut, strategyId, plugin, $"more than {ModelPlacementApi.PlanTimeout.TotalSeconds:0} s") };
        }
        catch (PluginWorkRefusedException ex)
        {
            return automatic with { Fallback = new PlacementFallback(PlacementFallbackReasons.Unlicensed, strategyId, plugin, Clip(ex.Message)) };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The placement strategy {Strategy} of {Plugin} failed for {Model}", strategyId, registration.PluginId, LogText.OneLine(key));
            return automatic with { Fallback = new PlacementFallback(PlacementFallbackReasons.Failed, strategyId, plugin, Clip($"{ex.GetType().Name}: {ex.Message}")) };
        }
        var errors = PlacementPlanValidator.Validate(plan, request);
        if (errors.Count > 0)
            return automatic with { Fallback = new PlacementFallback(PlacementFallbackReasons.Invalid, strategyId, plugin, Clip(string.Join(" ", errors.Take(3)))) };
        var byId = probed.ToDictionary(d => d.StableId, StringComparer.Ordinal);
        var instances = plan!.Instances.Select((instance, index) => new ResolvedInstance(ModelInstances.IdAt(index), Resolve(instance.Target, byId, own), instance.Weight)).ToList();
        return new ResolvedPlacement
        {
            Instances = instances, StrategyId = strategyId, StrategyName = SafeName(registration), PluginId = registration.PluginId, PluginName = plugin,
            PinNotice = notice, Note = plan.Note is { Length: > 0 } note ? Clip(note) : null, Router = registration.Strategy as IInstanceRouter,
            StatusProvider = registration.Strategy as IPlacementStatusProvider, Observer = registration.Strategy as IInstanceLifecycleObserver, Settings = own.PlacementSettings ?? new Dictionary<string, string>(StringComparer.Ordinal),
        };
    }

    /// <summary>The model's pin against the probed devices: the target and, when the pin cannot be used, the notice.</summary>
    internal static (InstanceTarget Target, DevicePinNotice? Notice) ResolvePin(ModelRuntimeOverride own, IReadOnlyList<GpuDevice> devices, IReadOnlyList<DeviceBudget> budgets,
        ChatSettings settings)
    {
        if (own.Device == ModelDevicePins.Cpu) return (InstanceTarget.Cpu(pinned: true), null);
        if (ModelDevicePins.DeviceIdOf(own.Device) is not { } id) return (InstanceTarget.Automatic, null);
        var name = own.DeviceName ?? id;
        if (settings.GpuAcceleration == GpuAccelerationModes.Off)
            return (InstanceTarget.Automatic, new DevicePinNotice(GpuFallbackReasons.Off, name, id, $"GPU acceleration is off; '{name}' is not used."));
        var device = DeviceIdentity.Find(devices, id, own.DeviceName);
        if (device is null)
            return (InstanceTarget.Automatic, new DevicePinNotice(GpuFallbackReasons.DeviceMissing, name, id,
                devices.Count == 0 ? $"The pinned GPU '{name}' was not found: no GPU was detected." : $"The pinned GPU '{name}' was not found (detected: {string.Join(", ", devices.Select(d => d.Name))})."));
        var budget = budgets.FirstOrDefault(b => b.Device.StableId == device.StableId);
        if (!device.Supported || budget is { Usable: false })
            return (InstanceTarget.Automatic, new DevicePinNotice(budget?.Reason ?? (device.Supported ? GpuFallbackReasons.DeviceInitFailed : GpuFallbackReasons.NoDevice),
                device.Name, id, $"The pinned GPU '{device.Name}' cannot be used" + (budget?.Note is { } note ? $": {note}" : ".") + " Automatic placement is used."));
        return (InstanceTarget.OnDevice(device, pinned: true), null);
    }

    private static InstanceTarget Resolve(PlacementTarget target, Dictionary<string, GpuDevice> devices, ModelRuntimeOverride own) => target.Kind switch
    {
        PlacementKinds.Cpu => InstanceTarget.Cpu(own.Device == ModelDevicePins.Cpu),
        PlacementKinds.Device => InstanceTarget.OnDevice(devices[target.DeviceId!], ModelDevicePins.DeviceIdOf(own.Device) == target.DeviceId),
        PlacementKinds.Split => Split(target, devices),
        _ => InstanceTarget.Automatic,
    };

    private static InstanceTarget Split(PlacementTarget target, Dictionary<string, GpuDevice> devices)
    {
        var sum = target.Shares.Sum(s => s.Ratio);
        return new InstanceTarget
        {
            Kind = PlacementKinds.Split, Main = devices[target.MainDeviceId!],
            Shares = target.Shares.Select(s => new SplitShare(devices[s.DeviceId], s.Ratio / sum)).ToList(),
        };
    }

    private static PlacementRequest Request(PlacementInput input, ModelRuntimeOverride own, IReadOnlyList<GpuDevice> devices)
    {
        var shape = input.Shape ?? new ModelShape(0, 0, 0);
        var pinned = own.Device == ModelDevicePins.Cpu ? ModelDevicePins.Cpu
            : ModelDevicePins.DeviceIdOf(own.Device) is { } id ? DeviceIdentity.Find(devices, id, own.DeviceName)?.StableId : null;
        return new PlacementRequest
        {
            Model = new PlacementModel(input.Model.ToString(), input.DisplayName ?? input.Model.Name, shape.WeightBytes, shape.Layers, shape.KeyValueCacheBytes,
                Math.Max(1, input.Slots), input.Settings.ContextLength),
            Devices = input.Devices.Select(b => new PlacementDevice(b.Device.StableId, b.Device.Name, KindOf(b.Device.Kind), b.Device.Vendor is { Length: > 0 } v ? v : null,
                b.Device.MemoryBytes, b.FreeBytes, b.ReservedBytes, b.Usable && b.Device.Supported, b.Note)).ToList(),
            GpuEnabled = input.Settings.GpuAcceleration != GpuAccelerationModes.Off,
            PinnedDeviceId = pinned,
            Settings = own.PlacementSettings ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Current = input.Current,
        };
    }

    internal static string KindOf(GpuDeviceKind kind) => kind switch
    {
        GpuDeviceKind.Discrete => "discrete",
        GpuDeviceKind.Integrated => "integrated",
        GpuDeviceKind.Virtual => "virtual",
        _ => "other",
    };

    /// <summary>The strategy's id (plugin code: guarded).</summary>
    internal static string? SafeId(PlacementStrategyRegistration registration)
    {
        try { return registration.Strategy.Id; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    internal static string SafeName(PlacementStrategyRegistration registration)
    {
        try { return Clip(registration.Strategy.DisplayName); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return SafeId(registration) ?? registration.PluginName; }
    }

    private static string Clip(string? text)
    {
        var line = (text ?? "").ReplaceLineEndings(" ").Trim();
        return line.Length <= 300 ? line : line[..299] + "…";
    }
}
