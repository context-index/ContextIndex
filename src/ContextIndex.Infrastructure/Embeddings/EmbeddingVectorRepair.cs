// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Vectors embedded on a fallback device under the policy <see cref="EmbeddingFallbackPolicies.ContinueAndMark"/>: the text hashes per model key,
/// in append-only files under <c>&lt;data&gt;/embeddings/vector-marks</c> (one per model key, named by its hash; the first line is the key). They
/// survive restarts; when the original device is back the vectors are deleted and embedded again there. Without a data directory (tests) the
/// marks live in memory. Thread-safe.
/// </summary>
public sealed class EmbeddingVectorMarks(IDataPaths? paths = null)
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, HashSet<string>> cache = new(StringComparer.Ordinal);
    private string? Directory => paths is null ? null : Path.Combine(paths.DataDirectory, "embeddings", "vector-marks");

    public void Add(string modelKey, IEnumerable<string> textHashes)
    {
        lock (gate)
        {
            var set = Load(modelKey);
            var added = textHashes.Where(set.Add).ToList();
            if (added.Count == 0 || Directory is not { } directory) return;
            System.IO.Directory.CreateDirectory(directory);
            var file = FileOf(modelKey);
            var header = File.Exists(file) ? "" : "# " + modelKey + "\n";
            File.AppendAllText(file, header + string.Join('\n', added) + "\n");
        }
    }

    public IReadOnlyCollection<string> Read(string modelKey)
    {
        lock (gate) return Load(modelKey).ToList();
    }

    public int Count(string modelKey)
    {
        lock (gate) return Load(modelKey).Count;
    }

    /// <summary>Model keys with marks (also from earlier processes).</summary>
    public IReadOnlyList<string> Keys()
    {
        lock (gate)
        {
            if (Directory is { } directory && System.IO.Directory.Exists(directory))
                foreach (var file in System.IO.Directory.EnumerateFiles(directory, "*.marks"))
                {
                    using var reader = new StreamReader(file);
                    if (reader.ReadLine() is { } first && first.StartsWith("# ", StringComparison.Ordinal)) Load(first[2..]);
                }
            return cache.Where(c => c.Value.Count > 0).Select(c => c.Key).ToList();
        }
    }

    /// <summary>Forgets the marks of these hashes (their vectors were deleted).</summary>
    public void Remove(string modelKey, IReadOnlyCollection<string> textHashes)
    {
        lock (gate)
        {
            var set = Load(modelKey);
            set.ExceptWith(textHashes);
            if (Directory is null) return;
            var file = FileOf(modelKey);
            if (set.Count == 0) File.Delete(file);
            else File.WriteAllText(file, "# " + modelKey + "\n" + string.Join('\n', set) + "\n");
        }
    }

    private HashSet<string> Load(string modelKey)
    {
        if (cache.TryGetValue(modelKey, out var set)) return set;
        set = new HashSet<string>(StringComparer.Ordinal);
        if (Directory is not null && File.Exists(FileOf(modelKey)))
            foreach (var line in File.ReadLines(FileOf(modelKey)))
                if (line.Length > 0 && !line.StartsWith('#')) set.Add(line.Trim());
        cache[modelKey] = set;
        return set;
    }

    private string FileOf(string modelKey) =>
        Path.Combine(Directory!, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(modelKey)))[..24] + ".marks");
}

/// <summary>Where a loaded model's passages stand with respect to its vector space (the hardware page and the indexing run page show it).</summary>
public sealed record EmbeddingGuardState
{
    /// <summary><see cref="EmbeddingGuardAction"/> of the current sessions.</summary>
    public EmbeddingGuardAction Action { get; init; }
    /// <summary><see cref="EmbeddingGuardReasons"/>.</summary>
    public string Reason { get; init; } = EmbeddingGuardReasons.SameDevice;
    /// <summary>The policy applied, for a paused, marking or switching model.</summary>
    public string? Policy { get; init; }
    /// <summary>The device the model runs on (<see cref="EmbeddingDevices"/>).</summary>
    public string Device { get; init; } = EmbeddingDevices.Cpu;
    public string? DeviceName { get; init; }
    /// <summary>The device whose vectors the space holds.</summary>
    public string ReferenceDevice { get; init; } = EmbeddingDevices.Cpu;
    public string? ReferenceDeviceName { get; init; }
    public double? MinCosine { get; init; }
    public DateTimeOffset Since { get; init; }
    /// <summary>The driver of <see cref="Device"/> when the model loaded (a driver update while it is loaded reloads it).</summary>
    public string? Driver { get; init; }
    /// <summary><see cref="EmbeddingProbeChanges"/>: what changed since the space's vectors were made (a drift), else null.</summary>
    public string? Change { get; init; }
    /// <summary>Passages are refused (paused, or the space is being switched).</summary>
    public bool Paused => Action is EmbeddingGuardAction.Pause or EmbeddingGuardAction.SwitchSpace;
}

