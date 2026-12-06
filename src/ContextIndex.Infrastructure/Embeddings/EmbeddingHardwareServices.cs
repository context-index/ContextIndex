// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Where the local embedding models run: the provider asks for a profile's placement before it loads the model.</summary>
public interface IEmbeddingDevicePlanner
{
    /// <summary>Changes whenever a choice or the detected hardware changes: a loaded model whose placement differs is then reloaded.</summary>
    long Version { get; }

    ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken);

    /// <summary>The provider loaded the profile's model (where it runs and, for a fallback, why): audit and usage statistics.</summary>
    void Loaded(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution)
    {
    }

    /// <summary>Background decision for a loaded profile. A switch publishes a newly loaded placement.</summary>
    void CalibrationChanged(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution, bool switched) =>
        Loaded(profile, plan, execution);

    /// <summary>A passage call of the profile's model finished (throughput measured here: the expected indexing speed).</summary>
    void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample)
    {
    }

    /// <summary>
    /// The placement a GPU plan loads with right now (called by the provider under its load lock, so it must be quick and must not call back):
    /// the plan, or the CPU with <see cref="EmbeddingHardwareReasons.GpuChatMemory"/> when the chat models on that GPU need its memory.
    /// </summary>
    EmbeddingDevicePlan Admit(EmbeddingProfile profile, EmbeddingDevicePlan plan) => plan;

    /// <summary>The vector-space guard (null: none, e.g. tools without a management database; every device then embeds).</summary>
    EmbeddingVectorGuard? Guard => null;

    /// <summary>Where vectors embedded on a fallback device are remembered (policy <see cref="EmbeddingFallbackPolicies.ContinueAndMark"/>).</summary>
    EmbeddingVectorMarks? Marks => null;

    /// <summary>The devices that can run a model now: the CPU and the usable GPUs (<see cref="EmbeddingDevices"/>).</summary>
    IReadOnlyCollection<string> AvailableDevices() => [EmbeddingDevices.Cpu];

    /// <summary>A usable GPU by its device id (<c>gpu:&lt;stable id&gt;</c>), else null.</summary>
    EmbeddingGpu? FindGpu(string device) => null;

    /// <summary>The administrators' sessions per GPU (null: automatic).</summary>
    int? SessionsPerGpu => null;

    /// <summary>The consistency threshold that applies.</summary>
    double ConsistencyThreshold => EmbeddingConsistency.DefaultThreshold;

    /// <summary>The guard decided about a profile's passages on a device (audit, notification, usage statistics, the switch of a vector space).</summary>
    void GuardDecided(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingGuardVerdict verdict, EmbeddingGuardState state)
    {
    }
}

/// <summary>The hardware choices in <c>ci_settings</c> (key <c>embedding-hardware</c>), cached; one write at a time.</summary>
public sealed class EmbeddingHardwareStore(IServiceScopeFactory scopeFactory)
{
    public const string Key = "embedding-hardware";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private EmbeddingHardwareSettings? cached;
    private long version;

    /// <summary>Incremented by every save.</summary>
    public long Version => Interlocked.Read(ref version);

    /// <summary>The cached choices (the defaults before the first read).</summary>
    public EmbeddingHardwareSettings Current => cached ?? new EmbeddingHardwareSettings();

    public async Task<EmbeddingHardwareSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } current) return current;
        var before = Version;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var read = Read((await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken))?.Value);
        // A read that raced with a save does not cache the older value.
        if (Version == before) cached = read;
        return read;
    }

    /// <summary>Changes the stored choices atomically (<paramref name="change"/> receives the stored value and may throw to refuse).</summary>
    public async Task<(EmbeddingHardwareSettings Previous, EmbeddingHardwareSettings Saved)> UpdateAsync(
        Func<EmbeddingHardwareSettings, EmbeddingHardwareSettings> change, string actor, CancellationToken cancellationToken = default)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            var previous = Read(row?.Value);
            var saved = change(previous);
            var json = JsonSerializer.Serialize(saved, Json);
            if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
            else
            {
                row.Value = json;
                row.UpdatedAt = DateTimeOffset.UtcNow;
                row.UpdatedBy = actor;
            }
            await db.SaveChangesAsync(cancellationToken);
            cached = saved;
            Interlocked.Increment(ref version);
            return (previous, saved);
        }
        finally
        {
            writeGate.Release();
        }
    }

    internal static EmbeddingHardwareSettings Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new EmbeddingHardwareSettings();
        try
        {
            var read = JsonSerializer.Deserialize<EmbeddingHardwareSettings>(json, Json) ?? new EmbeddingHardwareSettings();
            // Values edited by hand that are not valid fall back to the default (automatic), never to an exception at load time.
            return read with
            {
                Default = EmbeddingDeviceChoices.IsValid(read.Default) ? read.Default : EmbeddingDeviceChoices.Auto,
                IdleUnloadMinutes = read.IdleUnloadMinutes is { } minutes && !EmbeddingIdlePolicy.IsValid(minutes) ? null : read.IdleUnloadMinutes,
                FallbackPolicy = EmbeddingFallbackPolicies.IsValid(read.FallbackPolicy) ? read.FallbackPolicy : null,
                ConsistencyThreshold = read.ConsistencyThreshold is { } threshold && EmbeddingConsistency.IsValidThreshold(threshold) ? threshold : null,
                SessionsPerGpu = EmbeddingSessionPolicy.IsValid(read.SessionsPerGpu) ? read.SessionsPerGpu : null,
                SpotCheckHours = EmbeddingVectorChecks.IsValidSpotCheckHours(read.SpotCheckHours) ? read.SpotCheckHours : null,
                DeviceGoneDays = EmbeddingVectorChecks.IsValidDeviceGoneDays(read.DeviceGoneDays) ? read.DeviceGoneDays : null,
                Placement = (read.Placement ?? new Dictionary<string, EmbeddingPlacementSetting>())
                    .Where(p => p.Value is { Strategy.Length: > 0 } && ModelPlacementApi.IsValidStrategyId(p.Value.Strategy))
                    .ToDictionary(p => p.Key, p => p.Value with { Settings = p.Value.Settings ?? new Dictionary<string, string>(StringComparer.Ordinal) }, StringComparer.Ordinal),
                Profiles = (read.Profiles ?? new Dictionary<string, EmbeddingDeviceSetting>())
                    .Where(p => EmbeddingDeviceChoices.IsValid(p.Value?.Device))
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
            };
        }
        catch (JsonException)
        {
            return new EmbeddingHardwareSettings();
        }
    }
}

/// <summary>
/// The native side of the GPU detection (replaced in tests): whether this build and system can embed on a GPU, with which execution provider,
/// the DXGI adapters (DirectML) and the DirectML library.
/// </summary>
public interface IEmbeddingGpuDetector
{
    /// <summary>Null when this process can embed on a GPU; otherwise why not (<see cref="EmbeddingHardwareReasons.IsPlatform"/>).</summary>
    string? GpuUnsupported();

    /// <summary>The DXGI adapters (DirectML).</summary>
    IReadOnlyList<DxgiAdapter> Adapters();

    /// <summary>The execution provider of this platform's GPUs: DirectML (one device per DXGI adapter) or CoreML (one device for the Mac).</summary>
    EmbeddingGpuBackend Backend => EmbeddingGpuBackend.DirectML;

    /// <summary>The DirectML library used or to be used (Windows builds with DirectML), else null.</summary>
    DirectMlLibrary? DirectMl() => null;

    /// <summary>
    /// Linux: the environment (native, WSL 2, container) and the NVIDIA GPUs of the driver (NVML, <c>/proc/driver/nvidia</c>, nvidia-smi), found
    /// without Vulkan; null elsewhere. Bounded in time and never throws.
    /// </summary>
    LinuxGpuReport? LinuxGpus() => null;
}

/// <summary>
/// This process: the ONNX Runtime build's providers, DXGI, CoreML on Apple Silicon, and the DirectML library (the one of Windows, or the
/// redistributable installed into the data directory, which is loaded here before any DirectML session exists).
/// </summary>
public sealed class SystemEmbeddingGpuDetector : IEmbeddingGpuDetector
{
    private readonly string? installed;

    public SystemEmbeddingGpuDetector(IDataPaths? paths = null, ILogger<SystemEmbeddingGpuDetector>? logger = null)
    {
        if (paths is null || !OperatingSystem.IsWindows()) return;
        DirectMlRedistributable.ApplyPendingRemoval(paths.DataDirectory, logger);
        installed = DirectMlRedistributable.InstalledDll(paths.DataDirectory);
        DirectMlRuntime.InstalledPath = installed;
        if (installed is not null && EmbeddingGpuSupport.DirectMlProvider && !DirectMlRuntime.TryLoadInstalled(installed, out var error))
            logger?.LogWarning("The DirectML redistributable in {Path} is not used: {Reason}", installed, error);
    }

    public string? GpuUnsupported() => EmbeddingGpuSupport.Evaluate(EmbeddingGpuSupport.Current(Installed)).Unsupported;

    public IReadOnlyList<DxgiAdapter> Adapters() => OperatingSystem.IsWindows() ? DxgiAdapters.Enumerate() : [];

    public EmbeddingGpuBackend Backend => OperatingSystem.IsMacOS() ? EmbeddingGpuBackend.CoreML
        : OperatingSystem.IsLinux() ? EmbeddingGpuBackend.WebGPU : EmbeddingGpuBackend.DirectML;

    public DirectMlLibrary? DirectMl() => OperatingSystem.IsWindows() && EmbeddingGpuSupport.DirectMlProvider ? DirectMlRuntime.Current(Installed) : null;

    public LinuxGpuReport? LinuxGpus() => OperatingSystem.IsLinux() ? LinuxGpuEnvironment.Current() : null;

    /// <summary>The installed redistributable (also one installed after this process started).</summary>
    private string? Installed => DirectMlRuntime.InstalledPath ?? installed;
}

