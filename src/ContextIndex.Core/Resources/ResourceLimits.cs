// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Settings;

namespace ContextIndex.Core.Resources;

/// <summary>The product features whose CPU and GPU use has a limit (Administration → Settings → Resource limits).</summary>
public enum ResourceFeature
{
    /// <summary>Background indexing: reading, analyzing and chunking files, code analysis, linking, hashing working trees.</summary>
    Indexing = 0,
    /// <summary>Embedding passages: the embedding stage of indexing runs and vector-space builds (search queries are interactive and not limited).</summary>
    Embedding = 1,
    /// <summary>Chat answers of the local chat models (llama.cpp).</summary>
    Chat = 2,
    /// <summary>
    /// Search rerankers (extension point <c>search-reranker</c>): a reranking model scores the leading results of a search. It has no limits
    /// of its own: it uses the embedding limits (rerankers are embedding-type models), and appears on its own in the throttling statistics.
    /// </summary>
    Reranking = 3,
}

/// <summary>
/// The resource limits of every CPU, GPU and NPU consumer of the process, resolved from the settings. The most specific value wins:
/// a project's limit, then a model's custom settings, then the feature's limit, then the general limit of the device (the CPU, each GPU and
/// each NPU; default 80 %), then the system default. Configured by the settings store whenever the settings are read or saved (like
/// <see cref="Indexing.IndexingCpuBudget"/>).
/// </summary>
/// <remarks>
/// What a limit means:
/// <list type="bullet">
/// <item>GPU: the share of time ContextIndex's own work may keep a device busy (<see cref="GpuBudget"/>, a duty-cycle controller that
/// pauses between batches or tokens). Other applications' GPU use is not ContextIndex's to cap, and no cross-vendor driver cap exists.</item>
/// <item>CPU: the share of the logical processors a feature's worker threads may keep busy; below 100 % one processor always stays free.</item>
/// <item>Background priority: background work runs below normal CPU priority, and on Windows ContextIndex's GPU work is scheduled below normal.</item>
/// </list>
/// </remarks>
public static class ResourceLimits
{
    public const int DefaultGpuPercent = 80;
    public const int DefaultCpuPercent = 80;
    public const int MinPercent = 10;
    public const int MaxPercent = 100;
    /// <summary>Limits above this value are allowed but shown with a warning (the PC may become slow while ContextIndex works).</summary>
    public const int WarningAbovePercent = 80;
    public const int MaxDeviceLimits = 32;

    private static volatile ResourceLimitPolicy current = ResourceLimitPolicy.Default;

    /// <summary>The policy of the stored settings.</summary>
    public static ResourceLimitPolicy Policy => current;

    /// <summary>Raised after <see cref="Configure(ResourceLimitPolicy)"/> changed the policy.</summary>
    public static event Action<ResourceLimitPolicy>? Changed;

    public static void Configure(SystemSettings settings) => Configure(ResourceLimitPolicy.From(settings));

    public static void Configure(ResourceLimitPolicy policy)
    {
        var previous = current;
        current = policy;
        if (!Equals(previous, policy)) Changed?.Invoke(policy);
    }

    /// <summary>Windows: the GPU scheduling priority class the process runs with ("below-normal", "normal"); null elsewhere or when not set.</summary>
    public static string? GpuSchedulingPriority { get; set; }

    /// <summary>Background work runs at below-normal priority (setting <c>BackgroundPriority</c>, default on).</summary>
    public static bool BackgroundPriority => current.BackgroundPriority;

    /// <summary>
    /// The GPU limit of a feature's work on a device (of <paramref name="model"/>, when given), with the project override of the current
    /// <see cref="ResourceLimitScope"/>.
    /// </summary>
    public static int GpuPercent(ResourceFeature feature, GpuDeviceRef? device = null, string? model = null) =>
        current.GpuPercent(feature, ResourceLimitScope.Current?.GpuPercent, device, model);

    /// <summary>The CPU limit of a feature (of <paramref name="model"/>, when given), with the project override of the current scope.</summary>
    public static int CpuPercent(ResourceFeature feature, string? model = null) =>
        current.CpuPercent(feature, ResourceLimitScope.Current?.CpuPercent, model);

