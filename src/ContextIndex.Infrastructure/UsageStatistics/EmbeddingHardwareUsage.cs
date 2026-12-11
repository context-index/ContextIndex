// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>The hardware classes of the local embedding models in use (counts only: no model, profile, GPU name or device id).</summary>
/// <param name="Choices">Profiles per choice: <c>default-auto</c>, <c>default-cpu</c>, <c>default-gpu</c>, <c>own-auto</c>, <c>own-cpu</c>, <c>own-gpu</c>.</param>
/// <param name="Devices">Profiles per device they run on (the loaded model, else the plan): <c>cpu</c> or <c>gpu-&lt;vendor&gt;-&lt;kind&gt;</c>.</param>
/// <param name="Fallbacks">Profiles that wanted a GPU but run on the CPU or another GPU, per reason class.</param>
public sealed record EmbeddingHardwareUsageState(IReadOnlyDictionary<string, int> Choices, IReadOnlyDictionary<string, int> Devices, IReadOnlyDictionary<string, int> Fallbacks)
{
    /// <summary>The vector-space fallback policy chosen: 1 for the one that applies (<c>pause</c>, <c>continue-mark</c>, <c>switch-space</c>).</summary>
    public IReadOnlyDictionary<string, int> FallbackPolicy { get; init; } = EmbeddingHardwareUsage.Zero(EmbeddingHardwareUsage.PolicyClasses);
    /// <summary>The sessions per GPU chosen: 1 for <c>auto</c> or <c>1</c>-<c>4</c>.</summary>
    public IReadOnlyDictionary<string, int> SessionsPerGpu { get; init; } = EmbeddingHardwareUsage.Zero(EmbeddingHardwareUsage.SessionClasses);
    /// <summary>
    /// Consistency checks of models on GPUs against the CPU: <c>&lt;precision&gt;.&lt;vendor&gt;.&lt;bucket&gt;</c> (precision fp32, fp16, q4, int8;
    /// vendor nvidia, amd, intel, other; bucket of the minimum cosine: <c>ge-0.99999</c>, <c>ge-0.9999</c>, <c>ge-0.999</c>, <c>ge-0.99</c>, <c>lt-0.99</c>).
    /// </summary>
    public IReadOnlyDictionary<string, int> Consistency { get; init; } = EmbeddingHardwareUsage.Zero(EmbeddingHardwareUsage.ConsistencyClasses);
    /// <summary>Batch independence of models on GPUs: <c>&lt;precision&gt;.&lt;vendor&gt;.independent</c> or <c>.dependent</c>.</summary>
    public IReadOnlyDictionary<string, int> BatchIndependence { get; init; } = EmbeddingHardwareUsage.Zero(EmbeddingHardwareUsage.BatchClasses);
    /// <summary>
    /// The checks of the vector spaces: the spot check interval (1 for <c>spot-check.off</c>, <c>.le-24h</c>, <c>.le-168h</c>, <c>.gt-168h</c>), the days a
    /// device may be missing (1 for <c>device-gone.le-3d</c>, <c>.le-7d</c>, <c>.le-30d</c>, <c>.gt-30d</c>), and the spaces in use per state
    /// (<c>space.checked-consistent</c>, <c>space.checked-differs</c>, <c>space.unchecked</c>, <c>space.decision-pending</c>, <c>space.other-machine</c>).
    /// </summary>
    public IReadOnlyDictionary<string, int> VectorChecks { get; init; } = EmbeddingHardwareUsage.Zero(EmbeddingHardwareUsage.VectorCheckClasses);
}

/// <summary>Counts the local embedding profiles in use (enabled, and the default or assigned to a project) by hardware class.</summary>
public static class EmbeddingHardwareUsage
{
    public static readonly IReadOnlyList<string> ChoiceClasses = ["default-auto", "default-cpu", "default-gpu", "own-auto", "own-cpu", "own-gpu"];

    public static readonly IReadOnlyList<string> VendorClasses = ["nvidia", "amd", "intel", "other"];

    public static readonly IReadOnlyList<string> KindClasses = ["discrete", "integrated", "other"];

    public static readonly IReadOnlyList<string> DeviceClasses =
        ["cpu", .. VendorClasses.SelectMany(vendor => KindClasses.Select(kind => $"gpu-{vendor}-{kind}"))];

    public static readonly IReadOnlyList<string> PolicyClasses = EmbeddingFallbackPolicies.All;

    public static readonly IReadOnlyList<string> SessionClasses = ["auto", "1", "2", "3", "4"];