/// <summary>
/// Detects what this build and machine offer for GPU embeddings: DirectML (Windows; the DXGI adapters matched to the chat runtime's Vulkan
/// devices when the Vulkan probe is registered, and a recent enough DirectML library) or CoreML (macOS on Apple Silicon). Detected once;
/// <c>refresh</c> detects again.
/// </summary>
public sealed class EmbeddingHardwareProbe(ContextIndexOptions options, IServiceProvider services, ILogger<EmbeddingHardwareProbe> logger,
    IEmbeddingGpuDetector detector)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private EmbeddingHardwareEnvironment? last;
    // The acceleration packs' state the last detection was made with (Extensions.ExecutionProviderHost.StateKey).
    private string? lastPacks;
    private long version;

    /// <summary>Incremented when a detection finds other GPUs than before.</summary>
    public long Version => Interlocked.Read(ref version);

    /// <summary>The last detection, or null before the first.</summary>
    public EmbeddingHardwareEnvironment? Last => last;

    /// <summary>
    /// The detection is kept for the life of the process; it is made again when the acceleration packs changed since (a plugin that became
    /// active after the first detection, an install, another selection): the GPUs only a pack can use (a CUDA-only machine has no Vulkan GPU)
    /// are known only with the packs.
    /// </summary>
    private bool Current => last is not null && (services.GetService<Extensions.ExecutionProviderHost>() is not { } packs || packs.StateKey == lastPacks);

    public async Task<EmbeddingHardwareEnvironment> GetAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        if (!refresh && Current) return last!;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!refresh && Current) return last!;
            var packState = services.GetService<Extensions.ExecutionProviderHost>()?.StateKey;
            string? nvidiaReason = null;
            IReadOnlyList<GpuDevice> vulkan = [];
            var unsupported = detector.GpuUnsupported();
            IReadOnlyList<EmbeddingGpu> gpus = [];
            // The machine's GPUs are detected whatever this build or operating system can do with them (the Hardware tab lists them with the
            // reason they are not used): the DXGI adapters on Windows, matched to the chat runtime's Vulkan devices, else those devices.
            if (services.GetService<IGpuProbe>() is { } probe)
            {
                try
                {
                    var detection = await probe.ProbeAsync(refresh, cancellationToken);
                    vulkan = detection.Devices;
                    nvidiaReason = detection.NvidiaVulkanReason;
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { vulkan = []; }
            }
            // Linux: the NVIDIA GPUs of the driver (NVML, /proc/driver/nvidia) are known without Vulkan: merged into the lists below by PCI address.
            LinuxGpuReport? linux = null;
            try { linux = await Task.Run(detector.LinuxGpus, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { logger.LogDebug(ex, "Reading the Linux GPU environment failed"); }
            IReadOnlyList<DxgiAdapter> adapters = detector.Backend == EmbeddingGpuBackend.DirectML ? await Task.Run(detector.Adapters, cancellationToken) : [];
            var system = adapters.Any(a => !a.Software) ? EmbeddingHardwareResolver.Match(adapters, vulkan) : EmbeddingHardwareResolver.FromVulkan(vulkan);
            if (detector.Backend == EmbeddingGpuBackend.CoreML)
            {
                if (unsupported is null) gpus = [EmbeddingGpu.CoreMl];
            }
            else if (detector.Backend == EmbeddingGpuBackend.WebGPU && unsupported is null)
            {
                gpus = WebGpuRuntime.Detect(services.GetService<IGpuProbe>() is null ? null : system, out var detail);
                if (detail is not null) logger.LogInformation("WebGPU discovery: {Reason}", detail);
                // The GPUs an acceleration pack serves although WebGPU does not: also those the Vulkan probe cannot list at all (CUDA-only
                // machines: Docker with the driver capabilities compute,utility, notebooks), which the host knows from the DRM cards and nvidia-smi.
                var packGpus = services.GetService<Extensions.ExecutionProviderHost>()?.PackOnlyGpus(system);
                if (packGpus is { Count: > 0 })
                    gpus = [.. gpus, .. packGpus.Where(g => !gpus.Any(core => core.StableId == g.StableId))];
                if (gpus.Count == 0) unsupported = EmbeddingHardwareReasons.NoWebGpu;
            }
            // With a DirectML that is too old the GPUs are still listed (disabled, with the reason).
            else if (unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated)
            {
                gpus = EmbeddingHardwareResolver.Match(adapters, vulkan);
            }
            // No built-in GPU provider available (e.g. a Windows build without DirectML): the GPUs an acceleration pack can use (CUDA, MIGraphX,
            // OpenVINO; extension point execution-providers) become embedding GPUs of that pack.
            else if (unsupported is EmbeddingHardwareReasons.UnsupportedOs or EmbeddingHardwareReasons.NoDirectMl
                     && services.GetService<Extensions.ExecutionProviderHost>() is { } packs && packs.PackOnlyGpus(system) is { Count: > 0 } packGpus)
            {
                gpus = packGpus;
                unsupported = null;
            }
            var detected = Environment(options.Embeddings, unsupported, gpus, detector.DirectMl(),
                unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated
                    ? gpus.FirstOrDefault()?.Backend == EmbeddingGpuBackend.ExecutionProvider ? EmbeddingGpuBackend.ExecutionProvider : detector.Backend
                    : null, system) with
            {
                NvidiaVulkanReason = nvidiaReason,
                HasVulkanAdapter = vulkan.Any(d => d.Backend == GpuBackends.Vulkan && d.Supported && d.Kind != GpuDeviceKind.Cpu)
                    || gpus.Any(g => g.Backend == EmbeddingGpuBackend.WebGPU),
                GpuEnvironment = linux?.Environment,
            };
            detected = detected with
            {
                Gpus = EmbeddingHardwareResolver.MergeNvidiaDriver(detected.Gpus, vulkan, linux, addMissing: false),
                SystemGpus = EmbeddingHardwareResolver.MergeNvidiaDriver(detected.SystemGpus, vulkan, linux, addMissing: true),
            };
            var changed = last is not null && (!last.Gpus.SequenceEqual(detected.Gpus) || last.GpuUnsupported != detected.GpuUnsupported);
            if (last is null || changed || !last.SystemGpus.SequenceEqual(detected.SystemGpus))
            {
                if (changed) Interlocked.Increment(ref version);
                var library = detected.DirectMl is { } dml ? $"; DirectML {dml.Version ?? dml.FileVersion ?? "missing"} ({dml.Source})" : "";
                logger.LogInformation("Embedding hardware: {Gpus}", (detected.GpuUnsupported is { } reason
                    ? "CPU only (" + EmbeddingHardwareReasons.Describe(reason) + ")" + (detected.SystemGpus.Count == 0 ? ""
                        : "; GPUs not used for embeddings: " + string.Join("; ", detected.SystemGpus.Select(g => g.Name)))
                    : detected.Gpus.Count == 0 ? "no GPU adapter"
                    : string.Join("; ", detected.Gpus.Select(g => g.Backend == EmbeddingGpuBackend.CoreML
                        ? $"CoreML: {g.Name} (not verified on real hardware yet)"
                        : $"{g.Backend} adapter {g.AdapterIndex}: {g.Name} ({g.StableId})"))) + library);
            }
            last = detected;
            lastPacks = packState;
            return detected;
        }
        finally
        {
            gate.Release();
        }
    }

    internal static EmbeddingHardwareEnvironment Environment(EmbeddingOptions configured, string? unsupported, IReadOnlyList<EmbeddingGpu> gpus,
        DirectMlLibrary? directMl = null, EmbeddingGpuBackend? backend = null, IReadOnlyList<EmbeddingGpu>? system = null) => new()
    {
        GpuUnsupported = unsupported, Gpus = unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated ? gpus : [], DirectMl = directMl,
        SystemGpus = (unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated) && gpus.Count > 0 ? gpus : system ?? gpus,
        Backend = backend ?? gpus.FirstOrDefault()?.Backend ?? (unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated ? EmbeddingGpuBackend.DirectML : null),
        Configured = configured.Acceleration, ConfiguredAdapter = configured.DeviceId, CpuThreads = OnnxEmbeddingProvider.DefaultParallelism,
    };

    /// <summary>Null when this process can embed on a GPU (DirectML on Windows, CoreML on Apple Silicon); otherwise why not.</summary>
    public static string? GpuUnsupported() => EmbeddingGpuSupport.Evaluate(EmbeddingGpuSupport.Current(DirectMlRuntime.InstalledPath)).Unsupported;

    /// <summary>True when the loaded ONNX Runtime contains the DirectML execution provider (a Windows build; the default there).</summary>
    public static bool DirectMlBuild => EmbeddingGpuSupport.DirectMlProvider;
}