    /// <summary>At most <paramref name="wanted"/> threads, capped by the feature's CPU limit on this machine's logical processors.</summary>
    public static int CpuThreads(ResourceFeature feature, int wanted, string? model = null) =>
        Math.Clamp(Math.Min(wanted, ThreadsFor(CpuPercent(feature, model), Environment.ProcessorCount)), 1, Math.Max(1, wanted));

    /// <summary>The device key of the processor in per-model device limits.</summary>
    public const string CpuDeviceKey = "cpu";
    public const int MaxModelLimits = 200;

    /// <summary>
    /// Threads for a share of <paramref name="processorCount"/> logical processors: at least one; below 100 % at least one processor stays free
    /// (for the UI and the rest of the system).
    /// </summary>
    public static int ThreadsFor(int percent, int processorCount)
    {
        var count = Math.Max(1, processorCount);
        if (percent >= MaxPercent) return count;
        var threads = (int)Math.Floor(count * Math.Clamp(percent, MinPercent, MaxPercent) / 100.0);
        return Math.Clamp(threads, 1, Math.Max(1, count - 1));
    }

    /// <summary>The limits of the settings above <see cref="WarningAbovePercent"/> (shown in red in the UI and printed by the CLI).</summary>
    public static IReadOnlyList<ResourceLimitWarning> Warnings(SystemSettings settings)
    {
        var warnings = new List<ResourceLimitWarning>();
        void Check(string setting, int? value)
        {
            if (value > WarningAbovePercent) warnings.Add(new ResourceLimitWarning(setting, value.Value));
        }
        Check(nameof(SystemSettings.GpuLimitPercent), settings.GpuLimitPercent);
        Check(nameof(SystemSettings.CpuLimitPercent), settings.CpuLimitPercent);
        Check(nameof(SystemSettings.IndexingMaxCpuPercent), settings.IndexingMaxCpuPercent);
        Check(nameof(SystemSettings.EmbeddingGpuLimitPercent), settings.EmbeddingGpuLimitPercent);
        Check(nameof(SystemSettings.EmbeddingCpuLimitPercent), settings.EmbeddingCpuLimitPercent);
        Check(nameof(SystemSettings.ChatGpuLimitPercent), settings.ChatGpuLimitPercent);
        Check(nameof(SystemSettings.ChatCpuLimitPercent), settings.ChatCpuLimitPercent);
        foreach (var device in settings.GpuDeviceLimits) Check(nameof(SystemSettings.GpuDeviceLimits) + "." + device.DeviceKey, device.Percent);
        foreach (var model in settings.ModelResourceLimits)
            foreach (var device in model.Devices)
                Check($"{nameof(SystemSettings.ModelResourceLimits)}.{model.Kind}:{model.Model}.{device.DeviceKey}", device.Percent);
        return warnings;
    }

    /// <summary>The warnings of a project's overrides (empty when none is above <see cref="WarningAbovePercent"/>).</summary>
    public static IReadOnlyList<ResourceLimitWarning> Warnings(int? projectGpuPercent, int? projectCpuPercent)
    {
        var warnings = new List<ResourceLimitWarning>();
        if (projectGpuPercent > WarningAbovePercent) warnings.Add(new ResourceLimitWarning("GpuLimitPercent", projectGpuPercent.Value));
        if (projectCpuPercent > WarningAbovePercent) warnings.Add(new ResourceLimitWarning("CpuLimitPercent", projectCpuPercent.Value));
        return warnings;
    }

    /// <summary>"80 %", or "no limit" for 100 (audit and CLI texts; the UI localizes its own).</summary>
    public static string Describe(int percent) => percent >= MaxPercent ? "no limit" : percent.ToString(CultureInfo.InvariantCulture) + " %";
}

/// <summary>A limit above <see cref="ResourceLimits.WarningAbovePercent"/>.</summary>
/// <param name="Setting">The setting's name (property path).</param>
/// <param name="Percent">Its value.</param>
public sealed record ResourceLimitWarning(string Setting, int Percent)
{
    /// <summary>The English explanation of the API and CLI (the UI localizes its own).</summary>
    public string Message => Percent >= ResourceLimits.MaxPercent
        ? $"{Setting} = 100 % (no limit): ContextIndex may use the whole device; other applications, the desktop and the web UI can become slow or stutter while it works."
        : $"{Setting} = {Percent} % is above the recommended {ResourceLimits.WarningAbovePercent} %: other applications, the desktop and the web UI can become slow while ContextIndex works.";
}

