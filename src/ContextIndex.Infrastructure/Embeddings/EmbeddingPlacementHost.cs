// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>The profile's placement strategy was not used: why (<see cref="PlacementFallbackReasons"/>), which plugin, and the detail (English).</summary>
public sealed record EmbeddingPlacementFallback(string Reason, string StrategyId, string? PluginName, string? Detail)
{
    public string Describe() => new PlacementFallback(Reason, StrategyId, PluginName, Detail).Describe();
}

/// <summary>An embedding placement strategy of an active plugin with what the host knows about the plugin's license.</summary>
public sealed record EmbeddingPlacementRegistration(string PluginId, string PluginName, IEmbeddingPlacementStrategy Strategy, IPluginHost? Host, bool Licensed,
    Func<PluginLicenseStatus?> License);

/// <summary>The embedding placement strategies of the active <c>embedding-placement</c> plugins (empty without plugins).</summary>
public interface IEmbeddingPlacementStrategySource
{
    IReadOnlyList<EmbeddingPlacementRegistration> Strategies { get; }
}

/// <summary>The strategies of the plugin runtime; a revoked, disabled or unloaded plugin disappears at once (its profiles fall back to automatic).</summary>
public sealed class PluginEmbeddingPlacementStrategySource(PluginRuntime plugins) : IEmbeddingPlacementStrategySource
{
    public IReadOnlyList<EmbeddingPlacementRegistration> Strategies =>
        plugins.EmbeddingPlacementStrategies.Select(c => new EmbeddingPlacementRegistration(c.PluginId, c.PluginName, c.Strategy, c.Host, plugins.RequiresLicense(c.PluginId),
            () => plugins.LicenseStatus(c.PluginId))).ToList();
}

/// <summary>
/// Applies a profile's embedding placement strategy to the core plan: the strategy (a plugin's) is called with a time limit and an exception
/// guard, its plan is validated, and its devices become the plan's GPU and replicas. Whenever the strategy is missing, unlicensed, slow, throws
/// or returns an invalid plan, the core plan is used and <see cref="EmbeddingDevicePlan.StrategyFallback"/> says why. Never throws (except for
/// cancellation). Licence gating follows the plugin licensing: a plugin that registered a license check and reports an unusable license is
/// never called.
/// </summary>
public sealed class EmbeddingPlacementHost(IEmbeddingPlacementStrategySource? source, ILogger<EmbeddingPlacementHost> logger, TimeProvider? time = null)
{
    public const string CoreStrategyId = AutomaticPlacementStrategy.StrategyId;