/// <summary>
/// Plans from the administrators' choices (<see cref="EmbeddingHardwareStore"/>) and the detected hardware; audits a model that could not
/// use the GPU it was given (<c>embedding-hardware.fell-back</c>) and remembers where each profile's model runs (usage statistics). At load
/// time a GPU plan gives way to the chat models loaded on that GPU (<see cref="EmbeddingGpuArbitration"/>, unless
/// <c>ContextIndex:Embeddings:ShareGpuWithChat</c> is false). Automatic keeps the device that made a profile's vector space when another
/// device's vectors are known to differ (<see cref="EmbeddingVectorGuard"/>); a profile's <c>embedding-placement</c> plugin strategy is applied
/// last (<see cref="EmbeddingPlacementHost"/>). The guard's decisions are audited (<c>embedding-hardware.vector-fallback</c>, …), notified and
/// counted for the usage statistics; the policy <see cref="EmbeddingFallbackPolicies.SwitchSpace"/> switches the profile's vector space here.
/// </summary>
public sealed class EmbeddingDevicePlanner(EmbeddingHardwareStore store, EmbeddingHardwareProbe probe, IServiceScopeFactory scopes, ILogger<EmbeddingDevicePlanner> logger,
    EmbeddingSpeedRecorder? speeds = null, ContextIndexOptions? options = null, IServiceProvider? services = null)
    : IEmbeddingDevicePlanner
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, EmbeddingExecution> executions = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> auditedFallbacks = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim initializeGate = new(1, 1);

    // The NPU support's version changes when a provider is installed, a model is prepared or the NPU options change: loaded models are planned again.
    // So does the acceleration packs' (an installed vendor runtime, another provider chosen for a GPU).
    public long Version => store.Version * 1_000_000 + probe.Version + (Npu.NpuModelPreparationService.Shared?.Version ?? 0) * 1_000_000_000_000
                           + (services?.GetService<Extensions.ExecutionProviderHost>()?.Version ?? 0) * 1_000;

    /// <summary>Where each profile's model ran when it was last loaded in this process.</summary>
    public IReadOnlyDictionary<string, EmbeddingExecution> Executions => executions;

    public EmbeddingVectorGuard? Guard => services?.GetService<EmbeddingVectorGuard>();

    public EmbeddingVectorMarks? Marks => services?.GetService<EmbeddingVectorMarks>();

    public int? SessionsPerGpu => store.Current.SessionsPerGpu;

    public double ConsistencyThreshold => store.Current.Threshold;

    public IReadOnlyCollection<string> AvailableDevices() =>
        [.. (probe.Last is { GpuSelectable: true } environment ? [EmbeddingDevices.Cpu, .. environment.Gpus.Select(EmbeddingDevices.Of)] : new[] { EmbeddingDevices.Cpu }),
            .. RegisteredNpus().Select(EmbeddingDevices.Of)];

    public EmbeddingGpu? FindGpu(string device) =>
        (probe.Last is { GpuSelectable: true } environment ? environment.Gpus.FirstOrDefault(g => EmbeddingDevices.Of(g) == device) : null)
        ?? RegisteredNpus().FirstOrDefault(g => EmbeddingDevices.Of(g) == device);

    /// <summary>The NPUs registered in this process, as embedding devices (none before the NPU support registered a provider).</summary>
    private static IEnumerable<EmbeddingGpu> RegisteredNpus() =>
        Npu.NpuExecutionProviders.Shared?.Current is { Registered: true } npu ? npu.Devices.Select(Npu.NpuModelPreparationService.GpuOf) : [];

    public async ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken)
    {
        var environment = await probe.GetAsync(false, cancellationToken);
        var settings = await store.GetAsync(cancellationToken);
        await EnsureVectorSpacesAsync(environment, settings, cancellationToken);
        var plan = Plan(environment, settings, profile);
        if (services?.GetService<EmbeddingPlacementHost>() is { } placement && settings.Placement.ContainsKey(profile.Id))
        {
            plan = await placement.ApplyAsync(plan, profile, environment, settings, Guard, await SpeedsAsync(profile, cancellationToken), cancellationToken);
            if (plan.StrategyFallback is { } fallback) AuditPlacementFallback(profile, fallback);
            else auditedFallbacks.TryRemove(profile.Id, out _);
        }
        return plan;
    }

    /// <summary>
    /// The core plan of a profile: the administrators' choice resolved against the hardware, and - for automatic - the device that made the
    /// profile's vector space instead of one whose vectors are known to differ (<see cref="EmbeddingHardwareReasons.VectorSpace"/>).
    /// </summary>
    public EmbeddingDevicePlan Plan(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, EmbeddingProfile profile)
    {
        var plan = PlanCore(environment, settings, profile);
        // A GPU an acceleration pack serves: the plan says which provider by which pack ("CUDA by NVIDIA acceleration pack").
        if (plan.Gpu is { } gpu && gpu.Backend is not (EmbeddingGpuBackend.CoreML or EmbeddingGpuBackend.Npu)
            && services?.GetService<Extensions.ExecutionProviderHost>()?.EffectiveProvider(gpu.StableId) is { } effective)
            return plan with { Provider = effective.Provider, ProviderPack = effective.PackName };
        return plan;
    }

    private EmbeddingDevicePlan PlanCore(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, EmbeddingProfile profile)
    {
        var plan = EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
        if (NpuPlan(environment, plan, profile) is { } npu) return npu;
        if (plan.Choice != EmbeddingDeviceChoices.Auto || Guard is not { } guard || guard.AutomaticKeeps(profile, plan.Device) is not { } reference) return plan;
        if (EmbeddingDevices.IsCpu(reference))
            return plan with { Gpu = null, Replicas = [], Reason = EmbeddingHardwareReasons.VectorSpace, Sessions = EmbeddingSessionPolicy.DefaultSessions };
        if (environment.GpuSelectable && environment.Gpus.FirstOrDefault(g => EmbeddingDevices.Of(g) == reference) is { } gpu)
        {
            var pinned = EmbeddingHardwareResolver.Resolve(environment, EmbeddingDeviceChoices.Gpu(gpu), plan.Source, profile.Model, sessionsPerGpu: settings.SessionsPerGpu);
            if (pinned.Gpu is not null) return pinned with { Choice = plan.Choice, Reason = EmbeddingHardwareReasons.VectorSpace };
        }
        return plan;
    }

    /// <summary>
    /// The NPU instead of the core plan, when the NPU option applies to the profile's model and the model is prepared for the NPU here: the
    /// model's own NPU option "on" always (like a chosen device), the general "Use the NPU" when the profile's hardware is automatic and the
    /// vector space does not keep another device (its vectors were made elsewhere and the NPU's are known to differ: re-embedding on the NPU,
    /// the Hardware tab's "Re-embed on", moves it). Never with <c>ContextIndex:Embeddings:Acceleration = Cpu</c>. Null: the core plan applies.
    /// </summary>
    internal EmbeddingDevicePlan? NpuPlan(EmbeddingHardwareEnvironment environment, EmbeddingDevicePlan plan, EmbeddingProfile profile)
    {
        if (environment.Configured == EmbeddingAcceleration.Cpu || Npu.NpuModelPreparationService.Shared is not { } npu) return null;
        var (enabled, source) = Core.Resources.ResourceLimits.Policy.ResolveNpu(Core.Resources.ModelKinds.Embedding, profile.Model);
        if (!enabled) return null;
        var own = source == Core.Resources.ResourceLimitSources.Model;
        if (!own && plan.Choice != EmbeddingDeviceChoices.Auto) return null;
        try
        {
            if (npu.SessionPlan(profile.Model, profile.MaxInputTokens, out _) is not { } session) return null;
            var gpu = Npu.NpuModelPreparationService.GpuOf(session.Device);
            if (!own && Guard?.AutomaticKeeps(profile, EmbeddingDevices.Of(gpu)) is not null) return null;
            return plan with { Gpu = gpu, Replicas = [], Sessions = 1, Reason = null, Detail = null, GpuMemoryBytes = 0 };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The NPU plan of {Model} could not be made", profile.Model);
            return null;
        }
    }

    private async Task<IReadOnlyList<Core.Plugins.EmbeddingPlacementSpeed>> SpeedsAsync(EmbeddingProfile profile, CancellationToken cancellationToken)
    {
        if (speeds is null) return [];
        try
        {
            return (await speeds.MeasurementsAsync(cancellationToken)).Where(m => string.Equals(m.Model, profile.Model, StringComparison.OrdinalIgnoreCase) && m.ChunksPerSecond > 0)
                .Select(m => new Core.Plugins.EmbeddingPlacementSpeed(EmbeddingDevices.StableIdOf(m.Device) ?? EmbeddingDevices.Cpu, m.ChunksPerSecond, true)).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The measured speeds of {Model} are unavailable", profile.Model);
            return [];
        }
    }

    /// <summary>
    /// Records the vector spaces that existed before they were tracked (once): each local profile's space with the device the rules of that
    /// time used - automatic on the CPU except for models made for the GPU, a chosen GPU, the CPU.
    /// </summary>
    private async Task EnsureVectorSpacesAsync(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, CancellationToken cancellationToken)
    {
        if (Guard is not { } guard) return;
        var data = await guard.Store.GetAsync(cancellationToken);
        if (data.Initialized) return;
        await initializeGate.WaitAsync(cancellationToken);
        try
        {
            if (guard.Store.Current.Initialized) return;
            await using var scope = scopes.CreateAsyncScope();
            var profiles = scope.ServiceProvider.GetService<IEmbeddingProfileStore>() is { } profileStore ? await profileStore.ListAsync(cancellationToken) : [];
            var details = new List<string>();
            foreach (var profile in profiles.Where(p => string.Equals(p.Provider, "onnx", StringComparison.OrdinalIgnoreCase)))
            {
                var (device, name) = LegacyDevice(environment, settings, profile);
                guard.Establish(profile, device, name, EmbeddingVectorSpaceOrigins.Inferred);
                details.Add($"{profile.ModelKey}: {EmbeddingVectorSpaceService.Describe(device, name)}");
            }
            guard.Store.Update(current => current with { Initialized = true });
            if (details.Count > 0) await AuditAsync("embedding-hardware.vector-spaces-recorded", "embeddings", string.Join("; ", details), success: true);
        }
        finally
        {
            initializeGate.Release();
        }
    }

    /// <summary>The device a profile embedded on before vector spaces were tracked.</summary>
    internal static (string Device, string? Name) LegacyDevice(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, EmbeddingProfile profile)
    {
        var choice = settings.For(profile.Id) ?? settings.Default;
        if (choice == EmbeddingDeviceChoices.Cpu || environment.Configured == EmbeddingAcceleration.Cpu) return (EmbeddingDevices.Cpu, null);
        if (EmbeddingDeviceChoices.DeviceIdOf(choice) is { } id)
            return (EmbeddingDevices.GpuPrefix + id, environment.Gpus.FirstOrDefault(g => g.StableId == id)?.Name ?? settings.Profiles.GetValueOrDefault(profile.Id)?.DeviceName
                                                     ?? settings.DefaultDeviceName);
        var recommended = ModelCatalog.Find(profile.Model)?.PreferGpu == true;
        if ((recommended || environment.Configured == EmbeddingAcceleration.DirectML) && environment.GpuSelectable && environment.AutomaticGpu is { } gpu)
            return (EmbeddingDevices.Of(gpu), gpu.Name);
        return (EmbeddingDevices.Cpu, null);
    }

    public void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample) => speeds?.Record(sample);

    /// <summary>The chat runtime's reservations on the plan's GPU decide (in-memory snapshot; the chat runtime never waits for an embedding model).</summary>
    public EmbeddingDevicePlan Admit(EmbeddingProfile profile, EmbeddingDevicePlan plan)
    {
        if (plan.Gpu is not { } gpu || options?.Embeddings.ShareGpuWithChat == false) return plan;
        if (services?.GetService<ChatModelRuntime>() is not { } chat) return plan;
        if (chat.GpuReservations().FirstOrDefault(r => string.Equals(r.DeviceId, gpu.StableId, StringComparison.Ordinal)) is not { } reserved) return plan;
        return EmbeddingGpuArbitration.Admit(plan, reserved.Bytes, reserved.Models);
    }

    public void Loaded(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution)
    {
        executions[profile.Id] = execution;
        if (plan.Choice == EmbeddingDeviceChoices.Auto)
            Count(execution.OnGpu ? "embedding.automatic.gpu" : execution.Reason == EmbeddingHardwareReasons.VectorSpace ? "embedding.automatic.vector-space" : "embedding.automatic.cpu");
        if (execution is { OnGpu: true, Backend: EmbeddingGpuBackend.WebGPU }) Count("embedding.webgpu.loaded");
        if (execution.OnGpu) Count(SessionsPerGpu is null ? "embedding.sessions.auto" : "embedding.sessions.manual");
        if (execution is { OnGpu: true, BatchIndependent: false }) Count("embedding.batch-one-text");
        if (execution.Reason is not (EmbeddingHardwareReasons.LoadFailed or EmbeddingHardwareReasons.DeviceLost or EmbeddingHardwareReasons.DeviceMissing
            or EmbeddingHardwareReasons.GpuMemory or EmbeddingHardwareReasons.GpuChatMemory)) return;
        var details = $"{plan.Choice} ({plan.Source.ToString().ToLowerInvariant()}): {EmbeddingHardwareReasons.Describe(execution.Reason)}" +
                      (execution.Detail is { Length: > 0 } detail ? $" ({detail})" : "") + $"; runs on {execution.Status}";
        // The provider loads under its lock: the audit entry is written in the background.
        _ = AuditAsync("embedding-hardware.fell-back", profile.Id, details, success: false);
    }

    public void CalibrationChanged(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution, bool switched)
    {
        if (switched) Loaded(profile, plan, execution);
        else executions[profile.Id] = execution;
        if (execution.Calibration is { State: not "calibrating" } calibration)
        {
            Count(calibration.Cached ? "embedding.calibration.cached" : "embedding.calibration.measured");
            _ = AuditAsync("embedding-hardware.calibrated", profile.Id,
                $"Automatic candidate {calibration.Device} → {execution.Status}; CPU {calibration.CpuTextsPerSecond:G4}, GPU {calibration.GpuTextsPerSecond:G4} texts/s; state={calibration.State}; cached={calibration.Cached}", success: calibration.Complete);
        }
    }

    public void GuardDecided(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingGuardVerdict verdict, EmbeddingGuardState state)
    {
        var cosine = verdict.MinCosine?.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture) ?? "not measured";
        var where = $"{EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName)} (vector space of {EmbeddingVectorSpaceService.Describe(verdict.ReferenceDevice, verdict.ReferenceDeviceName)}, minimum cosine {cosine})";
        var proceeds = verdict.Action is EmbeddingGuardAction.Proceed or EmbeddingGuardAction.UseReference;
        // A re-probe (new driver, runtime, system or machine) and every spot check are audited with their outcome.
        if (verdict.Trigger == EmbeddingVectorCheckTriggers.Reprobe)
        {
            Count("embedding.reprobe." + (verdict.Change ?? "device"));
            _ = AuditAsync("embedding-hardware.reprobed", profile.Id,
                $"{profile.ModelKey} on {where}: {EmbeddingVectorSpaceService.DescribeChange(verdict.Change)} ({verdict.ChangedFrom ?? "?"} → {verdict.ChangedTo ?? "?"}); " +
                (proceeds ? "the vectors match" : $"the vectors differ; policy {verdict.Policy}"), proceeds);
        }
        else if (verdict.Trigger is EmbeddingVectorCheckTriggers.SpotCheck or EmbeddingVectorCheckTriggers.Manual)
        {
            Count(proceeds ? "embedding.spot-check.consistent" : "embedding.spot-check.drifted");
            _ = AuditAsync("embedding-hardware.spot-checked", profile.Id,
                $"{profile.ModelKey} on {where} ({verdict.Trigger}): " + (proceeds ? "the vectors match" : $"the vectors differ; policy {verdict.Policy}"), proceeds);
        }
        if (verdict.Rehomed)
        {
            Count("embedding.rehomed");
            _ = AuditAsync("embedding-hardware.machine-changed", profile.Id,
                $"{profile.ModelKey}: the vectors were made on another machine; {EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName)} here produces the same vectors " +
                $"(minimum cosine {cosine}) and stands in for the original device", true);
        }
        switch (verdict.Action)
        {
            case EmbeddingGuardAction.Proceed when verdict.Reason == EmbeddingGuardReasons.Established:
                _ = AuditAsync("embedding-hardware.vector-space-established", profile.Id, $"{profile.ModelKey}: none → {EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName)}", true);
                return;
            case EmbeddingGuardAction.Proceed when verdict.Reason == EmbeddingGuardReasons.Consistent && verdict.Trigger == EmbeddingVectorCheckTriggers.Load:
                Count("embedding.fallback.consistent");
                return;
            case EmbeddingGuardAction.Proceed or EmbeddingGuardAction.UseReference:
                return;
        }
        Count("embedding.fallback." + (verdict.Policy ?? EmbeddingFallbackPolicies.Pause));
        var action = verdict.Action switch
        {
            EmbeddingGuardAction.Pause => "passages paused until the vector space's device is back",
            EmbeddingGuardAction.ProceedAndMark => "passages embedded and marked for re-embedding on the vector space's device",
            _ => "switching the vector space to this device (everything is embedded again)",
        };
        _ = AuditAsync("embedding-hardware.vector-fallback", profile.Id,
            $"{profile.ModelKey} on {where}: vectors {verdict.Reason}" + (verdict.Change is { } change ? $" ({EmbeddingVectorSpaceService.DescribeChange(change)})" : "") +
            $"; policy {verdict.Policy}: {action}", success: false);
        // A drift (the device's own vectors changed) is notified whatever the policy; a fallback when passages wait.
        if (verdict.Reason == EmbeddingGuardReasons.Drifted || verdict.Trigger is EmbeddingVectorCheckTriggers.SpotCheck or EmbeddingVectorCheckTriggers.Manual)
            _ = NotifyDriftedAsync(profile, verdict, state);
        else if (verdict.Action is EmbeddingGuardAction.Pause or EmbeddingGuardAction.SwitchSpace) _ = NotifyPausedAsync(profile, where);
        if (verdict.DecisionRaised is { } kind && Guard?.Space(profile.ModelKey) is { } space && services?.GetService<EmbeddingVectorSpaceService>() is { } spaces)
            _ = Task.Run(() => spaces.DecisionRaisedAsync(profile, space, kind, CancellationToken.None));
        if (verdict.Action == EmbeddingGuardAction.SwitchSpace) _ = Task.Run(() => SwitchVectorSpaceAsync(profile.Id, state.Device, state.DeviceName, "system", CancellationToken.None));
    }

    private async Task NotifyDriftedAsync(EmbeddingProfile profile, EmbeddingGuardVerdict verdict, EmbeddingGuardState state)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var device = EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName);
            var cosine = verdict.MinCosine?.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) ?? "-";
            if (scope.ServiceProvider.GetService<INotificationPublisher>() is { } publisher)
                await publisher.PublishAsync(new NotificationEvent
                {
                    Type = NotificationEventTypes.EmbeddingVectorsDrifted, Severity = NotificationSeverity.Warning,
                    Title = $"Other vectors on {device} for '{profile.DisplayName}'",
                    Body = $"{device} now produces other vectors than the vector space holds (minimum cosine {cosine}; " +
                           $"{EmbeddingVectorSpaceService.DescribeChange(verdict.Change)}). The fallback policy '{verdict.Policy}' applies; vectors are never mixed. " +
                           "Re-embed on this device from the Hardware tab to continue there.",
                    Arguments = [profile.DisplayName, device, cosine], Link = "/admin/models",
                    DedupKey = $"{NotificationEventTypes.EmbeddingVectorsDrifted}|{profile.ModelKey}|{state.Device}",
                    Data = new Dictionary<string, string>(StringComparer.Ordinal) { ["model"] = profile.Model, ["policy"] = verdict.Policy ?? "" },
                });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The drifted vectors of {Profile} could not be notified", profile.Id);
        }
    }
    /// <summary>
    /// Switches a profile to a vector space of <paramref name="device"/>: its revision gets the device marker (or the revision of an earlier
    /// space whose vectors match, which is reused), so its model key changes and every project of the profile embeds again there; the previous
    /// space is kept for <see cref="EmbeddingVectorSpaceStore.RetentionDays"/> days. Audited <c>embedding-profile.vector-space-switched</c>.
    /// Returns the new model key, or null when nothing changed.
    /// </summary>
    public async Task<string?> SwitchVectorSpaceAsync(string profileId, string device, string? deviceName, string actor, CancellationToken cancellationToken, string? actorId = null)
    {
        if (Guard is not { } guard) return null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
            if (await profiles.GetAsync(profileId, cancellationToken) is not { } stored) return null;
            var previousKey = stored.ModelKey;
            var revision = guard.RevisionFor(stored, device);
            if (revision == stored.Revision) return null;
            stored.Revision = revision;
            await profiles.SaveAsync(stored, cancellationToken);
            guard.Switched(stored, previousKey, device, deviceName);
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = "embedding-profile.vector-space-switched", Target = profileId,
                    Details = $"{previousKey} → {stored.ModelKey} on {EmbeddingVectorSpaceService.Describe(device, deviceName)} (every chunk is embedded again)",
                }, cancellationToken);
            if (services?.GetService<EmbeddingVectorSpaceService>() is { } spaces) await spaces.QueueProjectsAsync(profileId, cancellationToken);
            return stored.ModelKey;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Switching the vector space of {Profile} failed", profileId);
            return null;
        }
    }

    private void Count(string feature) => services?.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, feature);

    private void AuditPlacementFallback(EmbeddingProfile profile, EmbeddingPlacementFallback fallback)
    {
        var key = fallback.Reason + "|" + fallback.StrategyId;
        if (auditedFallbacks.TryGetValue(profile.Id, out var last) && last == key) return;
        auditedFallbacks[profile.Id] = key;
        _ = AuditAsync("embedding-hardware.placement-fell-back", profile.Id, fallback.Describe(), success: false);
    }

    private async Task NotifyPausedAsync(EmbeddingProfile profile, string where)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<INotificationPublisher>() is { } publisher)
                await publisher.PublishAsync(new NotificationEvent
                {
                    Type = NotificationEventTypes.EmbeddingPaused, Severity = NotificationSeverity.Warning,
                    Title = $"Embedding paused for '{profile.DisplayName}'", Body = "The device at hand would produce other vectors than the ones already stored. " +
                        "Nothing is lost; embedding resumes when that device is back, or choose another fallback policy on the Hardware tab.",
                    Arguments = [profile.DisplayName], Link = "/admin/models", DedupKey = $"{NotificationEventTypes.EmbeddingPaused}|{profile.Id}",
                    Data = new Dictionary<string, string>(StringComparer.Ordinal) { ["model"] = profile.Model },
                });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The paused embedding of {Profile} could not be notified ({Where})", profile.Id, where);
        }
    }

    private async Task AuditAsync(string action, string target, string details, bool success)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = "system", Action = action, Target = target, Success = success, Details = details.Length > 1000 ? details[..1000] : details,
                }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The embedding hardware event {Action} of {Target} could not be audited", action, target);
        }
    }
}