/// <summary>Where an effective limit comes from.</summary>
public static class ResourceLimitSources
{
    public const string System = "system";
    public const string Feature = "feature";
    public const string Project = "project";
    public const string Device = "device";
    public const string Model = "model";
}

/// <summary>The kinds of models that have per-model hardware settings.</summary>
public static class ModelKinds
{
    public const string Embedding = "embedding";
    public const string Chat = "chat";

    public static bool IsValid(string? kind) => kind is Embedding or Chat;

    /// <summary>The kind of the models a feature runs (indexing's models are embedding models).</summary>
    public static string Of(ResourceFeature feature) => feature == ResourceFeature.Chat ? Chat : Embedding;
}

/// <summary>The resolved resource limits of the stored settings (immutable; see <see cref="ResourceLimits"/>).</summary>
public sealed record ResourceLimitPolicy
{
    public static readonly ResourceLimitPolicy Default = new();

    public int SystemGpuPercent { get; init; } = ResourceLimits.DefaultGpuPercent;
    public int SystemCpuPercent { get; init; } = ResourceLimits.DefaultCpuPercent;
    public bool BackgroundPriority { get; init; } = true;
    public int IndexingCpuPercent { get; init; } = Indexing.IndexingCpuBudget.DefaultPercent;
    public int? EmbeddingGpuPercent { get; init; }
    public int? EmbeddingCpuPercent { get; init; }
    public int? ChatGpuPercent { get; init; }
    public int? ChatCpuPercent { get; init; }
    public IReadOnlyList<GpuDeviceLimit> Devices { get; init; } = [];
    /// <summary>Compatible models use the NPU by default (setting <c>UseNpu</c>; a model's custom settings may switch it off).</summary>
    public bool UseNpu { get; init; }
    public IReadOnlyList<ModelResourceLimit> Models { get; init; } = [];

    public static ResourceLimitPolicy From(SystemSettings s) => new()
    {
        SystemGpuPercent = Clamp(s.GpuLimitPercent), SystemCpuPercent = Clamp(s.CpuLimitPercent), BackgroundPriority = s.BackgroundPriority,
        IndexingCpuPercent = Clamp(s.IndexingMaxCpuPercent), EmbeddingGpuPercent = Clamp(s.EmbeddingGpuLimitPercent),
        EmbeddingCpuPercent = Clamp(s.EmbeddingCpuLimitPercent), ChatGpuPercent = Clamp(s.ChatGpuLimitPercent), ChatCpuPercent = Clamp(s.ChatCpuLimitPercent),
        Devices = s.GpuDeviceLimits.Where(d => !string.IsNullOrWhiteSpace(d.DeviceKey))
            .Select(d => d with { Percent = Clamp(d.Percent) }).ToList(),
        UseNpu = s.UseNpu,
        Models = s.ModelResourceLimits.Where(m => ModelKinds.IsValid(m.Kind) && !string.IsNullOrWhiteSpace(m.Model)).Select(m => m.Copy()).ToList(),
    };

