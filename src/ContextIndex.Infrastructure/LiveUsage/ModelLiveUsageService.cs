// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.LiveUsage;

/// <summary>Where a model runs: the CPU, one GPU, or another server.</summary>
public static class LiveDeviceKinds
{
    public const string Cpu = "cpu";
    public const string Gpu = "gpu";
    /// <summary>Another server (Ollama, an OpenAI-compatible endpoint, a plugin's provider): its hardware is not visible here.</summary>
    public const string Server = "server";
}

/// <summary>The device of a model on its live card.</summary>
public sealed record LiveDevice
{
    /// <summary><see cref="LiveDeviceKinds"/>.</summary>
    public required string Kind { get; init; }
    /// <summary>The GPU's name (null for the CPU and a server).</summary>
    public string? Name { get; init; }
    /// <summary><see cref="GpuVendors"/> of a GPU.</summary>
    public string? Vendor { get; init; }
    /// <summary>The model is loaded there now (false: where it will be loaded at its next use).</summary>
    public bool Loaded { get; init; }
    /// <summary>CPU threads of a model on the CPU, when known.</summary>
    public int? Threads { get; init; }
    /// <summary>The provider of a model on another server (ollama, openai-compatible, a plugin's id).</summary>
    public string? Provider { get; init; }
    public GpuIdentity? Gpu { get; init; }
}

/// <summary>The ContextIndex process and the host from the latest system monitor sample (null values: not reported on this system).</summary>
public sealed record LiveSystem
{
    public double? ProcessCpuPercent { get; init; }
    public long? ProcessWorkingSetBytes { get; init; }
    public double? HostCpuPercent { get; init; }
    public DateTimeOffset? SampledAt { get; init; }
    /// <summary><see cref="LiveUnavailableReasons.MonitoringOff"/> without samples (or older than a minute).</summary>
    public string? Unavailable { get; init; }
}

/// <summary>One embedding profile right now: whether it works, for whom, where it runs and what that device does.</summary>
public sealed record LiveEmbeddingUsage
{
    public required string ProfileId { get; init; }
    public required string DisplayName { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    /// <summary>The built-in ONNX provider: the model runs in this process.</summary>
    public bool Local { get; init; }
    public bool Enabled { get; init; }
    public bool IsDefault { get; init; }
    /// <summary>The running index runs of the projects that use this profile (own choice or the default).</summary>
    public LiveIndexing Indexing { get; init; } = LiveIndexing.None;
    public EmbeddingActivitySnapshot Activity { get; init; } = EmbeddingActivitySnapshot.Idle;
    /// <summary>Indexing with it, embedding passages, or a search query within the last <see cref="ModelLiveUsageService.QueryWindow"/>.</summary>
    public bool InUse { get; init; }
    /// <summary>A search query was embedded recently.</summary>
    public bool Searching { get; init; }
    public required LiveDevice Device { get; init; }
    /// <summary>The live figures of its GPU (null: see <see cref="GpuUnavailable"/>).</summary>
    public GpuMetrics? Gpu { get; init; }
    /// <summary><see cref="LiveUnavailableReasons"/> when the model is on a GPU whose figures cannot be shown.</summary>
    public string? GpuUnavailable { get; init; }
    /// <summary>Estimated memory of the model (an estimate from its files, not a measurement); null when unknown.</summary>
    public long? ModelMemoryBytes { get; init; }
    /// <summary>What the projects that index with it write into their databases now.</summary>
    public KnowledgeWriteRate Writes { get; init; }
    /// <summary>The last unload of a local model in this process (manual, after its idle time, or to free a GPU for a chat model), else null.</summary>
    public EmbeddingUnloadInfo? LastUnload { get; init; }
    /// <summary>When the idle unload will unload the loaded, unused local model (null: not loaded, in use, or idle unload off).</summary>
    public DateTimeOffset? UnloadsAt { get; init; }
    /// <summary>The idle time that applies to local models (0: never).</summary>
    public int IdleUnloadMinutes { get; init; }
    /// <summary>
    /// Why a loaded local model runs on the CPU although a GPU was planned (<see cref="EmbeddingHardwareReasons"/>, e.g.
    /// <see cref="EmbeddingHardwareReasons.GpuChatMemory"/>), else null.
    /// </summary>
    public string? CpuReason { get; init; }
}

/// <summary>Everything the live model cards show at one moment (built from in-memory sources only: no database query per tick).</summary>
public sealed record LiveUsageSnapshot
{
    public DateTimeOffset At { get; init; }
    /// <summary>Something is in use (indexing, embedding, a recent query, a chat answer): live views keep ticking; otherwise they stop.</summary>
    public bool Active { get; init; }
    /// <summary>All running index runs.</summary>
    public LiveIndexing Indexing { get; init; } = LiveIndexing.None;
    public LiveSystem System { get; init; } = new();
    /// <summary>All knowledge database writes now.</summary>
    public KnowledgeWriteRate Writes { get; init; }
    /// <summary>The system monitor's GPUs of the latest sample.</summary>
    public IReadOnlyList<GpuMetrics> Gpus { get; init; } = [];
    /// <summary>The chat runtime's GPUs (Vulkan) with their ids, to find a chat model's GPU among <see cref="Gpus"/>.</summary>
    public IReadOnlyList<GpuDevice> ChatDevices { get; init; } = [];
    public IReadOnlyList<LiveEmbeddingUsage> Embeddings { get; init; } = [];
    /// <summary>Chat answers generating now and questions waiting (all models).</summary>
    public int ChatRunning { get; init; }
    public int ChatQueued { get; init; }