/// <summary>
/// Plans from <c>ContextIndex:Embeddings</c> alone (no management database; the CLI, tools and tests that create a provider directly):
/// the automatic choice with the configured acceleration and adapter.
/// </summary>
public sealed class ConfiguredEmbeddingDevicePlanner(EmbeddingOptions options) : IEmbeddingDevicePlanner
{
    private readonly Lazy<EmbeddingHardwareEnvironment> environment = new(() =>
    {
        var unsupported = options.Acceleration == EmbeddingAcceleration.Cpu ? null : EmbeddingHardwareProbe.GpuUnsupported();
        IReadOnlyList<EmbeddingGpu> gpus = unsupported is not null || options.Acceleration == EmbeddingAcceleration.Cpu ? []
            : OperatingSystem.IsMacOS() ? [EmbeddingGpu.CoreMl]
            : OperatingSystem.IsLinux() ? WebGpuRuntime.Detect(null, out _)
            : EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), []);
        if (OperatingSystem.IsLinux() && unsupported is null && options.Acceleration != EmbeddingAcceleration.Cpu && gpus.Count == 0)
            unsupported = EmbeddingHardwareReasons.NoWebGpu;
        return EmbeddingHardwareProbe.Environment(options, unsupported, gpus);
    });

    public long Version => 0;

    public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
        ValueTask.FromResult(EmbeddingHardwareResolver.Resolve(environment.Value, new EmbeddingHardwareSettings(), profile.Id, profile.Model));
}

/// <summary>Where a loaded local model runs now (null fields before it is loaded).</summary>
public sealed record EmbeddingExecution
{
    public EmbeddingCalibration? Calibration { get; init; }
    public bool Loaded { get; init; }
    public bool OnGpu { get; init; }
    /// <summary>DirectML's adapter index when on the GPU (0 for CoreML).</summary>
    public int? AdapterIndex { get; init; }
    /// <summary>The acceleration pack's provider the model runs with on the GPU (<c>cuda</c>), null for a built-in provider and on the CPU.</summary>
    public string? Provider { get; init; }
    /// <summary>The name of the pack that serves <see cref="Provider"/>.</summary>
    public string? ProviderPack { get; init; }
    /// <summary>The execution provider when on the GPU.</summary>
    public EmbeddingGpuBackend? Backend { get; init; }
    public string? DeviceName { get; init; }
    public int Threads { get; init; }
    /// <summary><see cref="EmbeddingHardwareReasons"/> when the model runs on the CPU (or not on the chosen GPU).</summary>
    public string? Reason { get; init; }
    /// <summary>Technical detail of a failure (English, from ONNX Runtime).</summary>
    public string? Detail { get; init; }
    /// <summary>"CPU (12 threads)", "DirectML (GPU 1: …)", "CoreML (…)", with the reason of a fallback; English, as in the log.</summary>
    public string Status { get; init; } = "not loaded";
    /// <summary>GPU sessions over all devices (0 on the CPU).</summary>
    public int Sessions { get; init; }
    /// <summary>On a GPU: padded batches leave every text's vector unchanged (false: one text per call).</summary>
    public bool BatchIndependent { get; init; } = true;
    /// <summary>Further GPUs with sessions (replicas of a placement plugin), by name.</summary>
    public IReadOnlyList<string> Replicas { get; init; } = [];
}

/// <summary>A device's vectors compared with those of the device that made a profile's vector space (the probe texts).</summary>
/// <param name="Device"><see cref="EmbeddingDevices"/>.</param>
/// <param name="MinCosine">Null: not measured yet (measured when the model loads there).</param>
/// <param name="Consistent">Null: not measured yet.</param>
/// <param name="BatchIndependent">Null: not measured, or the CPU.</param>
/// <param name="Driver">The GPU driver its probe was measured with (null: the CPU, or unknown).</param>
/// <param name="Runtime">The ONNX Runtime version its probe was measured with.</param>
public sealed record EmbeddingDeviceConsistencyInfo(string Device, string? DeviceName, double? MinCosine, double? MeanCosine, bool? Consistent, bool? BatchIndependent,
    DateTimeOffset? MeasuredAt, string? Driver = null, string? Runtime = null);

/// <summary>A profile's vector space on the hardware page: the device that made it, the guard's state and the consistency of every device.</summary>
public sealed record EmbeddingVectorSpaceInfo
{
    public required string ModelKey { get; init; }
    /// <summary>Null: no vectors were made yet (the next embedding establishes it).</summary>
    public string? ReferenceDevice { get; init; }
    public string? ReferenceDeviceName { get; init; }
    /// <summary><see cref="EmbeddingVectorSpaceOrigins"/>.</summary>
    public string? Origin { get; init; }
    public DateTimeOffset? EstablishedAt { get; init; }
    /// <summary>The loaded model's state (paused, marking, ...), else null.</summary>
    public EmbeddingGuardState? State { get; init; }
    /// <summary>Vectors made on a fallback device and waiting to be embedded again on the reference device.</summary>
    public int Marked { get; init; }
    public IReadOnlyList<EmbeddingDeviceConsistencyInfo> Devices { get; init; } = [];
    /// <summary>The model's precision (<see cref="EmbeddingPrecisions"/>: fp32, fp16, q4, int8) and catalog name, when the catalog knows it.</summary>
    public string? Precision { get; init; }
    public string? ModelName { get; init; }
    /// <summary>What the vectors were made with: the reference probe's driver, ONNX Runtime, operating system and time (null: not measured yet).</summary>
    public string? ReferenceDriver { get; init; }
    public string? ReferenceRuntime { get; init; }
    public string? ReferenceOs { get; init; }
    public DateTimeOffset? ReferenceMeasuredAt { get; init; }
    /// <summary>The vectors were made on another machine (the data folder moved).</summary>
    public bool OtherMachine { get; init; }
    /// <summary>The last comparison with the space's vectors (load, re-probe, spot check), else null.</summary>
    public EmbeddingVectorCheck? LastCheck { get; init; }
    /// <summary>When the next spot check is due (null: off, or the space has no vectors yet).</summary>
    public DateTimeOffset? NextSpotCheck { get; init; }
    /// <summary>The fallback policy that applies to this space, and its own (chosen in a decision; null: the global one).</summary>
    public string Policy { get; init; } = EmbeddingFallbackPolicies.Default;
    public string? PolicyOwn { get; init; }
    /// <summary>Since when the reference device is missing on this machine (null: it is here).</summary>
    public DateTimeOffset? ReferenceMissingSince { get; init; }
    /// <summary>The decision the administrators are asked for (device gone, another machine), else null.</summary>
    public EmbeddingVectorSpaceDecision? Decision { get; init; }
    /// <summary>"Keep waiting" was chosen: no decision is asked for before this moment.</summary>
    public DateTimeOffset? WaitUntil { get; init; }
    /// <summary>The device "Re-embed here" moves the space to: where the profile's model is planned to run now.</summary>
    public string? HereDevice { get; init; }
    public string? HereDeviceName { get; init; }
}

/// <summary>An embedding placement strategy an administrator can choose for a profile (the built-in one, or an active plugin's).</summary>
public sealed record EmbeddingPlacementStrategyInfo(string Id, string Name, string? PluginId, string? PluginName, IReadOnlyList<PlacementSettingField> Settings);

