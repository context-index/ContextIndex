// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Npu;
using Microsoft.Extensions.Logging;
using System.Runtime.InteropServices;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Device pools of the local ONNX runtime (<see cref="IEmbeddingDevicePoolSource"/>): for one embedding stage the model runs on several devices
/// at once - the CPU, each DirectML GPU, a prepared NPU - each with its own sessions, next to the provider's own placement (which keeps serving
/// queries). The device the provider is loaded on alone (one device, not a replica set) shares its sessions with the pool instead of loading
/// them twice; every other device loads its own. Before a device gets work its probe vectors are embedded and compared with the vector space's
/// reference (<see cref="EmbeddingVectorGuard"/>): below the consistency threshold it is refused with the reason.
/// <para>
/// A pool is kept for the next stage when it ends (the next index of the same model on the same devices reuses its sessions instead of loading
/// them again); it is freed when a stage asks for other devices or sessions, when the scheduler no longer plans a pool
/// (<see cref="ReleasePools"/>), when the model's own sessions are replaced or unloaded (an idle unload included), when one of its devices
/// failed, and when the provider is disposed.
/// </para>
/// </summary>
public sealed partial class OnnxEmbeddingProvider : IEmbeddingDevicePoolSource
{
    /// <summary>The CPU's id in device pools (the vector-space device id).</summary>
    public const string PoolCpuId = EmbeddingDevices.Cpu;