//// <summary>
/// Keeps the vector spaces whole (every 30 seconds): a model whose passages are paused, or which marks vectors on a fallback device, is moved
/// back to the device that made its space's vectors as soon as that device is usable again (it is unloaded, so its next call loads it there);
/// marked vectors are then deleted, so the next indexing run embeds them again on that device; the projects of the profile get an indexing run
/// queued. It also runs the spot checks of the loaded models (<see cref="EmbeddingHardwareSettings.SpotCheckHours"/>), reloads a model whose
/// GPU driver changed while it was loaded (checked hourly; the load measures the probes again), and watches every space for a device that is
/// gone or a data folder that moved to another machine (<see cref="EmbeddingVectorGuard.Watch"/>; every 10 minutes): the administrators are
/// then asked for a decision. Every step is audited (actor system).
/// </summary>
public sealed class EmbeddingVectorSpaceService(IServiceProvider services, IServiceScopeFactory scopes, ILogger<EmbeddingVectorSpaceService> logger,
    TimeProvider? time = null) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    /// <summary>How often the GPU drivers are compared with the ones the loaded models were loaded with.</summary>
    internal static readonly TimeSpan DriverInterval = TimeSpan.FromHours(1);
    /// <summary>How often the spaces are watched for a missing device or another machine.</summary>
    internal static readonly TimeSpan WatchInterval = TimeSpan.FromMinutes(10);
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private DateTimeOffset? lastDriverCheck;
    private DateTimeOffset? lastWatch;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Checking the embedding vector spaces failed"); }
        }
    }

    /// <summary>One check (tests call it directly).</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        if (services.GetService<EmbeddingService>() is not { } embeddings) return;
        var marks = services.GetService<EmbeddingVectorMarks>();
        var now = clock.GetUtcNow();
        if (lastDriverCheck is null || now - lastDriverCheck >= DriverInterval)
        {
            lastDriverCheck = now;
            await CheckDriversAsync(embeddings, cancellationToken);
        }
        foreach (var (profileId, model) in embeddings.ResidentModels())
        {
            if (model is not OnnxEmbeddingProvider provider || provider.GuardState is not { } state) continue;
            // A device whose own vectors drifted (new driver, runtime or machine) does not come back by waiting: the administrators decide.
            if (state.Action is EmbeddingGuardAction.Pause or EmbeddingGuardAction.ProceedAndMark && state.Reason != EmbeddingGuardReasons.Drifted
                && await provider.TryResumeAsync(cancellationToken))
            {
                await AuditAsync("embedding-hardware.resumed", profileId,
                    $"{provider.Model}: {Describe(state.Device, state.DeviceName)} → {Describe(state.ReferenceDevice, state.ReferenceDeviceName)} (the device that made the vectors is back)",
                    cancellationToken);
                services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "embedding.resumed");
                await QueueProjectsAsync(profileId, cancellationToken);
                continue;
            }
            // The periodic spot check of a loaded model that proceeds (a paused one is checked when it loads again).
            if (state.Action == EmbeddingGuardAction.Proceed && services.GetService<EmbeddingVectorGuard>() is { } guard && guard.SpotCheckDue(provider.ModelKey)
                && provider.Residency is { Loaded: true, InUse: false })
                await Task.Run(() => provider.SpotCheck(), cancellationToken);
        }
        if (lastWatch is null || now - lastWatch >= WatchInterval)
        {
            lastWatch = now;
            await WatchAsync(cancellationToken);
        }
        if (marks is null) return;
        foreach (var key in marks.Keys())
        {
            // Repaired only when the provider of that space runs on its reference device again (or one whose vectors match).
            var provider = embeddings.ResidentModels().Select(m => m.Model).OfType<OnnxEmbeddingProvider>().FirstOrDefault(p => p.ModelKey == key);
            if (provider?.GuardState is not { Action: EmbeddingGuardAction.Proceed } || !provider.Residency.Loaded) continue;
            var hashes = marks.Read(key);
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IKnowledgeStore>() is not IEmbeddingVectorRepair repair) return;
            var deleted = await repair.DeleteEmbeddingsAsync(key, hashes, cancellationToken);
            marks.Remove(key, hashes);
            var profileId = embeddings.ResidentModels().FirstOrDefault(m => ReferenceEquals(m.Model, provider)).ProfileId;
            await AuditAsync("embedding-hardware.vectors-repaired", profileId ?? key,
                $"{key}: {hashes.Count} vectors made on a fallback device marked → {deleted} deleted for re-embedding on {Describe(provider.GuardState.ReferenceDevice, provider.GuardState.ReferenceDeviceName)}",
                cancellationToken);
            if (profileId is not null) await QueueProjectsAsync(profileId, cancellationToken);
        }
    }

    /// <summary>
    /// A GPU whose driver changed while a model was loaded on it (DXGI reports another user-mode driver version): the hardware is detected
    /// again and the model unloaded, so that its next use loads it with the new driver - which measures the probe texts again and compares them
    /// with the vectors its space holds.
    /// </summary>
    internal async Task CheckDriversAsync(EmbeddingService embeddings, CancellationToken cancellationToken)
    {
        var resident = embeddings.ResidentModels().Where(m => m.Model is OnnxEmbeddingProvider { GuardState: { } state } && !EmbeddingDevices.IsCpu(state.Device)).ToList();
        if (resident.Count == 0 || services.GetService<EmbeddingHardwareProbe>() is not { } probe || services.GetService<IEmbeddingDeviceIdentities>() is not { } identities) return;
        var before = resident.ToDictionary(m => m.ProfileId, m => ((OnnxEmbeddingProvider)m.Model).GuardState!);
        // The adapters are enumerated again; the identities then read the new drivers.
        await probe.GetAsync(refresh: true, cancellationToken);
        foreach (var (profileId, model) in resident)
        {
            var state = before[profileId];
            var driver = identities.Driver(state.Device);
            if (driver is null || state.Driver is null || driver == state.Driver) continue;
            var provider = (OnnxEmbeddingProvider)model;
            var unloaded = provider.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo
            {
                Kind = EmbeddingUnloadKinds.DriverChanged, At = clock.GetUtcNow(), DeviceName = state.DeviceName,
            }, OnlyIdle: false));
            services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "embedding.driver-changed");
            await AuditAsync("embedding-hardware.reprobed", profileId,
                $"{provider.ModelKey}: the driver of {Describe(state.Device, state.DeviceName)} changed (driver {state.Driver} → {driver}); " +
                (unloaded is null ? "the model was not loaded any more" : "the model was unloaded and measures the probe texts again at its next use"), cancellationToken);
        }
    }

    /// <summary>
    /// Watches the spaces of the local profiles (<see cref="EmbeddingVectorGuard.Watch"/>) and audits and notifies every decision it raises:
    /// the device that made a space's vectors is not on this machine (the data folder moved) or has been missing for the configured days.
    /// </summary>
    internal async Task WatchAsync(CancellationToken cancellationToken)
    {
        if (services.GetService<EmbeddingVectorGuard>() is not { } guard || services.GetService<IEmbeddingDevicePlanner>() is not { } planner) return;
        await guard.Store.GetAsync(cancellationToken);
        if (services.GetService<EmbeddingHardwareProbe>() is { } probe) await probe.GetAsync(false, cancellationToken);
        IReadOnlyList<EmbeddingProfile> profiles;
        await using (var scope = scopes.CreateAsyncScope())
        {
            if (scope.ServiceProvider.GetService<IEmbeddingProfileStore>() is not { } store) return;
            profiles = (await store.ListAsync(cancellationToken)).Where(p => p.Enabled && string.Equals(p.Provider, "onnx", StringComparison.OrdinalIgnoreCase)).ToList();
        }
        foreach (var raised in guard.Watch(profiles, planner.AvailableDevices()))
            await DecisionRaisedAsync(raised.Profile, raised.Space, raised.Kind, cancellationToken);
    }

    /// <summary>Audits (<c>embedding-hardware.device-gone</c> or <c>embedding-hardware.machine-changed</c>), counts and notifies a raised decision.</summary>
    internal async Task DecisionRaisedAsync(EmbeddingProfile profile, EmbeddingVectorSpaceRecord space, string kind, CancellationToken cancellationToken)
    {
        var device = Describe(space.ReferenceDevice, space.ReferenceDeviceName);
        services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "embedding.decision-raised." + kind);
        await AuditAsync(kind == EmbeddingVectorSpaceDecisionKinds.MachineChanged ? "embedding-hardware.machine-changed" : "embedding-hardware.device-gone", profile.Id,
            kind == EmbeddingVectorSpaceDecisionKinds.MachineChanged
                ? $"{space.ModelKey}: the vectors were made by {device} on another machine (machine {space.Machine ?? "unknown"}), which is not here; decision asked: re-embed here, continue and mark, or keep waiting"
                : $"{space.ModelKey}: {device}, which made the vectors, has been missing since {space.ReferenceMissingSince:yyyy-MM-dd HH:mm} UTC; decision asked: re-embed here, continue and mark, or keep waiting",
            cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<INotificationPublisher>() is { } publisher)
            await publisher.PublishAsync(new NotificationEvent
            {
                Type = NotificationEventTypes.EmbeddingDecisionNeeded, Severity = NotificationSeverity.Warning,
                Title = $"The device that made the vectors of '{profile.DisplayName}' is not available",
                Body = $"{device} made these vectors and is not available on this machine. Decide on the Hardware tab: re-embed here (the old vectors are kept " +
                       "for 30 days), continue and mark, or keep waiting.",
                Arguments = [profile.DisplayName, device], Link = "/admin/models", DedupKey = $"{NotificationEventTypes.EmbeddingDecisionNeeded}|{space.ModelKey}|{kind}",
                Data = new Dictionary<string, string>(StringComparer.Ordinal) { ["model"] = profile.Model, ["kind"] = kind },
            }, cancellationToken);
    }

    /// <summary>Queues an indexing run (only the pending vectors are embedded) for every project that uses the profile.</summary>
    internal async Task QueueProjectsAsync(string profileId, CancellationToken cancellationToken)
    {
        if (services.GetService<IIndexingCoordinator>() is not { } coordinator) return;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var profile = await db.EmbeddingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == profileId, cancellationToken);
        if (profile is null) return;
        var projects = await db.Projects.AsNoTracking()
            .Where(p => p.EmbeddingProfileId == profileId || (profile.IsDefault && p.EmbeddingProfileId == null))
            .Select(p => p.Id).ToListAsync(cancellationToken);
        foreach (var project in projects)
        {
            try { await coordinator.EnqueueAsync(project, IndexTrigger.ConfigurationChange, false, "system", cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                logger.LogWarning(ex, "Queuing an indexing run of {Project} after the embedding device came back failed", project);
            }
        }
    }

    private async Task AuditAsync(string action, string target, string details, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent { Actor = "system", Action = action, Target = target, Details = details.Length > 1000 ? details[..1000] : details },
                cancellationToken);
        if (action == "embedding-hardware.resumed" && scope.ServiceProvider.GetService<INotificationPublisher>() is { } publisher)
            await publisher.PublishAsync(new NotificationEvent
            {
                Type = NotificationEventTypes.EmbeddingResumed, Severity = NotificationSeverity.Info, Title = $"Embedding resumed for '{target}'",
                Body = "The device that made the vectors is back; the pending chunks are embedded now.", Arguments = [target], Link = "/admin/models",
                DedupKey = $"{NotificationEventTypes.EmbeddingResumed}|{target}|{clock.GetUtcNow().UtcTicks}",
            }, cancellationToken);
    }

    internal static string Describe(string device, string? name) => EmbeddingDevices.IsCpu(device) ? "CPU" : name is { Length: > 0 } n ? $"GPU {n}" : device;

    /// <summary>What changed (English, for logs, audit entries and the paused message).</summary>
    internal static string DescribeChange(string? change) => change switch
    {
        EmbeddingProbeChanges.Machine => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ChangeMachine),
        EmbeddingProbeChanges.Os => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ChangeOs),
        EmbeddingProbeChanges.Driver => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ChangeDriver),
        EmbeddingProbeChanges.Runtime => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ChangeRuntime),
        EmbeddingProbeChanges.ProbeVersion => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ChangeProbe),
        _ => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ChangeVectors),
    };
}