    /// <summary>The custom hardware settings of a model, or null when it uses the general ones.</summary>
    public ModelResourceLimit? ModelLimit(string kind, string? model) =>
        model is null ? null : Models.FirstOrDefault(m => m.Kind == kind && string.Equals(m.Model, model, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a model may use the NPU (its custom setting, else <see cref="UseNpu"/>), with the scope it comes from.</summary>
    public (bool Enabled, string Source) ResolveNpu(string kind, string? model) =>
        ModelLimit(kind, model)?.UseNpu is { } own ? (own, ResourceLimitSources.Model) : (UseNpu, ResourceLimitSources.System);

    /// <summary>The feature's own GPU override (indexing's GPU work is embedding), or null.</summary>
    public int? FeatureGpuPercent(ResourceFeature feature) => feature switch
    {
        ResourceFeature.Chat => ChatGpuPercent,
        _ => EmbeddingGpuPercent,
    };

    /// <summary>The feature's own CPU value (indexing always has one), or null.</summary>
    public int? FeatureCpuPercent(ResourceFeature feature) => feature switch
    {
        ResourceFeature.Indexing => IndexingCpuPercent,
        ResourceFeature.Embedding or ResourceFeature.Reranking => EmbeddingCpuPercent,
        _ => ChatCpuPercent,
    };

    /// <summary>
    /// The GPU limit on <paramref name="device"/>: the project's, else the model's custom limit for that device, else the feature's, else the
    /// device's general limit, else the system default.
    /// </summary>
    public int GpuPercent(ResourceFeature feature, int? projectPercent, GpuDeviceRef? device, string? model = null) =>
        ResolveGpu(feature, projectPercent, device, model).Percent;

    /// <summary>The GPU limit with the scope it comes from (<see cref="ResourceLimitSources"/>).</summary>
    public (int Percent, string Source) ResolveGpu(ResourceFeature feature, int? projectPercent, GpuDeviceRef? device, string? model = null)
    {
        if (projectPercent is { } p) return (Clamp(p), ResourceLimitSources.Project);
        if (device is not null && ModelLimit(ModelKinds.Of(feature), model) is { } custom && Match(custom.Devices, device) is { } own)
            return (Clamp(own.Percent), ResourceLimitSources.Model);
        if (FeatureGpuPercent(feature) is { } f) return (f, ResourceLimitSources.Feature);
        if (device is not null && DeviceLimit(device) is { } general) return (general.Percent, ResourceLimitSources.Device);
        return (SystemGpuPercent, ResourceLimitSources.System);
    }

    /// <summary>The CPU limit: the project's (not for chat), else the model's custom CPU limit, else the feature's, else the CPU's general limit.</summary>
    public int CpuPercent(ResourceFeature feature, int? projectPercent, string? model = null) => ResolveCpu(feature, projectPercent, model).Percent;

    public (int Percent, string Source) ResolveCpu(ResourceFeature feature, int? projectPercent, string? model = null)
    {
        if (projectPercent is { } p && feature != ResourceFeature.Chat) return (Clamp(p), ResourceLimitSources.Project);
        if (ModelLimit(ModelKinds.Of(feature), model)?.Devices.FirstOrDefault(d => d.DeviceKey == ResourceLimits.CpuDeviceKey) is { } cpu)
            return (Clamp(cpu.Percent), ResourceLimitSources.Model);
        return FeatureCpuPercent(feature) is { } f ? (f, ResourceLimitSources.Feature) : (SystemCpuPercent, ResourceLimitSources.System);
    }

    /// <summary>The general limit of a device (matched by any of its keys, or by its name), or null (the system default applies).</summary>
    public GpuDeviceLimit? DeviceLimit(GpuDeviceRef device) => Match(Devices, device);

    private static GpuDeviceLimit? Match(IReadOnlyList<GpuDeviceLimit> limits, GpuDeviceRef device)
    {
        if (limits.Count == 0) return null;
        var aliases = device.AllAliases();
        return limits.FirstOrDefault(d => aliases.Contains(d.DeviceKey, StringComparer.OrdinalIgnoreCase))
               ?? limits.FirstOrDefault(d => d.Name is { Length: > 0 } name && device.Name is { Length: > 0 } && d.DeviceKey != ResourceLimits.CpuDeviceKey
                                             && string.Equals(name, device.Name, StringComparison.OrdinalIgnoreCase));
    }

    public bool Equals(ResourceLimitPolicy? other) =>
        other is not null && SystemGpuPercent == other.SystemGpuPercent && SystemCpuPercent == other.SystemCpuPercent && BackgroundPriority == other.BackgroundPriority
        && IndexingCpuPercent == other.IndexingCpuPercent && EmbeddingGpuPercent == other.EmbeddingGpuPercent && EmbeddingCpuPercent == other.EmbeddingCpuPercent
        && ChatGpuPercent == other.ChatGpuPercent && ChatCpuPercent == other.ChatCpuPercent && Devices.SequenceEqual(other.Devices)
        && UseNpu == other.UseNpu && Models.Select(m => m.ToString()).SequenceEqual(other.Models.Select(m => m.ToString()));

    public override int GetHashCode() => HashCode.Combine(SystemGpuPercent, SystemCpuPercent, BackgroundPriority, IndexingCpuPercent, EmbeddingGpuPercent, ChatGpuPercent, Devices.Count);

    private static int Clamp(int value) => Math.Clamp(value, ResourceLimits.MinPercent, ResourceLimits.MaxPercent);

    private static int? Clamp(int? value) => value is { } v ? Clamp(v) : null;
}

/// <summary>
/// A device limit (setting <c>GpuDeviceLimits</c>, and the devices of a model's custom settings): the limit of every workload on the device
/// that has no more specific limit (a model's, a feature's or a project's). Keyed by a stable identity
/// (<c>pci:&lt;address&gt;</c>, <c>uuid:&lt;hex&gt;</c> or <c>name:&lt;device name&gt;</c>; never a Windows LUID, which changes on reboot).
/// </summary>
public sealed record GpuDeviceLimit
{
    public string DeviceKey { get; set; } = "";
    /// <summary>The device's name when the limit was set (display, and a fallback match).</summary>
    public string? Name { get; set; }
    public int Percent { get; set; } = ResourceLimits.DefaultGpuPercent;

    public override string ToString() => $"{(string.IsNullOrEmpty(Name) ? DeviceKey : Name)}={Percent.ToString(CultureInfo.InvariantCulture)}%";
}

/// <summary>
/// The custom hardware settings of one model ("Custom settings for this model" in the model's settings; setting <c>ModelResourceLimits</c>):
/// its limit per device (the CPU as <c>cpu</c>, GPUs and NPUs by their stable keys) and whether it uses the NPU. Devices it does not list
/// use the general settings.
/// </summary>
public sealed record ModelResourceLimit
{
    /// <summary><c>embedding</c> or <c>chat</c> (<see cref="ModelKinds"/>).</summary>
    public string Kind { get; set; } = ModelKinds.Embedding;
    /// <summary>The model: an embedding profile's model id, or a chat model's reference.</summary>
    public string Model { get; set; } = "";
    /// <summary>Use the NPU for this model (null: the general setting). Only effective when the model can run on the NPU.</summary>
    public bool? UseNpu { get; set; }
    public List<GpuDeviceLimit> Devices { get; set; } = [];

    public ModelResourceLimit Copy() => this with { Devices = Devices.Select(d => d with { }).ToList() };

    public override string ToString() =>
        $"{Kind}:{Model} [{string.Join(", ", Devices.Select(d => d.ToString()))}; npu {(UseNpu is { } npu ? npu ? "on" : "off" : "inherit")}]";
}

/// <summary>
/// A GPU (or NPU) a workload runs on, by whatever identities its runtime knows: the Windows adapter LUID (DirectML, Vulkan), the PCI address,
/// the Vulkan/NVML UUID and the name. The resource monitor's devices carry the same identities, so measurements and per-device limits match.
/// </summary>
public sealed record GpuDeviceRef(string? Luid = null, string? PciAddress = null, string? Uuid = null, string? Name = null)
{
    /// <summary>The primary key of the device in <see cref="GpuBudget"/>: the most specific identity known.</summary>
    public string Key => Luid is { Length: > 0 } ? "luid:" + Luid.ToLowerInvariant()
        : PciAddress is { Length: > 0 } ? "pci:" + PciAddress.ToLowerInvariant()
        : Uuid is { Length: > 0 } ? "uuid:" + Uuid.ToLowerInvariant()
        : "name:" + (Name ?? "gpu");

    /// <summary>Every identity of the device as keys (<c>luid:</c>, <c>pci:</c>, <c>uuid:</c>, <c>name:</c>), plus those the monitor linked to them.</summary>
    public IReadOnlyList<string> AllAliases()
    {
        var keys = new List<string>(4);
        if (Luid is { Length: > 0 }) keys.Add("luid:" + Luid.ToLowerInvariant());
        if (PciAddress is { Length: > 0 }) keys.Add("pci:" + PciAddress.ToLowerInvariant());
        if (Uuid is { Length: > 0 }) keys.Add("uuid:" + Uuid.ToLowerInvariant());
        if (Name is { Length: > 0 }) keys.Add("name:" + Name);
        foreach (var linked in GpuDeviceAliases.Linked(keys)) if (!keys.Contains(linked, StringComparer.OrdinalIgnoreCase)) keys.Add(linked);
        return keys;
    }

    /// <summary>The stable key of a per-device limit: the PCI address, else the UUID, else the name (never the LUID).</summary>
    public string StableKey => PciAddress is { Length: > 0 } ? "pci:" + PciAddress.ToLowerInvariant()
        : Uuid is { Length: > 0 } ? "uuid:" + Uuid.ToLowerInvariant()
        : "name:" + (Name ?? "gpu");
}

/// <summary>
/// The identities of each device the resource monitor saw (LUID, PCI address, UUID, name), so a workload that knows only its LUID (DirectML)
/// matches a per-device limit stored by PCI address. Filled by the monitoring module; empty in hosts without it (CLI, MCP over stdio).
/// </summary>
public static class GpuDeviceAliases
{
    private static volatile IReadOnlyList<string[]> groups = [];

    public static void Set(IEnumerable<IReadOnlyList<string>> devices) => groups = devices.Select(d => d.ToArray()).Where(d => d.Length > 0).ToList();

    /// <summary>The other keys of the devices any of <paramref name="keys"/> belongs to.</summary>
    public static IEnumerable<string> Linked(IReadOnlyList<string> keys)
    {
        foreach (var group in groups)
            if (group.Any(k => keys.Contains(k, StringComparer.OrdinalIgnoreCase)))
                foreach (var key in group) yield return key;
    }
}

/// <summary>
/// The project of the work running in the current asynchronous flow (an indexing run, a vector-space build): its overrides of the GPU and CPU
/// limits reach the embedding provider and the workers without passing them through every call.
/// </summary>
public sealed class ResourceLimitScope
{
    private static readonly AsyncLocal<ResourceLimitScope?> Ambient = new();

    private ResourceLimitScope(string? projectId, int? gpuPercent, int? cpuPercent)
    {
        ProjectId = projectId;
        GpuPercent = gpuPercent;
        CpuPercent = cpuPercent;
    }

    public string? ProjectId { get; }
    /// <summary>The project's GPU override (null: the feature's or the system's).</summary>
    public int? GpuPercent { get; }
    /// <summary>The project's CPU override (null: the feature's or the system's).</summary>
    public int? CpuPercent { get; }

    public static ResourceLimitScope? Current => Ambient.Value;

    /// <summary>Sets the scope for the current flow until disposed (nested scopes restore the outer one).</summary>
    public static IDisposable Enter(string? projectId, int? gpuPercent, int? cpuPercent)
    {
        var previous = Ambient.Value;
        Ambient.Value = new ResourceLimitScope(projectId, gpuPercent, cpuPercent);
        return new Restore(previous);
    }

    private sealed class Restore(ResourceLimitScope? previous) : IDisposable
    {
        public void Dispose() => Ambient.Value = previous;
    }
}

/// <summary>
/// Runs CPU-heavy background work at below-normal thread priority while the setting <c>BackgroundPriority</c> is on: the operating system then
/// serves web requests, Blazor circuits, search and other applications first; idle processors are still used completely.
/// </summary>
public static class BackgroundPriority
{
    /// <summary>
    /// Lowers the current thread's priority until disposed. Only for synchronous sections (no <c>await</c> inside): the priority is restored on
    /// the same thread, so a thread-pool thread never keeps it.
    /// </summary>
    public static Scope Enter()
    {
        if (!ResourceLimits.BackgroundPriority) return default;
        var thread = Thread.CurrentThread;
        try
        {
            if (thread.Priority != ThreadPriority.Normal) return default;
            thread.Priority = ThreadPriority.BelowNormal;
            return new Scope(thread);
        }
        catch (Exception ex) when (ex is ThreadStateException or PlatformNotSupportedException or System.Security.SecurityException)
        {
            return default;
        }
    }

    /// <summary>Gives a dedicated background thread below-normal priority (normal when the setting is off; no-op where not allowed).</summary>
    public static void Apply(Thread thread)
    {
        try { thread.Priority = ResourceLimits.BackgroundPriority ? ThreadPriority.BelowNormal : ThreadPriority.Normal; }
        catch (Exception ex) when (ex is ThreadStateException or PlatformNotSupportedException or System.Security.SecurityException) { }
    }

    public readonly struct Scope(Thread? thread) : IDisposable
    {
        public void Dispose()
        {
            if (thread is null || !ReferenceEquals(thread, Thread.CurrentThread)) return;
            try { thread.Priority = ThreadPriority.Normal; }
            catch (Exception ex) when (ex is ThreadStateException or PlatformNotSupportedException or System.Security.SecurityException) { }
        }
    }
}