    public static readonly IReadOnlyList<string> ConsistencyBuckets = ["ge-0.99999", "ge-0.9999", "ge-0.999", "ge-0.99", "lt-0.99"];

    public static readonly IReadOnlyList<string> ConsistencyClasses =
        [.. EmbeddingPrecisions.All.SelectMany(p => VendorClasses.SelectMany(v => ConsistencyBuckets.Select(b => $"{p}.{v}.{b}")))];

    public static readonly IReadOnlyList<string> VectorCheckClasses =
    [
        "spot-check.off", "spot-check.le-24h", "spot-check.le-168h", "spot-check.gt-168h",
        "device-gone.le-3d", "device-gone.le-7d", "device-gone.le-30d", "device-gone.gt-30d",
        "space.checked-consistent", "space.checked-differs", "space.unchecked", "space.decision-pending", "space.other-machine",
    ];

    /// <summary>"spot-check.le-168h" for an interval in hours (0: off).</summary>
    public static string SpotCheckBucket(int hours) => hours <= 0 ? "spot-check.off" : hours <= 24 ? "spot-check.le-24h" : hours <= 168 ? "spot-check.le-168h" : "spot-check.gt-168h";

    /// <summary>"device-gone.le-7d" for the days a device may be missing.</summary>
    public static string DeviceGoneBucket(int days) => days <= 3 ? "device-gone.le-3d" : days <= 7 ? "device-gone.le-7d" : days <= 30 ? "device-gone.le-30d" : "device-gone.gt-30d";

    public static readonly IReadOnlyList<string> BatchClasses =
        [.. EmbeddingPrecisions.All.SelectMany(p => VendorClasses.SelectMany(v => new[] { $"{p}.{v}.independent", $"{p}.{v}.dependent" }))];

    /// <summary>Every class with 0 (sorted).</summary>
    public static SortedDictionary<string, int> Zero(IEnumerable<string> keys) => new SortedDictionary<string, int>(keys.ToDictionary(k => k, _ => 0), StringComparer.Ordinal);

    /// <summary>The bucket of a minimum cosine.</summary>
    public static string Bucket(double minCosine) => minCosine switch
    {
        >= 0.99999 => "ge-0.99999",
        >= 0.9999 => "ge-0.9999",
        >= 0.999 => "ge-0.999",
        >= 0.99 => "ge-0.99",
        _ => "lt-0.99",
    };

    /// <summary>
    /// The vector-space classes: the policy and session choice, and every measured probe of a catalog model on a GPU (compared with the CPU's
    /// probe of the same model) as precision, GPU vendor and bucket. No model name, GPU name, id or value.
    /// </summary>
    public static EmbeddingHardwareUsageState WithVectorSpaces(EmbeddingHardwareUsageState state, EmbeddingHardwareSettings settings, EmbeddingVectorGuard? guard,
        EmbeddingHardwareEnvironment environment)
    {
        var policy = new SortedDictionary<string, int>(Zero(PolicyClasses), StringComparer.Ordinal) { [settings.Policy] = 1 };
        var sessions = new SortedDictionary<string, int>(Zero(SessionClasses), StringComparer.Ordinal)
        {
            [settings.SessionsPerGpu?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "auto"] = 1,
        };
        var consistency = new SortedDictionary<string, int>(Zero(ConsistencyClasses), StringComparer.Ordinal);
        var batch = new SortedDictionary<string, int>(Zero(BatchClasses), StringComparer.Ordinal);
        foreach (var probe in guard?.Store.Current.Probes ?? [])
        {
            if (EmbeddingDevices.IsCpu(probe.Device) || ModelCatalog.Find(probe.Model) is not { } model) continue;
            var gpu = environment.SystemGpus.Concat(environment.Gpus).FirstOrDefault(g => EmbeddingDevices.Of(g) == probe.Device);
            var vendor = gpu is null ? "other" : Device(gpu).Split('-')[1];
            var precision = model.Precision;
            batch[$"{precision}.{vendor}.{(probe.BatchIndependent ? "independent" : "dependent")}"]++;
            if (guard!.Compare(probe.Model, probe.Device, EmbeddingDevices.Cpu) is { } cosine) consistency[$"{precision}.{vendor}.{Bucket(cosine.Min)}"]++;
        }
        var checks = new SortedDictionary<string, int>(Zero(VectorCheckClasses), StringComparer.Ordinal)
        {
            [SpotCheckBucket(settings.SpotCheckInterval)] = 1, [DeviceGoneBucket(settings.DeviceGoneAfter)] = 1,
        };
        foreach (var space in guard?.Store.Current.Spaces.Where(s => s.RetiredAt is null) ?? [])
        {
            checks[space.LastCheck is { } check ? check.Consistent ? "space.checked-consistent" : "space.checked-differs" : "space.unchecked"]++;
            if (space.Decision is not null) checks["space.decision-pending"]++;
            if (space.Machine is { } machine && guard!.Identities?.Machine is { } here && machine != here) checks["space.other-machine"]++;
        }
        return state with { FallbackPolicy = policy, SessionsPerGpu = sessions, Consistency = consistency, BatchIndependence = batch, VectorChecks = checks };
    }