    public async Task<EmbeddingPoolCandidates> ListPoolDevicesAsync(CancellationToken cancellationToken)
    {
        var placement = await CurrentPlanAsync(cancellationToken);
        var guard = planner.Guard;
        var space = guard?.Space(profile.ModelKey);
        var threshold = planner.ConsistencyThreshold;
        var bytes = catalogModel?.TotalBytes ?? 0;
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, catalogModel?.MaxTokens ?? 8192);
        var reference = space?.ReferenceDevice ?? (Volatile.Read(ref current) is { } loaded ? DeviceOf(loaded) : placement.Device);
        EmbeddingPoolDevice WithConsistency(EmbeddingPoolDevice device)
        {
            if (device.Id == reference) return device with { Reference = true, MinCosine = 1, Consistent = true };
            var cosine = guard is null ? null : space is not null ? guard.CompareWithSpace(space, device.Id) : guard.Compare(profile.Model, device.Id, reference);
            return device with { MinCosine = cosine?.Min, Consistent = cosine is { } c ? c.Min >= threshold : null };
        }
        var devices = new List<EmbeddingPoolDevice>
        {
            WithConsistency(new EmbeddingPoolDevice(PoolCpuId, EmbeddingPoolDeviceKinds.Cpu, CpuName())
            {
                DefaultThreads = Math.Min(parallelism, IndexingCpuBudget.MaxThreads), DefaultSessions = 1,
                MemoryBytes = ProviderMemory(),
            }),
        };
        foreach (var id in planner.AvailableDevices().Where(d => !EmbeddingDevices.IsCpu(d)).Distinct(StringComparer.Ordinal))
        {
            if (planner.FindGpu(id) is not { } gpu) continue;
            if (gpu.Backend == EmbeddingGpuBackend.Npu)
            {
                // The administrators' NPU option for the model decides here too ("Use the NPU", or the model's own setting).
                string? reason = Core.Resources.ResourceLimits.Policy.ResolveNpu(Core.Resources.ModelKinds.Embedding, profile.Model).Enabled ? null
                    : EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuOptionOff);
                var usable = reason is null && NpuModelPreparationService.Shared is { } npu && npu.SessionPlan(profile.Model, maxTokens, out reason) is { } plan
                             && plan.Device.Id == gpu.StableId;
                devices.Add(WithConsistency(new EmbeddingPoolDevice(id, EmbeddingPoolDeviceKinds.Npu, gpu.Name)
                {
                    Vendor = VendorOf(gpu.VendorId), Usable = usable, UnusableReason = usable ? null : reason ?? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuModelNotPrepared), DefaultSessions = 1,
                }));
                continue;
            }
            var needed = EmbeddingHardwareResolver.GpuMemoryNeeded(bytes, 1);
            var fits = gpu.UsableMemoryBytes <= 0 || needed <= 0 || needed <= gpu.UsableMemoryBytes;
            devices.Add(WithConsistency(new EmbeddingPoolDevice(id, EmbeddingPoolDeviceKinds.Gpu, gpu.Name)
            {
                Vendor = VendorOf(gpu.VendorId), Integrated = !gpu.DiscreteLike, MemoryBytes = gpu.UsableMemoryBytes > 0 ? gpu.UsableMemoryBytes : null,
                Usable = fits, UnusableReason = fits ? null : EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.GpuMemory),
                Warning = gpu.ResetRisk ? EmbeddingPoolWarnings.Describe(EmbeddingPoolWarnings.IntegratedGpuReset) : null,
                DefaultSessions = EmbeddingSessionPolicy.Sessions(gpu, bytes, planner.SessionsPerGpu),
            }));
        }
        return new EmbeddingPoolCandidates(profile.Model, catalogModel?.Precision, threshold, devices);
    }

    /// <summary>The device the model's own sessions run on now (one device, not a replica set; null: not loaded).</summary>
    public string? OwnPoolDeviceId => Volatile.Read(ref current) is { Retired: false } loaded ? SharedDevice(loaded) : null;

    /// <summary>A device pool kept for the next stage (changed under the load lock).</summary>
    private DevicePool? keptPool;

    public void ReleasePools()
    {
        DevicePool? kept;
        lock (loadLock) kept = TakeKeptPool();
        if (kept is null) return;
        logger.LogInformation("Embedding model {Model}: the device pool kept for the next indexing run is freed (no device pool planned).", profile.Model);
        kept.Close();
    }

    /// <summary>Takes the kept pool (call under the load lock).</summary>
    private DevicePool? TakeKeptPool()
    {
        var kept = keptPool;
        keptPool = null;
        return kept;
    }

    /// <summary>Calls on <paramref name="sessions"/> other than the kept pool's hold on them (call under the load lock).</summary>
    private int ActiveUsers(LoadedSessions sessions) => sessions.Users - (keptPool is { } kept && ReferenceEquals(kept.Own, sessions) ? 1 : 0);

    /// <summary>What a pool was opened for: the model's own sessions and the devices with their sessions and threads.</summary>
    private static string PoolKey(IReadOnlyList<EmbeddingPoolDeviceUse> devices) =>
        string.Join("|", devices.DistinctBy(d => d.Id).OrderBy(d => d.Id, StringComparer.Ordinal).Select(d => $"{d.Id}/{d.Sessions}/{d.Threads}"));

    public async Task<IEmbeddingDevicePool> OpenPoolAsync(IReadOnlyList<EmbeddingPoolDeviceUse> devices, CancellationToken cancellationToken)
    {
        // The model's metadata (inputs, pooling, tokenizer) comes from its own load: load it where it is planned first.
        var placement = await CurrentPlanAsync(cancellationToken);
        var own = await AcquireAsync(placement, cancellationToken);
        var key = PoolKey(devices);
        DevicePool? reused = null, stale;
        lock (loadLock)
        {
            stale = TakeKeptPool();
            if (stale is not null && stale.Key == key && ReferenceEquals(stale.Own, own) && !own.Retired && !disposed) (reused, stale) = (stale, null);
        }
        stale?.Close();
        if (reused is not null)
        {
            // The kept pool holds its own share of the model's sessions.
            Release(own);
            reused.Reopen();
            logger.LogInformation("Embedding model {Model}: the device pool of the last indexing run is used again ({Devices}).", profile.Model,
                string.Join(", ", reused.Executors.Select(e => e.DeviceId)));
            return reused;
        }
        var pool = new DevicePool(this, own, key);
        try
        {
            foreach (var use in devices.DistinctBy(d => d.Id))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (await Task.Run(() => OpenDevice(pool, own, use), cancellationToken) is { } refused) pool.Refuse(use.Id, refused);
                }
                catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidDataException or NotSupportedException
                                               or ArgumentException or InvalidOperationException or PluginWorkRefusedException or IOException)
                {
                    pool.Refuse(use.Id, EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.LoadFailed, ex.Message));
                }
            }
            logger.LogInformation("Embedding model {Model}: device pool of {Count} device(s) ({Devices}); refused: {Refused}.", profile.Model, pool.Executors.Count,
                string.Join(", ", pool.Executors.Select(e => e.DeviceId)), pool.Refused.Count == 0 ? "none" : string.Join("; ", pool.Refused.Select(r => $"{r.Id}: {r.Reason}")));
            return pool;
        }
        catch
        {
            pool.Close();
            throw;
        }
    }

    /// <summary>Opens one device of a pool (its executor is added to the pool), or returns why it is refused.</summary>
    private string? OpenDevice(DevicePool pool, LoadedSessions own, EmbeddingPoolDeviceUse use)
    {
        var modelPath = Path.Combine(modelDirectory, ModelCatalog.ModelFileName);
        var shared = SharedDevice(own);
        if (EmbeddingDevices.IsCpu(use.Id))
        {
            var threads = Math.Clamp(use.Threads ?? Math.Min(parallelism, IndexingCpuBudget.MaxThreads), 1, Math.Max(1, Environment.ProcessorCount));
            var session = shared == PoolCpuId && own.Cpu is { } cpu ? cpu : CreateCpuSession(modelPath);
            var ownsSession = !ReferenceEquals(session, own.Cpu);
            var executor = new DeviceExecutor(this, PoolCpuId, EmbeddingPoolDeviceKinds.Cpu, $"{CpuName()} ({threads} threads)", null, session, threads, ownsSession);
            if (Check(executor) is { } inconsistent)
            {
                executor.Dispose();
                return inconsistent;
            }
            pool.Add(executor);
            return null;
        }
        if (planner.FindGpu(use.Id) is not { } gpu) return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NotAvailable);
        EmbeddingSessionPool sessions;
        var ownsPool = true;
        if (shared == use.Id && own.Pool is { Replicas.Count: 1 } existing)
        {
            sessions = existing;
            ownsPool = false;
        }
        else if (gpu.Backend == EmbeddingGpuBackend.Npu)
        {
            if (TryLoadNpu(modelPath, gpu, out var reason) is not { } replica) return reason ?? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuNotLoaded);
            sessions = new EmbeddingSessionPool([replica]);
        }
        else
        {
            var count = Math.Clamp(use.Sessions ?? EmbeddingSessionPolicy.Sessions(gpu, catalogModel?.TotalBytes ?? 0, planner.SessionsPerGpu), 1, IndexingEngineApi.MaxPoolSessionsPerDevice);
            if (TryLoadGpu(modelPath, gpu, count, out var reason, out var packProvider) is not { } loaded) return reason ?? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.GpuNotLoaded);
            var probe = planner.Guard?.Probe(profile.Model, EmbeddingDevices.Of(gpu));
            var independent = probe?.BatchIndependent ?? catalogModel?.Precision != EmbeddingPrecisions.Int8;
            sessions = new EmbeddingSessionPool([new EmbeddingGpuReplica(gpu, loaded, gpu.Kind == GpuDeviceKind.Integrated ? IntegratedGpuBatchTokens : GpuBatchTokens, independent)
                { Provider = packProvider }]);
        }
        var kind = gpu.Backend == EmbeddingGpuBackend.Npu ? EmbeddingPoolDeviceKinds.Npu : EmbeddingPoolDeviceKinds.Gpu;
        var device = new DeviceExecutor(this, use.Id, kind, gpu.Name, sessions, null, 0, ownsPool);
        if (Check(device) is { } refused)
        {
            device.Dispose();
            return refused;
        }
        pool.Add(device);
        return null;
    }

    /// <summary>The device whose sessions the pool may share: the provider's own placement when it is one device (null: none to share).</summary>
    private static string? SharedDevice(LoadedSessions own) =>
        own.Pool is { Replicas.Count: 1 } single ? EmbeddingDevices.Of(single.Replicas[0].Gpu) : own.Pool is null && own.Cpu is not null ? PoolCpuId : null;

    private static string DeviceOf(LoadedSessions sessions) => sessions.Pool is { } pool ? EmbeddingDevices.Of(pool.Replicas[0].Gpu) : PoolCpuId;

    /// <summary>
    /// The consistency check of a device before it gets work: its probe vectors now (recorded as its current probe) against the vector space's
    /// reference; null when it may embed, else the reason it is refused. Without a guard (tools, tests) every device may embed.
    /// </summary>
    private string? Check(DeviceExecutor device)
    {
        if (planner.Guard is not { } guard) return null;
        var space = guard.Space(profile.ModelKey);
        var reference = space?.ReferenceDevice ?? (Volatile.Read(ref current) is { } loaded ? DeviceOf(loaded) : device.DeviceId);
        // The reference device makes the space's vectors: nothing to compare (its own spot check is the provider's).
        if (reference == device.DeviceId) return null;
        var probe = device.MeasureProbe();
        if (probe is null) return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ProbeFailed);
        guard.Record(probe);
        if (device.Sessions is { } pool && pool.Replicas[0].BatchIndependent != probe.BatchIndependent)
            device.UseBatchIndependence(probe.BatchIndependent);
        var cosine = space is not null ? guard.CompareWithSpace(space, device.DeviceId) : guard.Compare(profile.Model, device.DeviceId, reference);
        var threshold = planner.ConsistencyThreshold;
        if (cosine is not { } c) return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NotCompared, EmbeddingVectorSpaceService.Describe(reference, null));
        if (c.Min >= threshold) return null;
        logger.LogWarning("Embedding model {Model}: {Device} produces other vectors than the vector space's device {Reference} (min cosine {Cosine}); it is left out of the device pool.",
            profile.Model, device.DeviceId, reference, c.Min.ToString("0.000000", CultureInfo.InvariantCulture));
        return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.VectorsDifferCosine, c.Min.ToString("0.0000", CultureInfo.InvariantCulture), threshold.ToString("0.####", CultureInfo.InvariantCulture));
    }

    private static string? VendorOf(uint vendorId) => vendorId switch
    {
        0x10DE => "NVIDIA",
        0x1002 or 0x1022 => "AMD",
        0x8086 => "Intel",
        0x106B => "Apple",
        0x5143 or 0x4D4F4351 => "Qualcomm",
        _ => null,
    };

    private static long? ProviderMemory()
    {
        try { return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private static string? cpuName;

    /// <summary>The processor's model name ("AMD Ryzen AI 9 HX 370 …"), else "CPU".</summary>
    internal static string CpuName()
    {
        if (cpuName is { } known) return known;
        string? name = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                name = (key?.GetValue("ProcessorNameString") as string)?.Trim();
            }
            else if (OperatingSystem.IsLinux() && File.Exists("/proc/cpuinfo"))
                name = File.ReadLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2).ElementAtOrDefault(1)?.Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
        }
        return cpuName = string.IsNullOrWhiteSpace(name) ? "CPU" : name;
    }

    /// <summary>
    /// An open device pool. Disposing it after the stage keeps it for the next stage (<see cref="keptPool"/>) when nothing speaks against it;
    /// <see cref="Close"/> frees it (its own sessions are disposed, the shared ones released).
    /// </summary>
    private sealed class DevicePool(OnnxEmbeddingProvider owner, LoadedSessions own, string key) : IEmbeddingDevicePool
    {
        private readonly List<DeviceExecutor> executors = [];
        private readonly List<EmbeddingPoolDeviceRefusal> refused = [];
        private int closed;
        private int lent = 1;

        public LoadedSessions Own => own;
        public string Key => key;
        public IReadOnlyList<IEmbeddingDeviceExecutor> Executors => executors;
        public IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused => refused;

        public void Add(DeviceExecutor executor) => executors.Add(executor);

        public void Refuse(string id, string reason) => refused.Add(new EmbeddingPoolDeviceRefusal(id, reason));

        /// <summary>Lent to a stage again.</summary>
        public void Reopen() => Volatile.Write(ref lent, 1);

        /// <summary>The stage ended: the pool is kept for the next one, unless a device failed, the model's sessions changed or a pool is kept already.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref lent, 0) == 0) return;
            if (Volatile.Read(ref closed) == 0 && executors.Count > 0 && executors.All(e => !e.Failed))
            {
                lock (owner.loadLock)
                {
                    if (!owner.disposed && !own.Retired && owner.keptPool is null && ReferenceEquals(owner.current, own))
                    {
                        owner.keptPool = this;
                        // The model was used for the stage: the idle time counts from its end.
                        owner.lastUsedAt = owner.clock.GetUtcNow();
                        return;
                    }
                }
            }
            Close();
        }

        /// <summary>Frees the pool's sessions (once).</summary>
        public void Close()
        {
            if (Interlocked.Exchange(ref closed, 1) == 1) return;
            foreach (var executor in executors) executor.Dispose();
            owner.Release(own);
        }
    }

    /// <summary>One device of a pool: GPU or NPU sessions (<see cref="Sessions"/>) or a CPU session with its worker threads.</summary>
    private sealed class DeviceExecutor(OnnxEmbeddingProvider owner, string deviceId, string kind, string name, EmbeddingSessionPool? sessions, InferenceSession? cpu,
        int threads, bool ownsSessions) : IEmbeddingDeviceExecutor, IDisposable
    {
        private EmbeddingSessionPool? pool = sessions;
        private int failed;

        /// <summary>The device failed while it worked (the pool is not kept for the next stage).</summary>
        public bool Failed => Volatile.Read(ref failed) == 1;

        public string Id => deviceId;
        public string DeviceId => deviceId;
        public string PoolDeviceKind => kind;
        public EmbeddingSessionPool? Sessions => Volatile.Read(ref pool);

        public EmbeddingExecutorCapacity Capacity => kind == EmbeddingPoolDeviceKinds.Cpu
            ? new EmbeddingExecutorCapacity(1, null, EmbeddingDeviceKinds.Cpu, name, Sessions: 1)
            // An NPU runs one call at a time; a second call tokenizes meanwhile. A GPU takes one call per session (each call spreads over all of them).
            : new EmbeddingExecutorCapacity(kind == EmbeddingPoolDeviceKinds.Npu ? 2 : Math.Max(2, Sessions!.Count), null, EmbeddingDeviceKinds.Gpu, name, Sessions!.Count);

        public Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            if (texts.Count == 0) return Task.FromResult(new EmbeddingCallResult([], 0, EmbeddingTokenSource.Tokenizer));
            // A dedicated background thread, not the thread pool: the call waits for the indexing CPU budget and its workers.
            return IndexingCpuBudget.RunDedicatedAsync(() =>
            {
                var prefix = owner.profile.PassagePrefix ?? "";
                var maxTokens = Math.Clamp(owner.profile.MaxInputTokens, 16, owner.catalogModel?.MaxTokens ?? 8192);
                try
                {
                    var (vectors, tokens) = Sessions is { } gpu
                        ? owner.EmbedOnGpu(gpu, texts, prefix, maxTokens, EmbeddingPurpose.Passage, cancellationToken)
                        : owner.EmbedOnCpu(cpu!, texts, prefix, maxTokens, EmbeddingPurpose.Passage, threads, cancellationToken);
                    return new EmbeddingCallResult(vectors, tokens, EmbeddingTokenSource.Tokenizer);
                }
                catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or SEHException
                                               or InvalidOperationException && !cancellationToken.IsCancellationRequested)
                {
                    Volatile.Write(ref failed, 1);
                    owner.logger.LogWarning(ex, "Embedding model {Model}: the device {Device} failed in the device pool", owner.profile.Model, name);
                    throw new EmbeddingDeviceFailedException(deviceId, EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.DeviceFailed, name, ex.Message), ex);
                }
            }, OnnxEmbeddingProvider.EmbeddingThreadName, cancellationToken);
        }

        /// <summary>The probe texts on this device (GPU or NPU: one text per call and once more as padded batches).</summary>
        public EmbeddingProbe? MeasureProbe()
        {
            if (Sessions is { } gpu)
            {
                // A shared pool also serves queries: all its sessions are leased while the probe runs on the first one.
                List<EmbeddingSessionLease> leases = ownsSessions ? [] : Enumerable.Range(0, gpu.Count).Select(_ => gpu.Rent(CancellationToken.None)).ToList();
                try { return owner.MeasureReplica(gpu.Replicas[0]); }
                finally { foreach (var lease in leases) gpu.Return(lease); }
            }
            try
            {
                var ids = owner.ProbeIds();
                var vectors = new float[ids.Length][];
                RunParallel(() => Parallel.For(0, ids.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(threads, 1, 8) },
                    i => vectors[i] = owner.Embed(cpu!, [ids[i]], probe: true)[0]));
                return owner.Probe(EmbeddingDevices.Cpu, null, vectors, null);
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or InvalidDataException or InvalidOperationException)
            {
                owner.logger.LogWarning(ex, "Embedding model {Model}: the probe texts could not be embedded on the CPU", owner.profile.Model);
                return null;
            }
        }

        /// <summary>The probe measured whether padded batches change the vectors here: a batch-dependent device gets one text per call.</summary>
        public void UseBatchIndependence(bool independent)
        {
            if (Sessions is not { } current || !ownsSessions) return;
            // The new pool object takes over the sessions (the old one is not disposed: that would dispose them).
            Volatile.Write(ref pool, new EmbeddingSessionPool([current.Replicas[0] with { BatchIndependent = independent }]));
        }

        public void Dispose()
        {
            if (!ownsSessions) return;
            if (Sessions is { } gpu) gpu.Dispose();
            else cpu?.Dispose();
        }
    }
}