    /// <summary>The strategies of active plugins (empty without plugins).</summary>
    public IReadOnlyList<EmbeddingPlacementRegistration> Available
    {
        get
        {
            try { return source?.Strategies ?? []; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Listing the embedding placement strategies failed"); return []; }
        }
    }

    public async Task<EmbeddingDevicePlan> ApplyAsync(EmbeddingDevicePlan core, EmbeddingProfile profile, EmbeddingHardwareEnvironment environment,
        EmbeddingHardwareSettings settings, EmbeddingVectorGuard? guard, IReadOnlyList<EmbeddingPlacementSpeed> speeds, CancellationToken cancellationToken)
    {
        if (!settings.Placement.TryGetValue(profile.Id, out var own) || own.Strategy == CoreStrategyId) return core;
        var strategyId = own.Strategy;
        EmbeddingDevicePlan Fallback(string reason, string? plugin, string? detail) =>
            core with { StrategyFallback = new EmbeddingPlacementFallback(reason, strategyId, plugin, detail) };
        var registration = Available.FirstOrDefault(r => SafeId(r) == strategyId);
        if (registration is null) return Fallback(PlacementFallbackReasons.Unavailable, null, "not installed, disabled or not approved");
        PluginLicenseStatus? license = null;
        try { license = registration.License(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the license status of {Plugin} failed", registration.PluginId); }
        if (registration.Licensed && license is { IsUsable: false }) return Fallback(PlacementFallbackReasons.Unlicensed, registration.PluginName, license.State);

        var request = Request(profile, environment, settings, own, guard, speeds);
        PlacementPlan? plan;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(EmbeddingPlacementApi.PlanTimeout);
            var call = Task.Run(() => registration.Strategy.PlanAsync(request, new PlacementContext(license, registration.Host, time ?? TimeProvider.System), timeout.Token),
                CancellationToken.None);
            plan = await call.WaitAsync(EmbeddingPlacementApi.PlanTimeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            return Fallback(PlacementFallbackReasons.TimedOut, registration.PluginName, $"more than {EmbeddingPlacementApi.PlanTimeout.TotalSeconds:0} s");
        }
        catch (PluginWorkRefusedException ex)
        {
            return Fallback(PlacementFallbackReasons.Unlicensed, registration.PluginName, Clip(ex.Message));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The embedding placement strategy {Strategy} of {Plugin} failed for {Profile}", strategyId, registration.PluginId, profile.Id);
            return Fallback(PlacementFallbackReasons.Failed, registration.PluginName, Clip($"{ex.GetType().Name}: {ex.Message}"));
        }
        var errors = EmbeddingPlacementPlanValidator.Validate(plan, request);
        if (errors.Count > 0) return Fallback(PlacementFallbackReasons.Invalid, registration.PluginName, Clip(string.Join(" ", errors.Take(3))));
        var targets = plan!.Instances.Select(i => i.Target).ToList();
        if (targets[0].Kind == PlacementKinds.Automatic) return core with { Strategy = strategyId };
        var bytes = EmbeddingHardwareResolver.TraitsOf(profile.Model)?.Bytes ?? 0;
        if (targets[0].Kind == PlacementKinds.Cpu)
            return core with { Strategy = strategyId, Gpu = null, Replicas = [], Reason = EmbeddingHardwareReasons.ChosenCpu, Sessions = EmbeddingSessionPolicy.DefaultSessions };
        var gpus = targets.Select(t => environment.Gpus.First(g => g.StableId == t.DeviceId)).ToList();
        var sessions = gpus.Select(g => EmbeddingSessionPolicy.Sessions(g, bytes, settings.SessionsPerGpu)).ToList();
        return core with
        {
            Strategy = strategyId, Gpu = gpus[0], Sessions = sessions[0], Reason = null,
            Replicas = gpus.Skip(1).Select((g, i) => new EmbeddingReplicaPlan(g, sessions[i + 1])).ToList(),
            GpuMemoryBytes = EmbeddingHardwareResolver.GpuMemoryNeeded(bytes, sessions[0]),
        };
    }

    /// <summary>The request a strategy gets (also for tests and the SDK documentation).</summary>
    internal static EmbeddingPlacementRequest Request(EmbeddingProfile profile, EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings,
        EmbeddingPlacementSetting own, EmbeddingVectorGuard? guard, IReadOnlyList<EmbeddingPlacementSpeed> speeds)
    {
        var catalog = ModelCatalog.Find(profile.Model);
        var bytes = catalog?.TotalBytes ?? 0;
        var space = guard?.Space(profile.ModelKey);
        var threshold = settings.Threshold;
        EmbeddingDeviceConsistency Consistency(string device)
        {
            if (space is null || space.ReferenceDevice == device) return new EmbeddingDeviceConsistency(device == EmbeddingDevices.Cpu ? "cpu" : EmbeddingDevices.StableIdOf(device)!,
                space is null ? null : 1, space is null ? null : true);
            var cosine = guard!.Compare(profile.Model, device, space.ReferenceDevice);
            return new EmbeddingDeviceConsistency(device == EmbeddingDevices.Cpu ? "cpu" : EmbeddingDevices.StableIdOf(device)!, cosine?.Min, cosine is null ? null : cosine.Value.Min >= threshold);
        }
        var pin = settings.For(profile.Id);
        return new EmbeddingPlacementRequest
        {
            Model = new EmbeddingPlacementModel(profile.Model, catalog?.DisplayName ?? profile.Model, catalog?.Precision ?? EmbeddingPrecisions.Fp32, bytes, profile.Dimensions,
                profile.MaxInputTokens, profile.ModelKey),
            Devices = environment.Gpus.Select(g => new PlacementDevice(g.StableId, g.Name, KindOf(g.Kind), Vendor(g.VendorId), g.UsableMemoryBytes,
                g.UsableMemoryBytes, 0, environment.GpuSelectable && !(catalog?.PreferGpu == true && g.ResetRisk))).ToList(),
            GpuEnabled = environment.GpuSelectable,
            PinnedDeviceId = pin == EmbeddingDeviceChoices.Cpu ? "cpu" : EmbeddingDeviceChoices.DeviceIdOf(pin),
            SessionsPerDevice = settings.SessionsPerGpu ?? EmbeddingSessionPolicy.DefaultSessions,
            Settings = own.Settings,
            Speeds = speeds,
            Consistency = [Consistency(EmbeddingDevices.Cpu), .. environment.Gpus.Select(g => Consistency(EmbeddingDevices.Of(g)))],
        };
    }

    private static string KindOf(GpuDeviceKind kind) => kind switch
    {
        GpuDeviceKind.Discrete => "discrete",
        GpuDeviceKind.Integrated => "integrated",
        GpuDeviceKind.Virtual => "virtual",
        _ => "other",
    };

    private static string? Vendor(uint vendorId) => vendorId switch
    {
        0x10DE => "NVIDIA",
        0x1002 or 0x1022 => "AMD",
        0x8086 => "Intel",
        0x106B => "Apple",
        _ => null,
    };

    internal static string? SafeId(EmbeddingPlacementRegistration registration)
    {
        try { return registration.Strategy.Id; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    internal static string SafeName(EmbeddingPlacementRegistration registration)
    {
        try { return Clip(registration.Strategy.DisplayName); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return SafeId(registration) ?? registration.PluginName; }
    }

    internal static IReadOnlyList<PlacementSettingField> SafeSchema(EmbeddingPlacementRegistration registration)
    {
        try { return registration.Strategy.SettingsSchema ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    private static string Clip(string? text)
    {
        var line = (text ?? "").ReplaceLineEndings(" ").Trim();
        return line.Length <= 300 ? line : line[..299] + "…";
    }
}