/// <summary>One embedding profile on the hardware page.</summary>
public sealed record EmbeddingProfileHardware
{
    public required string ProfileId { get; init; }
    public required string DisplayName { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    /// <summary>The built-in ONNX provider runs on this machine; other providers run on their server, whose hardware is chosen there.</summary>
    public bool Local { get; init; }
    public bool Enabled { get; init; }
    public bool IsDefault { get; init; }
    public string? Endpoint { get; init; }
    /// <summary>The profile's own choice; null: it follows the default.</summary>
    public string? Device { get; init; }
    public string? DeviceName { get; init; }
    /// <summary>Where the model is to run (local profiles).</summary>
    public EmbeddingDevicePlan? Plan { get; init; }
    /// <summary>The NPU the profile's model can run on now (prepared, the NPU option on), also when its vector space keeps another device; else null.</summary>
    public EmbeddingGpu? Npu { get; init; }
    /// <summary>Where it runs now (a loaded local model), else null.</summary>
    public EmbeddingExecution? Running { get; init; }
    /// <summary>The last unload of its model in this process (manual, idle or for a chat model), else null.</summary>
    public EmbeddingUnloadInfo? LastUnload { get; init; }
    /// <summary>When the idle unload will unload the loaded, unused model (null: not loaded, in use, or idle unload off).</summary>
    public DateTimeOffset? UnloadsAt { get; init; }
    /// <summary>The model is being loaded since then (null: no load runs); <c>POST .../cancel-load</c> cancels it.</summary>
    public DateTimeOffset? LoadingSince { get; init; }
    /// <summary>A cancelled load has not returned from creating its ONNX Runtime session yet; its memory is released when it does.</summary>
    public bool LoadCancelling { get; init; }
    /// <summary>The options of the profile's own choice (besides following the default), each enabled only where it can work.</summary>
    public IReadOnlyList<EmbeddingDeviceOption> Options { get; init; } = [];
    /// <summary>The profile's vector space (local profiles; null without a guard).</summary>
    public EmbeddingVectorSpaceInfo? VectorSpace { get; init; }
    /// <summary>The profile's placement strategy (<c>core.automatic</c> unless an administrator chose a plugin's) and its settings values.</summary>
    public string PlacementStrategy { get; init; } = EmbeddingPlacementHost.CoreStrategyId;
    public IReadOnlyDictionary<string, string> PlacementSettings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>The model's GPU variant (another catalog id, another vector space), when it has one.</summary>
    public string? GpuVariant { get; init; }
}

/// <summary>Where a catalog model can run on this machine (also before it is downloaded): its sizes and every device option.</summary>
public sealed record EmbeddingModelCompatibility
{
    public required string ModelId { get; init; }
    public bool Installed { get; init; }
    public long DownloadBytes { get; init; }
    /// <summary>Estimated memory on the CPU (the session takes about twice the model's files).</summary>
    public long CpuMemoryBytes { get; init; }
    /// <summary>Estimated GPU memory (<see cref="EmbeddingHardwareResolver.GpuMemoryNeeded"/>).</summary>
    public long GpuMemoryBytes { get; init; }
    /// <summary>The catalog marks the model for the GPU (fp16).</summary>
    public bool GpuRecommended { get; init; }
    /// <summary>Where the model runs with the current default.</summary>
    public required EmbeddingDevicePlan WithDefault { get; init; }
    public IReadOnlyList<EmbeddingDeviceOption> Options { get; init; } = [];
}

/// <summary>The hardware of the local embedding models: what this build and machine offer, the default and every profile's placement.</summary>
public sealed record EmbeddingHardwareOverview
{
    public IReadOnlyList<Cloud.PluginOffer> AcceleratorOffers { get; init; } = [];
    public string? NvidiaVulkanReason { get; init; }
    public bool NeedsVulkanDriver { get; init; }
    /// <summary>
    /// Linux: where the host runs as far as the GPUs are concerned: <c>native</c>, <c>wsl2</c> (Windows Subsystem for Linux 2: the GPUs of Windows
    /// through <c>/dev/dxg</c>; Vulkan lists only a software renderer) or <c>container</c>; null on other systems. The acceleration packs get the same value.
    /// </summary>
    public string? GpuEnvironment { get; init; }
    public string Default { get; init; } = EmbeddingDeviceChoices.Auto;
    public string? DefaultDeviceName { get; init; }
    /// <summary>A GPU can be chosen now.</summary>
    public bool GpuSelectable { get; init; }
    /// <summary>
    /// Why no GPU can be chosen: <see cref="EmbeddingHardwareReasons.UnsupportedOs"/>, <see cref="EmbeddingHardwareReasons.NoDirectMl"/>,
    /// <see cref="EmbeddingHardwareReasons.ConfigurationCpu"/> or <see cref="EmbeddingHardwareReasons.NoDevice"/>; null when one can.
    /// </summary>
    public string? GpuUnavailableReason { get; init; }
    /// <summary>This build contains the DirectML execution provider (Windows).</summary>
    public bool DirectMlBuild { get; init; }
    /// <summary>The execution provider of the GPUs (DirectML on Windows, CoreML on Apple Silicon), else null (CPU only).</summary>
    public EmbeddingGpuBackend? Backend { get; init; }
    /// <summary>The DirectML library and whether the redistributable is needed or installed (Windows builds with DirectML), else null.</summary>
    public DirectMlStatus? DirectMl { get; init; }
    /// <summary><c>ContextIndex:Embeddings:Acceleration</c> (Auto, Cpu, DirectML).</summary>
    public string Configured { get; init; } = nameof(EmbeddingAcceleration.Auto);
    public int? ConfiguredAdapter { get; init; }
    public int CpuThreads { get; init; }
    public IReadOnlyList<EmbeddingGpu> Gpus { get; init; } = [];
    /// <summary>
    /// Every GPU of the machine, also those this build or operating system cannot use for embeddings (then <see cref="GpuUnavailableReason"/>
    /// says why): never empty when the machine has a GPU that DXGI or the chat runtime's Vulkan probe found.
    /// </summary>
    public IReadOnlyList<EmbeddingGpu> DetectedGpus { get; init; } = [];
    /// <summary>The GPU the automatic choice uses, when a GPU can be chosen.</summary>
    public string? AutomaticGpu { get; init; }
    public IReadOnlyList<EmbeddingProfileHardware> Profiles { get; init; } = [];
    /// <summary>The options of the default (GPU options enabled when a GPU can be chosen; models that cannot use it run on the CPU).</summary>
    public IReadOnlyList<EmbeddingDeviceOption> DefaultOptions { get; init; } = [];
    /// <summary>Every catalog model: where it can run here, installed or not.</summary>
    public IReadOnlyList<EmbeddingModelCompatibility> Catalog { get; init; } = [];
    /// <summary>The idle time that applies: a loaded local model is unloaded after so many minutes without use (0: never).</summary>
    public int IdleUnloadMinutes { get; init; }
    /// <summary>The administrators' own idle time (null: the configured one applies).</summary>
    public int? IdleUnloadOwn { get; init; }
    /// <summary><c>ContextIndex:Embeddings:IdleUnloadMinutes</c> (the default).</summary>
    public int IdleUnloadConfigured { get; init; }
    /// <summary><c>ContextIndex:Embeddings:ShareGpuWithChat</c>: idle embedding models make room for chat models on a shared GPU.</summary>
    public bool ShareGpuWithChat { get; init; }
    /// <summary>The fallback policy that applies (<see cref="EmbeddingFallbackPolicies"/>) and the administrators' own (null: the default, pause).</summary>
    public string FallbackPolicy { get; init; } = EmbeddingFallbackPolicies.Default;
    public string? FallbackPolicyOwn { get; init; }
    /// <summary>The consistency threshold that applies and the administrators' own (null: 0.999).</summary>
    public double ConsistencyThreshold { get; init; } = EmbeddingConsistency.DefaultThreshold;
    public double? ConsistencyThresholdOwn { get; init; }
    /// <summary>The administrators' sessions per GPU (null: automatic).</summary>
    public int? SessionsPerGpu { get; init; }
    /// <summary>What automatic gives on the automatic GPU for a small (250 MB) and a large (1.2 GB) model; null without a usable GPU.</summary>
    public int? SessionsAutomaticSmall { get; init; }
    public int? SessionsAutomaticLarge { get; init; }
    /// <summary>The placement strategies an administrator can choose per profile (the built-in one first).</summary>
    public IReadOnlyList<EmbeddingPlacementStrategyInfo> PlacementStrategies { get; init; } = [];
    /// <summary>The spot check interval that applies (hours; 0: off) and the administrators' own (null: 168).</summary>
    public int SpotCheckHours { get; init; } = EmbeddingVectorChecks.DefaultSpotCheckHours;
    public int? SpotCheckHoursOwn { get; init; }
    /// <summary>The days a missing device may be gone before a decision is asked, and the administrators' own (null: 7).</summary>
    public int DeviceGoneDays { get; init; } = EmbeddingVectorChecks.DefaultDeviceGoneDays;
    public int? DeviceGoneDaysOwn { get; init; }
    /// <summary>The ONNX Runtime version of this build (part of every probe's identity).</summary>
    public string OnnxRuntime { get; init; } = EmbeddingConsistency.Runtime;
}

/// <summary>The vector-space consistency settings in a request: the fallback policy and the threshold (null: their defaults).</summary>
public sealed record SetEmbeddingConsistencyRequest(string? FallbackPolicy, double? Threshold);

/// <summary>The checks of the vector spaces in a request: hours between spot checks (0: off; null: 168) and days a device may be missing (null: 7).</summary>
public sealed record SetEmbeddingVectorChecksRequest(int? SpotCheckHours, int? DeviceGoneDays);

/// <summary>An answer to a vector space's decision in a request: <c>re-embed-here</c>, <c>continue-mark</c> or <c>keep-waiting</c>.</summary>
public sealed record DecideEmbeddingVectorSpaceRequest(string Decision);

/// <summary>The result of a decision about a profile's vector space.</summary>
public sealed record EmbeddingVectorSpaceDecisionResult
{
    public required string ProfileId { get; init; }
    public required string Decision { get; init; }
    public bool Changed { get; init; }
    /// <summary>The profile's model key now (a new one after re-embed-here).</summary>
    public string? ModelKey { get; init; }
}

/// <summary>The result of an administrator's spot check of a profile's vector space.</summary>
public sealed record EmbeddingVectorSpaceCheckResult
{
    public required string ProfileId { get; init; }
    /// <summary>False: the model is not loaded (it is checked when it loads next) or the probe texts could not be embedded.</summary>
    public bool Checked { get; init; }
    public string? Device { get; init; }
    public string? DeviceName { get; init; }
    public double? MinCosine { get; init; }
    public bool? Consistent { get; init; }
    /// <summary>The fallback policy applied when the vectors differ, else null.</summary>
    public string? Policy { get; init; }
}

/// <summary>The sessions per GPU in a request (null: automatic).</summary>
public sealed record SetEmbeddingSessionsRequest(int? SessionsPerGpu);

/// <summary>A profile's placement strategy in a request (null or <c>core.automatic</c>: the built-in one) and its settings values.</summary>
public sealed record SetEmbeddingPlacementRequest(string? Strategy, IReadOnlyDictionary<string, string>? Settings);

/// <summary>The device a profile's vector space moves to in a request (<c>cpu</c> or <c>gpu:&lt;stable id&gt;</c>).</summary>
public sealed record SwitchEmbeddingVectorSpaceRequest(string Device);

/// <summary>The result of a change of the vector-space consistency, the sessions or the placement strategy.</summary>
public sealed record EmbeddingSettingResult
{
    public bool Changed { get; init; }
    /// <summary>The value that applies now, as text ("pause|0.999", "auto", "3", "core.automatic").</summary>
    public string? Value { get; init; }
}

/// <summary>The result of switching a profile's vector space.</summary>
public sealed record EmbeddingVectorSpaceSwitchResult
{
    public required string ProfileId { get; init; }
    public bool Changed { get; init; }
    /// <summary>The profile's model key now (every project of the profile embeds again under it).</summary>
    public string? ModelKey { get; init; }
}

/// <summary>The idle time of the local embedding models in a request: minutes (0: never), or null for the configured default.</summary>
public sealed record SetEmbeddingIdleUnloadRequest(int? Minutes);

/// <summary>The result of an idle-time change.</summary>
public sealed record EmbeddingIdleUnloadResult
{
    /// <summary>The administrators' own value (null: the configured default applies).</summary>
    public int? Own { get; init; }
    /// <summary>The idle time that applies now (0: never).</summary>
    public int Minutes { get; init; }
    public bool Changed { get; init; }
}

/// <summary>When a hardware change takes effect.</summary>
public static class EmbeddingHardwareApplies
{
    /// <summary>Nothing changed.</summary>
    public const string Unchanged = "unchanged";
    /// <summary>No affected model is loaded: the next use loads it on the new hardware.</summary>
    public const string NextUse = "next-use";
    /// <summary>A loaded model moves: it is reloaded at its next embedding call (a running indexing run continues on the new hardware).</summary>
    public const string Reload = "reload";
}

/// <summary>The result of a hardware change.</summary>
public sealed record EmbeddingHardwareChangeResult
{
    public string? Device { get; init; }
    public string? DeviceName { get; init; }
    public bool Changed { get; init; }
    /// <summary><see cref="EmbeddingHardwareApplies"/>.</summary>
    public string Applies { get; init; } = EmbeddingHardwareApplies.Unchanged;
}

/// <summary>The result of unloading a local embedding model.</summary>
public sealed record EmbeddingUnloadResult
{
    public required string ProfileId { get; init; }
    /// <summary>The model was loaded and is unloaded now (false: it was not loaded).</summary>
    public bool Unloaded { get; init; }
    /// <summary>Where it ran ("CPU (12 threads)", "DirectML (GPU 0: …)"; English, as in the log), when it was loaded.</summary>
    public string? Was { get; init; }
}

/// <summary>The result of cancelling a local embedding model's load.</summary>
public sealed record EmbeddingCancelLoadResult
{
    public required string ProfileId { get; init; }
    /// <summary>A load was running and is cancelled: the calls that waited for it stopped waiting (false: the model was not loading).</summary>
    public bool Cancelled { get; init; }
    /// <summary>The load has returned and the sessions it created are disposed (false: ONNX Runtime is still creating one; released when it returns).</summary>
    public bool Released { get; init; }
    /// <summary>From the cancel until the memory was released (null while it is not released yet).</summary>
    public int? ReleaseMilliseconds { get; init; }
    /// <summary>How long the load had run when it was cancelled.</summary>
    public double? LoadedSeconds { get; init; }
}

/// <summary>A device choice in a request: "auto", "cpu", "gpu:&lt;stable id&gt;" or (a profile) null to follow the default.</summary>
public sealed record SetEmbeddingDeviceRequest(string? Device);

/// <summary>The hardware overview of the local embedding models (the Hardware tab and <c>/api/v1/admin/embedding-hardware</c>).</summary>
public interface IEmbeddingHardwareService
{
    Task<EmbeddingHardwareOverview> GetOverviewAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken);
}