    /// <summary>
    /// The snapshot as <paramref name="caller"/> may see it: the project ids of the running runs only of projects the caller may read (other
    /// users' personal projects stay hidden, also from administrators). The run counts and progress stay: they are the server's load. The
    /// snapshot of <see cref="ModelLiveUsageService"/> is shared by all callers, so everything that hands it to a user goes through this.
    /// </summary>
    public LiveUsageSnapshot VisibleTo(AccessScope caller)
    {
        LiveIndexing Visible(LiveIndexing indexing) => indexing with { ProjectIds = [.. indexing.ProjectIds.Where(caller.CanRead)] };
        return this with { Indexing = Visible(Indexing), Embeddings = [.. Embeddings.Select(e => e with { Indexing = Visible(e.Indexing) })] };
    }

    public LiveEmbeddingUsage? Embedding(string profileId) => Embeddings.FirstOrDefault(e => e.ProfileId == profileId);

    /// <summary>The profiles that use <paramref name="model"/> (a catalog card).</summary>
    public IReadOnlyList<LiveEmbeddingUsage> EmbeddingsOfModel(string model) =>
        Embeddings.Where(e => e.Local && string.Equals(e.Model, model, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The GPU of a chat model's placement (its stable device id, else its name) and its live figures.</summary>
    public (LiveDevice Device, GpuMatch Match) ChatGpu(string? deviceId, string? deviceName, bool loaded = true)
    {
        var device = deviceId is { Length: > 0 } id ? ChatDevices.FirstOrDefault(d => d.StableId == id) : null;
        device ??= deviceName is { Length: > 0 } name && ChatDevices.Count(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) == 1
            ? ChatDevices.First(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) : null;
        var identity = device is not null ? GpuIdentity.Of(device) : new GpuIdentity(deviceName);
        var live = new LiveDevice { Kind = LiveDeviceKinds.Gpu, Name = device?.Name ?? deviceName, Vendor = identity.Vendor, Loaded = loaded, Gpu = identity };
        if (System.Unavailable is { } off) return (live, GpuMatch.None(off));
        return (live, LiveGpuMatcher.Match(identity, Gpus));
    }
}

/// <summary>
/// The live state of the models for their cards (Administration › Embedding models and AI models): which embedding profile is indexing or
/// answering search queries, where each model runs, the load of that GPU, the process's CPU and memory, the database write speed and the
/// combined progress of all running indexing. Built only from what is already in memory - the system monitor's latest sample, the indexing
/// progress, the embedding calls in flight, the write meter, the loaded providers and the chat runtime's counters; the profiles, the hardware
/// choices and the projects' profiles are read from the database at most every <see cref="CatalogRefresh"/>. One snapshot is shared by every
/// circuit for <see cref="ShareFor"/>.
/// </summary>
public sealed class ModelLiveUsageService(
    IServiceScopeFactory scopes, IIndexProgressTracker progress, EmbeddingActivity activity, EmbeddingService embeddings, EmbeddingHardwareProbe hardware,
    EmbeddingHardwareStore hardwareStore, ModelDownloadService downloads, ILogger<ModelLiveUsageService> logger, ResourceMonitor? monitor = null,
    KnowledgeWriteMeter? writes = null, IGpuProbe? gpuProbe = null, ChatModelRuntime? chat = null, TimeProvider? time = null,
    ContextIndex.Infrastructure.Configuration.ContextIndexOptions? options = null)
{
    /// <summary>A search query counts as "in use" for this long (a query takes milliseconds).</summary>
    public static readonly TimeSpan QueryWindow = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan CatalogRefresh = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ShareFor = TimeSpan.FromMilliseconds(750);
    /// <summary>A sample older than this counts as no sample (monitoring stopped).</summary>
    public static readonly TimeSpan SampleMaxAge = TimeSpan.FromMinutes(1);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly SemaphoreSlim gate = new(1, 1);
    private LiveUsageSnapshot? last;
    private Catalog? catalog;

    private sealed record Catalog(DateTimeOffset At, IReadOnlyList<EmbeddingProfile> Profiles, EmbeddingHardwareSettings Hardware,
        IReadOnlyDictionary<string, string?> ProjectProfiles);

    /// <summary>The current snapshot (shared for <see cref="ShareFor"/>; a new one after that).</summary>
    /// <param name="notBefore">A shared snapshot older than this is not used (a live view that was woken by a change it must show).</param>
    public async Task<LiveUsageSnapshot> GetAsync(DateTimeOffset? notBefore = null, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        if (Volatile.Read(ref last) is { } shared && now - shared.At < ShareFor && (notBefore is null || shared.At >= notBefore)) return shared;
        await gate.WaitAsync(cancellationToken);
        try
        {
            now = clock.GetUtcNow();
            if (last is { } again && now - again.At < ShareFor && (notBefore is null || again.At >= notBefore)) return again;
            var built = await BuildAsync(now, cancellationToken);
            Volatile.Write(ref last, built);
            return built;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Forgets the shared snapshot and the cached profiles (after a profile or hardware change).</summary>
    public void Invalidate()
    {
        Volatile.Write(ref last, null);
        catalog = null;
    }

    private async Task<LiveUsageSnapshot> BuildAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var runs = progress.Current;
        var sample = monitor?.Latest is { } latest && now - latest.Timestamp <= SampleMaxAge ? latest : null;
        var system = sample is null
            ? new LiveSystem { Unavailable = LiveUnavailableReasons.MonitoringOff }
            : new LiveSystem
            {
                ProcessCpuPercent = sample.Cpu.ProcessPercent, HostCpuPercent = sample.Cpu.HostPercent,
                ProcessWorkingSetBytes = sample.Memory.ProcessWorkingSetBytes > 0 ? sample.Memory.ProcessWorkingSetBytes : null, SampledAt = sample.Timestamp,
            };
        var gpus = sample?.Gpus ?? [];
        var chatDevices = gpuProbe?.Last?.Devices ?? [];
        var current = await CatalogAsync(now, runs.Select(r => r.ProjectId), cancellationToken);
        var environment = hardware.Last;
        if (environment is null && current.Profiles.Any(IsLocal))
        {
            try { environment = await hardware.GetAsync(false, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { logger.LogDebug(ex, "The embedding hardware is unknown"); }
        }

        var defaultProfile = current.Profiles.FirstOrDefault(p => p.IsDefault && p.Enabled)?.Id;
        var idleMinutes = current.Hardware.IdleMinutes(options?.Embeddings ?? new ContextIndex.Infrastructure.Configuration.EmbeddingOptions());
        var usages = new List<LiveEmbeddingUsage>(current.Profiles.Count);
        foreach (var profile in current.Profiles)
        {
            var mine = runs.Where(r => (current.ProjectProfiles.TryGetValue(r.ProjectId, out var own) ? own ?? defaultProfile : defaultProfile) == profile.Id).ToList();
            var indexing = LiveIndexing.Of(mine, now);
            var doing = activity.Of(profile.Id);
            var searching = doing.RecentQuery(now, QueryWindow);
            var local = IsLocal(profile);
            var residency = local && MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) is IResidentEmbeddingModel model ? model.Residency : EmbeddingResidency.None;
            var device = local ? LocalDevice(profile, environment, current.Hardware, chatDevices) : new LiveDevice { Kind = LiveDeviceKinds.Server, Provider = profile.Provider };
            var match = device.Kind != LiveDeviceKinds.Gpu ? null
                : system.Unavailable is { } off ? GpuMatch.None(off)
                : LiveGpuMatcher.Match(device.Gpu!, gpus);
            usages.Add(new LiveEmbeddingUsage
            {
                ProfileId = profile.Id, DisplayName = profile.DisplayName, Provider = profile.Provider, Model = profile.Model, Local = local, Enabled = profile.Enabled,
                IsDefault = profile.IsDefault, Indexing = indexing, Activity = doing, Searching = searching,
                InUse = profile.Enabled && (indexing.Running || doing.PassagesInFlight > 0 || searching),
                Device = device, Gpu = match?.Metrics, GpuUnavailable = match?.Unavailable,
                ModelMemoryBytes = local ? ModelMemory(profile, device) : null,
                Writes = writes?.Rate(indexing.ProjectIds) ?? KnowledgeWriteRate.None,
                LastUnload = residency.LastUnload, UnloadsAt = residency.UnloadsAt(idleMinutes), IdleUnloadMinutes = idleMinutes,
                CpuReason = residency is { Loaded: true, Execution.OnGpu: false, Plan.Gpu: not null } && EmbeddingHardwareReasons.IsFallback(residency.Execution.Reason)
                    ? residency.Execution.Reason : null,
            });
        }

        var load = chat?.Load;
        var all = LiveIndexing.Of(runs, now);
        return new LiveUsageSnapshot
        {
            At = now, Indexing = all, System = system, Writes = writes?.Rate() ?? KnowledgeWriteRate.None, Gpus = gpus, ChatDevices = chatDevices,
            Embeddings = usages, ChatRunning = load?.Active ?? 0, ChatQueued = load?.Waiting ?? 0,
            Active = all.Running || usages.Any(u => u.InUse) || activity.AnyInFlight || (load is { } l && (l.Active > 0 || l.Waiting > 0)),
        };
    }

    private static bool IsLocal(EmbeddingProfile profile) => string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a local model runs now (its loaded provider), else where it will be loaded (the plan from the hardware choices).</summary>
    private LiveDevice LocalDevice(EmbeddingProfile profile, EmbeddingHardwareEnvironment? environment, EmbeddingHardwareSettings settings, IReadOnlyList<GpuDevice> chatDevices)
    {
        if (MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) is OnnxEmbeddingProvider { Execution: { Loaded: true } execution })
        {
            if (!execution.OnGpu) return new LiveDevice { Kind = LiveDeviceKinds.Cpu, Loaded = true, Threads = execution.Threads > 0 ? execution.Threads : null };
            var adapter = environment?.Gpus.FirstOrDefault(g => g.AdapterIndex == execution.AdapterIndex);
            return Gpu(adapter, execution.DeviceName, true, chatDevices);
        }
        if (environment is null) return new LiveDevice { Kind = LiveDeviceKinds.Cpu };
        var plan = EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
        return plan.Gpu is { } gpu ? Gpu(gpu, gpu.Name, false, chatDevices) : new LiveDevice { Kind = LiveDeviceKinds.Cpu, Threads = environment.CpuThreads };
    }

    private static LiveDevice Gpu(EmbeddingGpu? gpu, string? name, bool loaded, IReadOnlyList<GpuDevice> chatDevices)
    {
        var vulkan = gpu?.VulkanIndex is { } index ? chatDevices.FirstOrDefault(d => d.Index == index) : null;
        var identity = new GpuIdentity(gpu?.Name ?? name, gpu?.VendorId ?? 0, gpu?.Luid ?? vulkan?.Luid, vulkan?.Uuid, vulkan?.PciAddress);
        return new LiveDevice { Kind = LiveDeviceKinds.Gpu, Name = identity.Name, Vendor = identity.Vendor, Loaded = loaded, Gpu = identity };
    }

    /// <summary>The model's estimated memory: on a GPU its GPU memory need, on the CPU twice its files (the session's weights and buffers).</summary>
    private long? ModelMemory(EmbeddingProfile profile, LiveDevice device)
    {
        long bytes = ModelCatalog.Find(profile.Model)?.TotalBytes ?? 0;
        if (bytes <= 0)
        {
            try { bytes = downloads.GetState(profile.Model).InstalledBytes; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { bytes = 0; }
        }
        if (bytes <= 0) return null;
        return device.Kind == LiveDeviceKinds.Gpu ? EmbeddingHardwareResolver.GpuMemoryNeeded(bytes) : 2 * bytes;
    }

    /// <summary>The profiles, hardware choices and the projects' own profiles (cached; read again when a running project is not known yet).</summary>
    private async Task<Catalog> CatalogAsync(DateTimeOffset now, IEnumerable<string> running, CancellationToken cancellationToken)
    {
        var known = catalog;
        if (known is not null && now - known.At < CatalogRefresh && running.All(known.ProjectProfiles.ContainsKey)) return known;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var profiles = await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().ListAsync(cancellationToken);
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var projects = await db.Projects.AsNoTracking().Select(p => new { p.Id, p.EmbeddingProfileId }).ToListAsync(cancellationToken);
            var settings = await hardwareStore.GetAsync(cancellationToken);
            known = new Catalog(now, profiles, settings, projects.ToDictionary(p => p.Id, p => p.EmbeddingProfileId, StringComparer.Ordinal));
            catalog = known;
            return known;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Reading the embedding profiles for the live model cards failed");
            return known ?? new Catalog(now, [], new EmbeddingHardwareSettings(), new Dictionary<string, string?>());
        }
    }
}