    public static readonly IReadOnlyList<string> FallbackClasses =
    [
        EmbeddingHardwareReasons.UnsupportedOs, EmbeddingHardwareReasons.NoDirectMl, EmbeddingHardwareReasons.NoDevice, EmbeddingHardwareReasons.DeviceMissing,
        EmbeddingHardwareReasons.LoadFailed, EmbeddingHardwareReasons.DeviceLost, EmbeddingHardwareReasons.GpuMemory,
    ];

    /// <summary>"default-gpu", "own-cpu", ... for a profile's own choice (null: it follows <paramref name="defaultChoice"/>).</summary>
    public static string Choice(string? own, string defaultChoice)
    {
        var choice = own ?? defaultChoice;
        var kind = choice == EmbeddingDeviceChoices.Cpu ? "cpu" : EmbeddingDeviceChoices.DeviceIdOf(choice) is not null ? "gpu" : "auto";
        return (own is null ? "default-" : "own-") + kind;
    }

    /// <summary>"cpu" or "gpu-nvidia-discrete" (vendor by PCI vendor id, kind as detected).</summary>
    public static string Device(EmbeddingGpu? gpu)
    {
        if (gpu is null) return "cpu";
        var vendor = gpu.VendorId switch
        {
            0x10DE => "nvidia",
            0x1002 or 0x1022 => "amd",
            0x8086 => "intel",
            _ => "other",
        };
        var kind = gpu.Kind switch
        {
            GpuDeviceKind.Discrete => "discrete",
            GpuDeviceKind.Integrated => "integrated",
            _ => "other",
        };
        return $"gpu-{vendor}-{kind}";
    }

    public static async Task<EmbeddingHardwareUsageState> CountAsync(IServiceProvider services, ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var choices = ChoiceClasses.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        var devices = DeviceClasses.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        var fallbacks = FallbackClasses.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        var result = new EmbeddingHardwareUsageState(
            new SortedDictionary<string, int>(choices, StringComparer.Ordinal), new SortedDictionary<string, int>(devices, StringComparer.Ordinal),
            new SortedDictionary<string, int>(fallbacks, StringComparer.Ordinal));
        if (services.GetService<EmbeddingHardwareStore>() is not { } store || services.GetService<EmbeddingHardwareProbe>() is not { } probe) return result;
        var settings = await store.GetAsync(cancellationToken);
        var environment = await probe.GetAsync(false, cancellationToken);
        var executions = (services.GetService<IEmbeddingDevicePlanner>() as EmbeddingDevicePlanner)?.Executions ?? new Dictionary<string, EmbeddingExecution>();
        var used = await db.Projects.AsNoTracking().Where(p => p.EmbeddingProfileId != null).Select(p => p.EmbeddingProfileId!).Distinct().ToListAsync(cancellationToken);
        var profiles = await db.EmbeddingProfiles.AsNoTracking().Where(p => p.Enabled && p.Provider == "onnx").ToListAsync(cancellationToken);
        foreach (var profile in profiles.Where(p => p.IsDefault || used.Contains(p.Id)))
        {
            var plan = EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
            Count(result.Choices, Choice(settings.For(profile.Id), settings.Default));
            EmbeddingGpu? gpu;
            string? reason;
            if (executions.TryGetValue(profile.Id, out var execution) && execution.Loaded)
            {
                gpu = execution.OnGpu ? environment.Gpus.FirstOrDefault(g => g.AdapterIndex == execution.AdapterIndex) ?? plan.Gpu : null;
                reason = execution.Reason;
            }
            else
            {
                gpu = plan.Gpu;
                reason = plan.Reason;
            }
            Count(result.Devices, Device(gpu));
            if (reason is not null && result.Fallbacks.ContainsKey(reason)) Count(result.Fallbacks, reason);
        }
        return WithVectorSpaces(result, settings, services.GetService<EmbeddingVectorGuard>(), environment);

        static void Count(IReadOnlyDictionary<string, int> counts, string key) => ((IDictionary<string, int>)counts)[key] = counts[key] + 1;
    }
}