/// <summary>
/// The administrators' view and changes of the embedding hardware (the "Hardware" tab of Administration › Embedding models and
/// <c>/api/v1/admin/embedding-hardware</c>). Changes are validated against what the build and machine offer and audited
/// (<c>embedding-hardware.default-changed</c>, <c>embedding-hardware.profile-changed</c>); they apply without a restart.
/// </summary>
public sealed class EmbeddingHardwareService(
    EmbeddingHardwareStore store, EmbeddingHardwareProbe probe, IEmbeddingProfileStore profiles, EmbeddingService embeddings, IAuditLog audit,
    ModelDownloadService downloads, IDataPaths paths, ContextIndexOptions options, IServiceProvider? services = null) : IEmbeddingHardwareService
{
    private EmbeddingDevicePlanner? Planner => services?.GetService<IEmbeddingDevicePlanner>() as EmbeddingDevicePlanner;
    private EmbeddingVectorGuard? Guard => services?.GetService<EmbeddingVectorGuard>();
    private EmbeddingPlacementHost? PlacementHost => services?.GetService<EmbeddingPlacementHost>();

    public async Task<EmbeddingHardwareOverview> GetOverviewAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = await probe.GetAsync(refresh, cancellationToken);
        var settings = await store.GetAsync(cancellationToken);
        if (Guard is { } guard) await guard.Store.GetAsync(cancellationToken);
        var rows = new List<EmbeddingProfileHardware>();
        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            var local = IsLocal(profile);
            var own = local && settings.Profiles.TryGetValue(profile.Id, out var setting) ? setting : null;
            var model = local ? MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as IResidentEmbeddingModel : null;
            var residency = model?.Residency ?? EmbeddingResidency.None;
            var running = residency is { Loaded: true, Execution.Loaded: true } ? residency.Execution : null;
            rows.Add(new EmbeddingProfileHardware
            {
                ProfileId = profile.Id, DisplayName = profile.DisplayName, Provider = profile.Provider, Model = profile.Model, Local = local,
                Enabled = profile.Enabled, IsDefault = profile.IsDefault, Endpoint = local ? null : profile.Endpoint,
                Device = own?.Device, DeviceName = own?.DeviceName,
                Plan = local ? Planner?.Plan(environment, settings, profile) ?? EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model) : null,
                Running = running,
                Npu = local && Npu.NpuModelPreparationService.Shared?.SessionPlan(profile.Model, profile.MaxInputTokens, out _) is { } npu ? Npu.NpuModelPreparationService.GpuOf(npu.Device) : null,
                LastUnload = residency.LastUnload, UnloadsAt = residency.UnloadsAt(settings.IdleMinutes(options.Embeddings)),
                LoadingSince = residency.LoadingSince, LoadCancelling = residency.Cancelling,
                Options = local ? EmbeddingHardwareResolver.Options(environment, profile.Model) : [],
                VectorSpace = local ? VectorSpaceOf(profile, environment, settings, model as OnnxEmbeddingProvider) : null,
                PlacementStrategy = settings.Placement.TryGetValue(profile.Id, out var placement) ? placement.Strategy : EmbeddingPlacementHost.CoreStrategyId,
                PlacementSettings = placement?.Settings ?? new Dictionary<string, string>(StringComparer.Ordinal),
                GpuVariant = local ? ModelCatalog.Find(profile.Model)?.GpuVariantId : null,
            });
        }
        var automaticGpu = environment.GpuSelectable ? environment.AutomaticGpu : null;
        // The built-in models and those installed from Hugging Face.
        var catalog = ModelCatalog.Available.Select(model => Compatibility(environment, settings, model.Id, new EmbeddingModelTraits(model.PreferGpu, model.TotalBytes, model.Precision),
            Installed(model.Id))).ToList();
        return new EmbeddingHardwareOverview
        {
            AcceleratorOffers = services?.GetService<Cloud.IPluginOffers>() is { } offers ? await offers.AcceleratorsAsync(scope, cancellationToken) : [],
            NvidiaVulkanReason = environment.NvidiaVulkanReason,
            NeedsVulkanDriver = (services?.GetService<IVulkanDriverInstructions>() ?? SystemVulkanDriverInstructions.Instance)
                .Needed(environment.HasVulkanAdapter, environment.SystemGpus.Any(g => g.NvmlOnly)),
            GpuEnvironment = environment.GpuEnvironment,
            Default = settings.Default, DefaultDeviceName = settings.DefaultDeviceName, GpuSelectable = environment.GpuSelectable,
            GpuUnavailableReason = UnavailableReason(environment), DirectMlBuild = environment.Backend == EmbeddingGpuBackend.DirectML,
            Backend = environment.Backend,
            DirectMl = environment.Backend == EmbeddingGpuBackend.DirectML && (environment.DirectMl is not null || environment.GpuUnsupported is not null)
                ? DirectMlRedistributable.Status(environment, paths.DataDirectory, System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture,
                    !string.Equals(options.Embeddings.DirectMlFeed, "off", StringComparison.OrdinalIgnoreCase))
                : null,
            Configured = environment.Configured.ToString(), ConfiguredAdapter = environment.ConfiguredAdapter, CpuThreads = environment.CpuThreads,
            Gpus = environment.Gpus, DetectedGpus = environment.SystemGpus, AutomaticGpu = environment.GpuSelectable ? environment.AutomaticGpu?.Name : null, Profiles = rows,
            DefaultOptions = EmbeddingHardwareResolver.Options(environment, null), Catalog = catalog,
            IdleUnloadMinutes = settings.IdleMinutes(options.Embeddings), IdleUnloadOwn = settings.IdleUnloadMinutes,
            IdleUnloadConfigured = EmbeddingIdlePolicy.Clamp(options.Embeddings.IdleUnloadMinutes), ShareGpuWithChat = options.Embeddings.ShareGpuWithChat,
            FallbackPolicy = settings.Policy, FallbackPolicyOwn = settings.FallbackPolicy, ConsistencyThreshold = settings.Threshold,
            ConsistencyThresholdOwn = settings.ConsistencyThreshold, SessionsPerGpu = settings.SessionsPerGpu,
            SessionsAutomaticSmall = automaticGpu is null ? null : EmbeddingSessionPolicy.Sessions(automaticGpu, 250L << 20),
            SessionsAutomaticLarge = automaticGpu is null ? null : EmbeddingSessionPolicy.Sessions(automaticGpu, 1200L << 20),
            PlacementStrategies = PlacementStrategies(),
            SpotCheckHours = settings.SpotCheckInterval, SpotCheckHoursOwn = settings.SpotCheckHours, DeviceGoneDays = settings.DeviceGoneAfter,
            DeviceGoneDaysOwn = settings.DeviceGoneDays,
        };
    }

    /// <summary>The built-in placement strategy and those of the active <c>embedding-placement</c> plugins.</summary>
    private IReadOnlyList<EmbeddingPlacementStrategyInfo> PlacementStrategies() =>
    [
        new EmbeddingPlacementStrategyInfo(EmbeddingPlacementHost.CoreStrategyId, "Automatic", null, null, []),
        .. (PlacementHost?.Available ?? []).Select(r => new EmbeddingPlacementStrategyInfo(EmbeddingPlacementHost.SafeId(r) ?? "", EmbeddingPlacementHost.SafeName(r),
            r.PluginId, r.PluginName, EmbeddingPlacementHost.SafeSchema(r))).Where(s => s.Id.Length > 0),
    ];

    /// <summary>A profile's vector space: its device, the loaded model's guard state, the marks and every device's measured consistency.</summary>
    private EmbeddingVectorSpaceInfo? VectorSpaceOf(EmbeddingProfile profile, EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings,
        OnnxEmbeddingProvider? provider)
    {
        if (Guard is not { } guard) return null;
        var space = guard.Space(profile.ModelKey);
        var devices = new List<EmbeddingDeviceConsistencyInfo>();
        foreach (var (device, name) in new[] { (EmbeddingDevices.Cpu, (string?)null) }.Concat(environment.Gpus.Select(g => (EmbeddingDevices.Of(g), (string?)g.Name))))
        {
            var probe = guard.Probe(profile.Model, device);
            // Compared with the vectors the space holds (its reference probe), not with the reference device's latest probe.
            var cosine = space is null ? guard.Compare(profile.Model, device, EmbeddingDevices.Cpu) : guard.CompareWithSpace(space, device);
            if (space is not null && device == space.ReferenceDevice && probe is null) cosine = null;
            devices.Add(new EmbeddingDeviceConsistencyInfo(device, name, cosine?.Min, cosine?.Mean, cosine is null ? null : cosine.Value.Min >= settings.Threshold,
                EmbeddingDevices.IsCpu(device) ? null : probe?.BatchIndependent, probe?.MeasuredAt, probe?.Driver, probe?.Runtime));
        }
        var catalog = ModelCatalog.Find(profile.Model);
        var reference = space?.ReferenceProbe;
        var hours = settings.SpotCheckInterval;
        var here = Planner?.Plan(environment, settings, profile) ?? EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
        return new EmbeddingVectorSpaceInfo
        {
            ModelKey = profile.ModelKey, ReferenceDevice = space?.ReferenceDevice, ReferenceDeviceName = space?.ReferenceDeviceName, Origin = space?.Origin,
            EstablishedAt = space?.EstablishedAt, State = provider?.Residency.Loaded == true ? provider.GuardState : null,
            Marked = services?.GetService<EmbeddingVectorMarks>()?.Count(profile.ModelKey) ?? 0, Devices = devices,
            Precision = catalog?.Precision, ModelName = catalog?.DisplayName,
            ReferenceDriver = reference?.Driver, ReferenceRuntime = reference?.Runtime, ReferenceOs = reference?.Os, ReferenceMeasuredAt = reference?.MeasuredAt,
            OtherMachine = space?.Machine is { } machine && guard.Identities?.Machine is { } current && machine != current,
            LastCheck = space?.LastCheck,
            NextSpotCheck = space is null || hours <= 0 ? null : (space.LastCheck?.At ?? reference?.MeasuredAt ?? space.EstablishedAt) + TimeSpan.FromHours(hours),
            Policy = space?.Policy ?? settings.Policy, PolicyOwn = space?.Policy,
            ReferenceMissingSince = space?.ReferenceMissingSince, Decision = space?.Decision, WaitUntil = space?.WaitUntil,
            HereDevice = here.Device, HereDeviceName = here.Gpu?.Name,
        };
    }

    /// <summary>
    /// Sets the fallback policy (<see cref="EmbeddingFallbackPolicies"/>; null: pause) and the consistency threshold (null: 0.999) of all local
    /// models. Audited <c>embedding-hardware.consistency-changed</c> (old → new); applies when a model loads next.
    /// </summary>
    public async Task<EmbeddingSettingResult> SetConsistencyAsync(AccessScope scope, SetEmbeddingConsistencyRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var policy = string.IsNullOrWhiteSpace(request.FallbackPolicy) ? null : request.FallbackPolicy.Trim().ToLowerInvariant();
        if (policy is not null && !EmbeddingFallbackPolicies.IsValid(policy)) throw Invalid("fallbackPolicy", ServiceMessages.EmbeddingFallbackPolicyInvalid);
        if (request.Threshold is { } threshold && !EmbeddingConsistency.IsValidThreshold(threshold)) throw Invalid("threshold", ServiceMessages.EmbeddingConsistencyThresholdRange);
        var (previous, saved) = await store.UpdateAsync(current => current with { FallbackPolicy = policy, ConsistencyThreshold = request.Threshold }, scope.DisplayName,
            cancellationToken);
        var changed = previous.FallbackPolicy != saved.FallbackPolicy || previous.ConsistencyThreshold != saved.ConsistencyThreshold;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.consistency-changed", Target = "embeddings",
                Details = $"{DescribeConsistency(previous)} → {DescribeConsistency(saved)}",
            }, cancellationToken);
        }
        return new EmbeddingSettingResult { Changed = changed, Value = $"{saved.Policy}|{saved.Threshold.ToString(System.Globalization.CultureInfo.InvariantCulture)}" };
    }

    private static string DescribeConsistency(EmbeddingHardwareSettings settings) =>
        $"policy {(settings.FallbackPolicy ?? "default (" + EmbeddingFallbackPolicies.Default + ")")}, threshold " +
        (settings.ConsistencyThreshold?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "default (" + EmbeddingConsistency.DefaultThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");

    /// <summary>
    /// Sets the checks of the vector spaces: hours between the spot checks of a loaded model (0: off; null: 168) and days the device that made a
    /// space's vectors may be missing before the administrators are asked for a decision (null: 7). Audited
    /// <c>embedding-hardware.vector-checks-changed</c> (old → new); applies at the next check.
    /// </summary>
    public async Task<EmbeddingSettingResult> SetVectorChecksAsync(AccessScope scope, SetEmbeddingVectorChecksRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!EmbeddingVectorChecks.IsValidSpotCheckHours(request.SpotCheckHours)) throw Invalid("spotCheckHours", ServiceMessages.EmbeddingSpotCheckHoursRange);
        if (!EmbeddingVectorChecks.IsValidDeviceGoneDays(request.DeviceGoneDays)) throw Invalid("deviceGoneDays", ServiceMessages.EmbeddingDeviceGoneDaysRange);
        var (previous, saved) = await store.UpdateAsync(current => current with { SpotCheckHours = request.SpotCheckHours, DeviceGoneDays = request.DeviceGoneDays },
            scope.DisplayName, cancellationToken);
        var changed = previous.SpotCheckHours != saved.SpotCheckHours || previous.DeviceGoneDays != saved.DeviceGoneDays;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.vector-checks-changed", Target = "embeddings",
                Details = $"{DescribeChecks(previous)} → {DescribeChecks(saved)}",
            }, cancellationToken);
        }
        return new EmbeddingSettingResult
        {
            Changed = changed,
            Value = $"{saved.SpotCheckInterval.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{saved.DeviceGoneAfter.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
        };
    }

    private static string DescribeChecks(EmbeddingHardwareSettings settings) =>
        "spot check " + (settings.SpotCheckHours is { } hours ? hours == 0 ? "off" : $"every {hours} h" : $"default (every {EmbeddingVectorChecks.DefaultSpotCheckHours} h)") +
        ", decision after " + (settings.DeviceGoneDays is { } days ? $"{days} days" : $"default ({EmbeddingVectorChecks.DefaultDeviceGoneDays} days)");

    /// <summary>
    /// Answers a local profile's vector-space decision (asked when the device that made its vectors is missing or not on this machine; also
    /// allowed before): <c>re-embed-here</c> switches the space to the device the model is planned on now (every chunk is embedded again, the old
    /// vectors are kept for 30 days), <c>continue-mark</c> gives the space the policy continue-mark (the model reloads; its new vectors are marked
    /// and embedded again if the original device returns), <c>keep-waiting</c> asks again after the configured days. Audited
    /// <c>embedding-profile.vector-space-decided</c> (old → new).
    /// </summary>
    public async Task<EmbeddingVectorSpaceDecisionResult> DecideVectorSpaceAsync(AccessScope scope, string profileId, string? decision, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var answer = decision?.Trim().ToLowerInvariant();
        if (!EmbeddingVectorSpaceDecisions.IsValid(answer)) throw Invalid("decision", ServiceMessages.EmbeddingVectorSpaceDecisionInvalid);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        if (Guard is not { } guard) return new EmbeddingVectorSpaceDecisionResult { ProfileId = profile.Id, Decision = answer!, ModelKey = profile.ModelKey };
        await guard.Store.GetAsync(cancellationToken);
        var before = guard.Space(profile.ModelKey);
        var pending = before?.Decision?.Kind ?? "none";
        string? key = profile.ModelKey;
        var changed = true;
        switch (answer)
        {
            case EmbeddingVectorSpaceDecisions.ReEmbedHere:
                var environment = await probe.GetAsync(false, cancellationToken);
                var settings = await store.GetAsync(cancellationToken);
                var here = Planner?.Plan(environment, settings, profile) ?? EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
                guard.Decide(profile.ModelKey, answer);
                key = Planner is { } planner ? await planner.SwitchVectorSpaceAsync(profile.Id, here.Device, here.Gpu?.Name, scope.DisplayName, cancellationToken, scope.UserId) : null;
                changed = key is not null;
                key ??= profile.ModelKey;
                break;
            case EmbeddingVectorSpaceDecisions.ContinueAndMark:
                changed = before?.Policy != EmbeddingFallbackPolicies.ContinueAndMark || before?.Decision is not null;
                guard.Decide(profile.ModelKey, answer);
                // The loaded model applies the space's new policy when it loads again; the pending chunks are embedded by a new run.
                (MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as IResidentEmbeddingModel)?.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo
                {
                    Kind = EmbeddingUnloadKinds.Manual, At = DateTimeOffset.UtcNow, Actor = scope.DisplayName,
                }, OnlyIdle: false));
                if (services?.GetService<EmbeddingVectorSpaceService>() is { } spaces) await spaces.QueueProjectsAsync(profile.Id, cancellationToken);
                break;
            default:
                guard.Decide(profile.ModelKey, answer!);
                break;
        }
        services?.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "embedding.decision." + answer);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.vector-space-decided", Target = profile.Id,
            Details = $"{profile.ModelKey}: decision {pending}, policy {before?.Policy ?? "global"} → {answer}" + (key != profile.ModelKey ? $" (new vector space {key})" : ""),
        }, cancellationToken);
        return new EmbeddingVectorSpaceDecisionResult { ProfileId = profile.Id, Decision = answer!, Changed = changed, ModelKey = key };
    }

    /// <summary>
    /// An administrator's spot check of a local profile's vector space: the loaded model embeds the probe texts again on its device and they are
    /// compared with the vectors the space holds; below the threshold the fallback policy applies. A model that is not loaded is checked when it
    /// loads next (<c>checked</c> false). Audited <c>embedding-hardware.spot-checked</c>.
    /// </summary>
    public async Task<EmbeddingVectorSpaceCheckResult> CheckVectorSpaceAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        if (Guard is { } guard) await guard.Store.GetAsync(cancellationToken);
        var provider = MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as OnnxEmbeddingProvider;
        var verdict = provider?.Residency.Loaded == true ? await Task.Run(() => provider.SpotCheck(EmbeddingVectorCheckTriggers.Manual), cancellationToken) : null;
        if (verdict is null)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.spot-checked", Target = profile.Id,
                Details = $"{profile.ModelKey}: not loaded; checked when it loads next",
            }, cancellationToken);
            return new EmbeddingVectorSpaceCheckResult { ProfileId = profile.Id };
        }
        var state = provider!.GuardState;
        return new EmbeddingVectorSpaceCheckResult
        {
            ProfileId = profile.Id, Checked = true, Device = state?.Device, DeviceName = state?.DeviceName, MinCosine = verdict.MinCosine,
            Consistent = verdict.Action == EmbeddingGuardAction.Proceed, Policy = verdict.Action == EmbeddingGuardAction.Proceed ? null : verdict.Policy,
        };
    }

    /// <summary>Sets the ONNX Runtime sessions per GPU of all local models (1-4; null: automatic). Audited <c>embedding-hardware.sessions-changed</c>; a loaded model reloads at its next call.</summary>
    public async Task<EmbeddingSettingResult> SetSessionsAsync(AccessScope scope, int? sessions, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!EmbeddingSessionPolicy.IsValid(sessions)) throw Invalid("sessionsPerGpu", ServiceMessages.EmbeddingSessionsRange);
        var (previous, saved) = await store.UpdateAsync(current => current with { SessionsPerGpu = sessions }, scope.DisplayName, cancellationToken);
        var changed = previous.SessionsPerGpu != saved.SessionsPerGpu;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.sessions-changed", Target = "embeddings",
                Details = $"{previous.SessionsPerGpu?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "auto"} → {saved.SessionsPerGpu?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "auto"}",
            }, cancellationToken);
        }
        return new EmbeddingSettingResult { Changed = changed, Value = saved.SessionsPerGpu?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "auto" };
    }

    /// <summary>
    /// Sets a local profile's embedding placement strategy (an active <c>embedding-placement</c> plugin's; null or <c>core.automatic</c>: the
    /// built-in one) with its settings values, validated against the strategy's schema. Audited <c>embedding-hardware.placement-strategy-changed</c>.
    /// </summary>
    public async Task<EmbeddingSettingResult> SetPlacementAsync(AccessScope scope, string profileId, SetEmbeddingPlacementRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var strategy = string.IsNullOrWhiteSpace(request.Strategy) ? EmbeddingPlacementHost.CoreStrategyId : request.Strategy.Trim();
        var values = request.Settings ?? new Dictionary<string, string>(StringComparer.Ordinal);
        if (strategy != EmbeddingPlacementHost.CoreStrategyId)
        {
            var registration = (PlacementHost?.Available ?? []).FirstOrDefault(r => EmbeddingPlacementHost.SafeId(r) == strategy)
                               ?? throw Invalid("strategy", ServiceMessages.Format(ServiceMessages.EmbeddingPlacementStrategyUnknown, strategy));
            var environment = await probe.GetAsync(false, cancellationToken);
            var problems = PlacementPlanValidator.ValidateSettings(EmbeddingPlacementHost.SafeSchema(registration), values, environment.Gpus.Select(g => g.StableId).ToList());
            if (problems.Count > 0)
                throw Invalid("settings", ServiceMessages.Format(ServiceMessages.EmbeddingPlacementSettingsInvalid, string.Join(" ", problems.Select(p => $"{p.Key}: {p.Value}"))));
        }
        else values = new Dictionary<string, string>(StringComparer.Ordinal);
        var (previous, saved) = await store.UpdateAsync(current =>
        {
            var own = new Dictionary<string, EmbeddingPlacementSetting>(current.Placement, StringComparer.Ordinal);
            if (strategy == EmbeddingPlacementHost.CoreStrategyId) own.Remove(profile.Id);
            else own[profile.Id] = new EmbeddingPlacementSetting { Strategy = strategy, Settings = new Dictionary<string, string>(values, StringComparer.Ordinal) };
            return current with { Placement = own };
        }, scope.DisplayName, cancellationToken);
        static string Text(EmbeddingPlacementSetting? s) => s is null ? EmbeddingPlacementHost.CoreStrategyId
            : s.Strategy + (s.Settings.Count == 0 ? "" : " (" + string.Join(", ", s.Settings.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={v.Value}")) + ")");
        var before = Text(previous.Placement.GetValueOrDefault(profile.Id));
        var after = Text(saved.Placement.GetValueOrDefault(profile.Id));
        var changed = before != after;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.placement-strategy-changed", Target = profile.Id,
                Details = $"{before} → {after}",
            }, cancellationToken);
        }
        return new EmbeddingSettingResult { Changed = changed, Value = strategy };
    }

    /// <summary>
    /// Switches a local profile's vector space to a device (<c>cpu</c> or a usable <c>gpu:&lt;id&gt;</c>): its model key changes and every project
    /// of the profile embeds again on that device; an earlier space of that device is reused, the previous one kept for 30 days. Audited
    /// <c>embedding-profile.vector-space-switched</c>. Use it to move a model whose devices produce different vectors (4-bit, int8) to another device.
    /// </summary>
    public async Task<EmbeddingVectorSpaceSwitchResult> SwitchVectorSpaceAsync(AccessScope scope, string profileId, string? device, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var environment = await probe.GetAsync(false, cancellationToken);
        var target = device?.Trim();
        string? name = null;
        if (target == EmbeddingDevices.Cpu) { }
        else if (target is not null && environment.GpuSelectable && environment.Gpus.FirstOrDefault(g => EmbeddingDevices.Of(g) == target) is { } gpu) name = gpu.Name;
        // An NPU the profile's model is prepared for (Npu/NpuModelPreparationService.cs).
        else if (target is not null && Npu.NpuModelPreparationService.Shared?.SessionPlan(profile.Model, profile.MaxInputTokens, out _) is { } npu
                 && EmbeddingDevices.Of(Npu.NpuModelPreparationService.GpuOf(npu.Device)) == target) name = Npu.NpuModelPreparationService.GpuOf(npu.Device).Name;
        else throw Invalid("device", ServiceMessages.EmbeddingVectorSpaceDeviceInvalid);
        if (Planner is not { } planner) return new EmbeddingVectorSpaceSwitchResult { ProfileId = profile.Id, ModelKey = profile.ModelKey };
        var key = await planner.SwitchVectorSpaceAsync(profile.Id, target, name, scope.DisplayName, cancellationToken, scope.UserId);
        return new EmbeddingVectorSpaceSwitchResult { ProfileId = profile.Id, Changed = key is not null, ModelKey = key ?? profile.ModelKey };
    }

    /// <summary>
    /// Sets the idle time of all local embedding models: minutes without use after which a loaded model is unloaded (0: never; at most a
    /// week), or null for <c>ContextIndex:Embeddings:IdleUnloadMinutes</c>. Audited <c>embedding-hardware.idle-unload-changed</c> (old → new);
    /// applies at the next check (within a minute), without a restart.
    /// </summary>
    public async Task<EmbeddingIdleUnloadResult> SetIdleUnloadAsync(AccessScope scope, int? minutes, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (minutes is { } value && !EmbeddingIdlePolicy.IsValid(value)) throw Invalid("minutes", ServiceMessages.EmbeddingIdleUnloadRange);
        var (previous, saved) = await store.UpdateAsync(current => current with { IdleUnloadMinutes = minutes }, scope.DisplayName, cancellationToken);
        var changed = previous.IdleUnloadMinutes != saved.IdleUnloadMinutes;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.idle-unload-changed", Target = "embeddings",
                Details = $"{DescribeIdle(previous)} → {DescribeIdle(saved)}",
            }, cancellationToken);
        }
        return new EmbeddingIdleUnloadResult { Own = saved.IdleUnloadMinutes, Minutes = saved.IdleMinutes(options.Embeddings), Changed = changed };
    }

    /// <summary>"15 min", "never" or "default (15 min)".</summary>
    private string DescribeIdle(EmbeddingHardwareSettings settings)
    {
        static string Text(int minutes) => minutes == 0 ? "never" : $"{minutes} min";
        return settings.IdleUnloadMinutes is { } own ? Text(own) : $"default ({Text(settings.IdleMinutes(options.Embeddings))})";
    }

    /// <summary>
    /// Where a model that is not installed yet can run here: a Hugging Face export before its download (its size and whether its precision
    /// is made for the GPU), with the same rules as the catalog models.
    /// </summary>
    public async Task<EmbeddingModelCompatibility> GetCompatibilityAsync(AccessScope scope, string modelId, EmbeddingModelTraits traits, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = await probe.GetAsync(false, cancellationToken);
        var settings = await store.GetAsync(cancellationToken);
        return Compatibility(environment, settings, modelId, traits, Installed(modelId));
    }

    private static EmbeddingModelCompatibility Compatibility(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, string modelId,
        EmbeddingModelTraits traits, bool installed) => new()
    {
        ModelId = modelId, Installed = installed, DownloadBytes = traits.Bytes, CpuMemoryBytes = 2 * traits.Bytes,
        GpuMemoryBytes = EmbeddingHardwareResolver.GpuMemoryNeeded(traits.Bytes), GpuRecommended = traits.GpuRecommended,
        WithDefault = EmbeddingHardwareResolver.Resolve(environment, settings.Default, EmbeddingDeviceSource.Default, modelId, traits),
        Options = EmbeddingHardwareResolver.Options(environment, modelId, traits),
    };

    private bool Installed(string modelId)
    {
        try { return downloads.GetState(modelId).Installed; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Sets the default of all local embedding models ("auto", "cpu" or "gpu:&lt;id&gt;").</summary>
    public async Task<EmbeddingHardwareChangeResult> SetDefaultAsync(AccessScope scope, string? device, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var choice = EmbeddingDeviceChoices.Normalize(device) ?? throw Invalid("device", ServiceMessages.EmbeddingDeviceInvalid);
        var settings = await store.GetAsync(cancellationToken);
        var name = await ValidateAsync(choice, null, settings.Default, settings.DefaultDeviceName, "device", cancellationToken);
        var (previous, saved) = await store.UpdateAsync(current => current with { Default = choice, DefaultDeviceName = name }, scope.DisplayName, cancellationToken);
        var changed = previous.Default != saved.Default;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.default-changed", Target = "embeddings",
                Details = $"{Describe(previous.Default, previous.DefaultDeviceName)} → {Describe(saved.Default, saved.DefaultDeviceName)}",
            }, cancellationToken);
        }
        return new EmbeddingHardwareChangeResult
        {
            Device = saved.Default, DeviceName = saved.DefaultDeviceName, Changed = changed,
            Applies = !changed ? EmbeddingHardwareApplies.Unchanged : await AppliesAsync(previous, saved, null, cancellationToken),
        };
    }

    /// <summary>Sets one local profile's own choice; null follows the default.</summary>
    public async Task<EmbeddingHardwareChangeResult> SetProfileAsync(AccessScope scope, string profileId, string? device, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var choice = EmbeddingDeviceChoices.Normalize(device);
        var settings = await store.GetAsync(cancellationToken);
        var stored = settings.Profiles.GetValueOrDefault(profile.Id);
        string? name = null;
        if (choice is not null) name = await ValidateAsync(choice, profile.Model, stored?.Device, stored?.DeviceName, "device", cancellationToken);
        var (previous, saved) = await store.UpdateAsync(current =>
        {
            var own = new Dictionary<string, EmbeddingDeviceSetting>(current.Profiles, StringComparer.Ordinal);
            if (choice is null) own.Remove(profile.Id);
            else own[profile.Id] = new EmbeddingDeviceSetting { Device = choice, DeviceName = name };
            return current with { Profiles = own };
        }, scope.DisplayName, cancellationToken);
        var before = previous.Profiles.GetValueOrDefault(profile.Id);
        var after = saved.Profiles.GetValueOrDefault(profile.Id);
        var changed = before?.Device != after?.Device;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.profile-changed", Target = profile.Id,
                Details = $"{Describe(before?.Device, before?.DeviceName)} → {Describe(after?.Device, after?.DeviceName)}",
            }, cancellationToken);
        }
        return new EmbeddingHardwareChangeResult
        {
            Device = after?.Device, DeviceName = after?.DeviceName, Changed = changed,
            Applies = !changed ? EmbeddingHardwareApplies.Unchanged : await AppliesAsync(previous, saved, profile.Id, cancellationToken),
        };
    }

    /// <summary>
    /// Unloads the model of a local profile and frees its memory (its ONNX Runtime sessions; audited <c>embedding-profile.model-unloaded</c>
    /// with where it ran): calls that run now finish first, and the next use loads it again where it is planned. A model that is not loaded
    /// stays so (<see cref="EmbeddingUnloadResult.Unloaded"/> false, still audited).
    /// </summary>
    public async Task<EmbeddingUnloadResult> UnloadAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var model = MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as IResidentEmbeddingModel;
        var unload = model?.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo
        {
            Kind = EmbeddingUnloadKinds.Manual, At = DateTimeOffset.UtcNow, Actor = scope.DisplayName,
        }, OnlyIdle: false));
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.model-unloaded", Target = profile.Id,
            Details = unload is not null ? $"{profile.Model}: loaded, {unload.Was} → not loaded" : $"{profile.Model}: not loaded → not loaded (nothing to unload)",
        }, cancellationToken);
        return new EmbeddingUnloadResult { ProfileId = profile.Id, Unloaded = unload is not null, Was = unload?.Was };
    }

    /// <summary>
    /// Cancels the load of a local profile's model (audited <c>embedding-profile.model-load-cancelled</c>: who, how long it had loaded,
    /// loading → not loaded): the calls waiting for it stop at once, and the sessions it created are disposed as soon as ONNX Runtime returns
    /// from creating the current one (waited for at most a second here, else in the background). The next use loads the model again.
    /// A model that is not loading stays as it is (<see cref="EmbeddingCancelLoadResult.Cancelled"/> false, still audited).
    /// </summary>
    public async Task<EmbeddingCancelLoadResult> CancelLoadAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var model = MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as IResidentEmbeddingModel;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var cancel = model?.CancelLoad(scope.DisplayName);
        var released = false;
        int? releaseMs = null;
        if (cancel is not null)
        {
            try
            {
                await cancel.Released.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None);
                released = true;
                releaseMs = (int)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
            catch (TimeoutException)
            {
                // ONNX Runtime is still creating a session: it is disposed in the background when it returns.
            }
            services?.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "embedding.load-cancelled");
        }
        var loadedFor = cancel?.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.model-load-cancelled", Target = profile.Id,
            Details = cancel is null ? $"{profile.Model}: not loading (nothing to cancel)"
                : $"{profile.Model}: loading ({loadedFor} s) → not loaded; " + (released ? $"its memory released in {releaseMs} ms" : "its session is released when ONNX Runtime returns"),
        }, cancellationToken);
        return new EmbeddingCancelLoadResult
        {
            ProfileId = profile.Id, Cancelled = cancel is not null, Released = released, ReleaseMilliseconds = releaseMs, LoadedSeconds = cancel?.Elapsed.TotalSeconds,
        };
    }

    /// <summary>Forgets the own choice of a deleted profile (a new profile with the same id starts with the default).</summary>
    public async Task ForgetProfileAsync(string profileId, string actor, CancellationToken cancellationToken)
    {
        if ((await store.GetAsync(cancellationToken)).For(profileId) is null) return;
        await store.UpdateAsync(current => current with
        {
            Profiles = current.Profiles.Where(p => p.Key != profileId).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        }, actor, cancellationToken);
    }

    /// <summary>Whether a loaded model moves to other hardware (it is then reloaded at its next call) or the change waits for the next use.</summary>
    private async Task<string> AppliesAsync(EmbeddingHardwareSettings previous, EmbeddingHardwareSettings saved, string? onlyProfile, CancellationToken cancellationToken)
    {
        var environment = await probe.GetAsync(false, cancellationToken);
        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            if (!IsLocal(profile) || (onlyProfile is not null && profile.Id != onlyProfile)) continue;
            if (MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) is not OnnxEmbeddingProvider { Execution.Loaded: true }) continue;
            var before = EmbeddingHardwareResolver.Resolve(environment, previous, profile.Id, profile.Model).PlacementKey;
            var after = EmbeddingHardwareResolver.Resolve(environment, saved, profile.Id, profile.Model).PlacementKey;
            if (before != after) return EmbeddingHardwareApplies.Reload;
        }
        return EmbeddingHardwareApplies.NextUse;
    }

    /// <summary>
    /// Checks a choice against the build, the configuration, the detected GPUs and (for a profile) the model: only options that can work
    /// are accepted. Returns the GPU's name for a GPU choice.
    /// </summary>
    private async Task<string?> ValidateAsync(string choice, string? model, string? stored, string? storedName, string field, CancellationToken cancellationToken)
    {
        if (!EmbeddingDeviceChoices.IsValid(choice)) throw Invalid(field, ServiceMessages.EmbeddingDeviceInvalid);
        if (EmbeddingDeviceChoices.DeviceIdOf(choice) is not { } id) return null;
        var environment = await probe.GetAsync(false, cancellationToken);
        if (environment.Gpus.FirstOrDefault(g => g.StableId == id) is { } gpu)
        {
            if (!environment.GpuSelectable) throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingGpuUnavailable, EmbeddingHardwareReasons.Describe(UnavailableReason(environment))));
            if (EmbeddingHardwareResolver.Options(environment, model).FirstOrDefault(o => o.Choice == choice) is { Enabled: false, Reason: { } reason })
                throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingGpuUnavailable, EmbeddingHardwareReasons.Describe(reason)));
            return gpu.Name;
        }
        // A chosen GPU that is missing now (removed, not detected) may stay chosen; it cannot be chosen anew.
        if (choice == stored) return storedName;
        if (!environment.GpuSelectable) throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingGpuUnavailable, EmbeddingHardwareReasons.Describe(UnavailableReason(environment))));
        throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingDeviceNotDetected, id));
    }

    /// <summary>
    /// Linux without a Vulkan GPU: the Vulkan driver is to be installed, unless the machine has an NVIDIA GPU the driver lists (NVML) and Vulkan does
    /// not (a compute-only container, WSL 2, a host without the NVIDIA Vulkan driver): that GPU is not missing a generic Vulkan driver, and the hint
    /// is the NVIDIA one (<see cref="EmbeddingHardwareEnvironment.NvidiaVulkanReason"/>: graphics capability, WSL 2, the host's driver package).
    /// </summary>
    internal static bool NeedsVulkanDriver(bool linux, bool hasVulkanGpu, bool nvidiaOnlyThroughDriver = false) => linux && !hasVulkanGpu && !nvidiaOnlyThroughDriver;

    private static string? UnavailableReason(EmbeddingHardwareEnvironment environment) =>
        environment.GpuUnsupported ?? (environment.Configured == EmbeddingAcceleration.Cpu ? EmbeddingHardwareReasons.ConfigurationCpu
            : environment.Gpus.Count == 0 ? EmbeddingHardwareReasons.NoDevice : null);

    private static bool IsLocal(EmbeddingProfile profile) => string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase);

    private static string Describe(string? choice, string? name) => choice switch
    {
        null => "default",
        _ when EmbeddingDeviceChoices.DeviceIdOf(choice) is not null && name is { Length: > 0 } => $"{choice} ({name})",
        _ => choice,
    };

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.EmbeddingHardwareAdminOnly);
    }

    private static ValidationException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
