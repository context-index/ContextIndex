// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Resources;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Npu;

/// <summary>The state of an NPU execution provider here.</summary>
public static class NpuProviderStates
{
    /// <summary>Registered with ContextIndex's ONNX Runtime: its NPU can run prepared models.</summary>
    public const string Ready = "ready";
    /// <summary>Installed on the computer; registered at the first NPU use (local, no download).</summary>
    public const string Installed = "installed";
    /// <summary>Available for this NPU but not installed: an administrator installs it (download).</summary>
    public const string NotInstalled = "not-installed";
    /// <summary>Installing, registering or loading it failed (the detail says why).</summary>
    public const string Failed = "failed";
}

/// <summary>An NPU execution provider as administrators see it.</summary>
public sealed record NpuProviderStatus
{
    public required string Name { get; init; }
    public required string Vendor { get; init; }
    /// <summary>"AMD (VitisAI)".</summary>
    public required string DisplayName { get; init; }
    /// <summary>windows-ml (Windows ML catalog), configured (<c>ContextIndex:Embeddings:Npu:ProviderLibraries</c>) or built-in (CoreML).</summary>
    public required string Source { get; init; }
    /// <summary><see cref="NpuProviderStates"/>.</summary>
    public required string State { get; init; }
    public string? Version { get; init; }
    public bool Certified { get; init; }
    /// <summary>Why it failed, or what an administrator can do (English).</summary>
    public string? Detail { get; init; }
    /// <summary>An administrator can install it here.</summary>
    public bool CanInstall { get; init; }
}

/// <summary>An NPU an execution provider registered (what ContextIndex can place models on).</summary>
/// <param name="Id">Stable id: <c>npu:&lt;vendor id&gt;-&lt;device id&gt;</c> (hex), or <c>npu:apple-ane</c>.</param>
/// <param name="Luid">The Windows adapter LUID (the monitor's counters and the resource limits match it), when the provider reports it.</param>
/// <param name="ProviderName">The provider's short display name ("AMD (VitisAI)").</param>
public sealed record NpuDeviceStatus(string Id, string Name, string Vendor, uint VendorId, uint DeviceId, string Provider, string? Luid, string? ProviderVersion,
    string ProviderName = "");

/// <summary>What this process can do with NPUs.</summary>
public sealed record NpuEnvironment
{
    /// <summary>The NPU support is switched on (<c>ContextIndex:Embeddings:Npu:Enabled</c>).</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>
    /// Why no NPU execution provider can be used here (<see cref="NpuSupportReasons"/>: <c>npu-plugin-required</c> when no NPU
    /// plugin is installed or selected, <c>npu-plugin-unlicensed</c> without its licence), null when one can (or might after an install).
    /// </summary>
    public string? Unavailable { get; init; }
    public string? Detail { get; init; }
    public IReadOnlyList<NpuProviderStatus> Providers { get; init; } = [];
    /// <summary>The NPUs of the registered providers.</summary>
    public IReadOnlyList<NpuDeviceStatus> Devices { get; init; } = [];
    /// <summary>The providers were registered (devices are only known after that).</summary>
    public bool Registered { get; init; }
    public string OnnxRuntimeVersion { get; init; } = "";
    /// <summary>The plugin that provides NPU acceleration (shown when it is needed).</summary>
    public string PluginId { get; init; } = NpuExecutionProviders.PluginId;
    public string PluginName { get; init; } = NpuExecutionProviders.PluginName;
    /// <summary>The plugin is installed, selected and licensed (or in its trial): its providers are listed.</summary>
    public bool PluginActive { get; init; }
    /// <summary>Whole days left of the plugin's trial licence (null: not a trial, or no usable licence).</summary>
    public int? TrialDaysLeft { get; init; }
    /// <summary>When the plugin's trial licence ends (or ended), null when the plugin has no trial licence.</summary>
    public DateTimeOffset? TrialEndsAt { get; init; }
}

/// <summary>An ONNX Runtime execution-provider device (testable view of <c>OrtEpDevice</c>).</summary>
public sealed record OrtEpDeviceInfo(string EpName, string EpVendor, string Type, uint VendorId, uint DeviceId, string? Description,
    IReadOnlyDictionary<string, string> Metadata);

/// <summary>The process-wide ONNX Runtime environment's plugin execution providers (replaced in tests).</summary>
public interface IOrtEpRegistry
{
    /// <summary>Registers a provider library under <paramref name="name"/> (once per process).</summary>
    void Register(string name, string libraryPath);
    IReadOnlyList<OrtEpDeviceInfo> Devices();
    /// <summary>Adds the provider of the device (by provider name and PCI ids) to the session options with its options.</summary>
    void Append(SessionOptions options, string provider, uint vendorId, uint deviceId, IReadOnlyDictionary<string, string> providerOptions);
    string Version { get; }

    /// <summary>
    /// Adds a provider's GPU device (by provider name, PCI ids and - when several GPUs share the ids - the adapter LUID) to the session options
    /// (the GPU acceleration packs, extension point <c>execution-providers</c>).
    /// </summary>
    void AppendGpu(SessionOptions options, string provider, uint vendorId, uint deviceId, string? luid, IReadOnlyDictionary<string, string> providerOptions) =>
        throw new NotSupportedException("This registry cannot add GPU devices.");
}

/// <summary>
/// The real <see cref="OrtEnv"/>. A library is registered once per process and name, whoever asks (the NPU support and the GPU acceleration
/// packs share one ONNX Runtime and can name the same provider: OpenVINO of the Windows ML catalog serves Intel NPUs and GPUs); a second
/// registration under a registered name is a no-op (the provider's devices are there already; ONNX Runtime refuses a name twice).
/// </summary>
public sealed class OrtEpRegistry : IOrtEpRegistry
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Registered = new(StringComparer.Ordinal);
    private static readonly Lock RegisterGate = new();

    /// <summary>The libraries registered in this process (name → path of the first registration).</summary>
    public static IReadOnlyDictionary<string, string> Libraries => Registered;

    public void Register(string name, string libraryPath)
    {
        lock (RegisterGate)
        {
            if (Registered.ContainsKey(name)) return;
            OnnxTelemetry.DisableEvents().RegisterExecutionProviderLibrary(name, libraryPath);
            Registered[name] = libraryPath;
        }
    }

    public IReadOnlyList<OrtEpDeviceInfo> Devices() => OnnxTelemetry.DisableEvents().GetEpDevices()
        .Select(d => new OrtEpDeviceInfo(d.EpName, d.EpVendor, d.HardwareDevice.Type.ToString(), d.HardwareDevice.VendorId, d.HardwareDevice.DeviceId,
            d.HardwareDevice.Metadata.Entries.GetValueOrDefault("Description"),
            d.HardwareDevice.Metadata.Entries.Concat(d.EpMetadata.Entries).GroupBy(e => e.Key).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal)))
        .ToList();

    public void Append(SessionOptions options, string provider, uint vendorId, uint deviceId, IReadOnlyDictionary<string, string> providerOptions)
    {
        var device = OnnxTelemetry.DisableEvents().GetEpDevices().FirstOrDefault(d => d.EpName == provider && d.HardwareDevice.Type == OrtHardwareDeviceType.NPU
                                                                         && d.HardwareDevice.VendorId == vendorId && d.HardwareDevice.DeviceId == deviceId)
                     ?? throw new InvalidOperationException($"{provider} has no NPU {vendorId:x4}:{deviceId:x4} in this process.");
        options.AppendExecutionProvider(OnnxTelemetry.DisableEvents(), [device], providerOptions.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
    }

    public string Version => OnnxTelemetry.DisableEvents().GetVersionString();

    public void AppendGpu(SessionOptions options, string provider, uint vendorId, uint deviceId, string? luid, IReadOnlyDictionary<string, string> providerOptions)
    {
        var candidates = OnnxTelemetry.DisableEvents().GetEpDevices().Where(d => d.EpName == provider && d.HardwareDevice.Type == OrtHardwareDeviceType.GPU
                                                                    && d.HardwareDevice.VendorId == vendorId && (deviceId == 0 || d.HardwareDevice.DeviceId == deviceId)).ToList();
        // ONNX Runtime reports the LUID in decimal; the host's devices carry DeviceIdentity.Luid ("0x00000000_0x00016cc4").
        var device = (luid is not null && candidates.Count > 1
                         ? candidates.FirstOrDefault(d => d.HardwareDevice.Metadata.Entries.GetValueOrDefault("LUID") is { } raw
                                                          && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && DeviceIdentity.Luid(value) == luid)
                         : null)
                     ?? candidates.FirstOrDefault()
                     ?? throw new InvalidOperationException($"{provider} has no GPU {vendorId:x4}:{deviceId:x4} in this process.");
        options.AppendExecutionProvider(OnnxTelemetry.DisableEvents(), [device], providerOptions.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
    }
}

/// <summary>The NPU acceleration pack in use (extension point <c>npu-acceleration</c>) and the folder it was installed into.</summary>
public sealed record NpuPackHandle(INpuAccelerationPack Pack, string Key, string? Directory);

/// <summary>
/// The host side of the <c>npu-acceleration</c> extension point: asks the selected pack (an NPU plugin) which NPU
/// execution providers exist here and installs one on request; registers their libraries with ContextIndex's own ONNX Runtime (one ONNX
/// Runtime per process), lists their NPUs and applies the pack's session options. Without the pack, or without its licence, no NPU is used
/// (<see cref="NpuSupportReasons.PluginRequired"/>, <see cref="NpuSupportReasons.PluginUnlicensed"/>) and every setting stays.
/// </summary>
public sealed class NpuExecutionProviders
{
    public const string PluginId = "contextindex.npu-acceleration";
    public const string PluginName = "NPU acceleration";
    /// <summary>Windows 11 24H2: the first version whose Windows ML catalog has NPU execution providers.</summary>
    public const int MinimumWindowsBuild = 26100;

    private readonly Func<NpuPackHandle?> pack;
    private readonly IOrtEpRegistry registry;
    private readonly NpuOptions options;
    private readonly string dataDirectory;
    private readonly ILogger logger;
    private readonly Lock gate = new();
    private readonly Dictionary<string, string> registered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> failures = new(StringComparer.Ordinal);
    private NpuEnvironment? last;
    private string? lastPack;
    private long version;

    private readonly Func<PluginLicenseStatus?> license;

    /// <param name="license">The licence status the selected NPU plugin last reported (trial days, trial ended), null when unknown.</param>
    public NpuExecutionProviders(Func<NpuPackHandle?> pack, IOrtEpRegistry registry, NpuOptions options, string dataDirectory, ILogger? logger = null,
        Func<PluginLicenseStatus?>? license = null)
    {
        this.pack = pack;
        this.license = license ?? (() => null);
        this.registry = registry;
        this.options = options;
        this.dataDirectory = dataDirectory;
        this.logger = logger ?? NullLogger.Instance;
    }

    /// <summary>The instance of this process (set by the host; null in hosts without NPU support).</summary>
    public static NpuExecutionProviders? Shared { get; set; }

    /// <summary>Incremented whenever providers are registered or installed (a loaded model's plan is made again).</summary>
    public long Version => Interlocked.Read(ref version);

    /// <summary>Where compiled models of a provider are cached.</summary>
    public string CacheDirectory(string provider) =>
        Path.Combine(dataDirectory, "npu", "cache", provider.Replace("ExecutionProvider", "", StringComparison.Ordinal).ToLowerInvariant());

    /// <summary>
    /// The last detection (made without registering anything when there is none, or when the pack changed). Never throws: page renders (the top
    /// bar, the settings) read it, so a failure (a host that is shutting down, a pack that fails) is a detection without the pack.
    /// </summary>
    public NpuEnvironment Current
    {
        get
        {
            try
            {
                return Volatile.Read(ref last) is { } known && lastPack == Pack()?.Key ? known : Detect(register: false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "The NPU environment could not be detected");
                return Volatile.Read(ref last) ?? new NpuEnvironment { Unavailable = NpuSupportReasons.ProviderFailed, Detail = ex.Message };
            }
        }
    }

    /// <summary>The pack in use; null also when it cannot be resolved (the host's services were disposed: shutdown, another test host).</summary>
    private NpuPackHandle? Pack()
    {
        try
        {
            return pack();
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Detects the providers; with <paramref name="register"/> the installed ones are made loadable by the pack and registered with ONNX Runtime
    /// (loads their libraries; local, never a download) and their NPUs are listed.
    /// </summary>
    public NpuEnvironment Detect(bool register)
    {
        lock (gate)
        {
            var environment = DetectLocked(register);
            Volatile.Write(ref last, environment);
            lastPack = Pack()?.Key;
            return environment;
        }
    }

    /// <summary>Installs a provider the pack offers (an administrator's explicit action; may download) and registers it.</summary>
    public NpuEnvironment Install(string provider, CancellationToken cancellationToken)
    {
        if (!options.Enabled) throw new InvalidOperationException("NPU support is switched off (ContextIndex:Embeddings:Npu:Enabled = false).");
        var handle = Pack() ?? throw new InvalidOperationException("NPU acceleration needs a plugin of the npu-acceleration extension point.");
        var detection = Run(() => handle.Pack.InstallAsync(Request(handle, prepare: true), provider, cancellationToken));
        logger.LogInformation("NPU execution provider {Provider} installed: {State}.", LogText.OneLine(provider), detection.Providers.FirstOrDefault(p => p.Name == provider)?.State);
        lock (gate) failures.Remove(provider);
        var environment = Detect(register: true);
        Interlocked.Increment(ref version);
        return environment;
    }

    /// <summary>The registered NPU of a device id, else null (registers the providers first when needed).</summary>
    public NpuDeviceStatus? FindDevice(string id)
    {
        var environment = Current;
        if (!environment.Registered && environment.Unavailable is null) environment = Detect(register: true);
        return environment.Devices.FirstOrDefault(d => d.Id == id);
    }

    /// <summary>The NPU models are placed on: the first registered one (registers the providers first when needed).</summary>
    public NpuDeviceStatus? PreferredDevice()
    {
        var environment = Current;
        if (!environment.Registered && environment.Unavailable is null) environment = Detect(register: true);
        return environment.Devices.FirstOrDefault();
    }

    /// <summary>The pack's session options of one shape of a model on a device (throws when the pack is gone or refuses: the caller falls back).</summary>
    public NpuSessionDescription Describe(NpuDeviceStatus device, string model, NpuShape shape, string cacheKey)
    {
        var handle = Pack() ?? throw new InvalidOperationException("NPU acceleration needs a plugin of the npu-acceleration extension point.");
        var cache = CacheDirectory(device.Provider);
        Directory.CreateDirectory(cache);
        return Run(() => handle.Pack.DescribeSessionAsync(new NpuSessionRequest(device.Provider, device.ProviderVersion, model, shape.Batch, shape.Sequence, cache, cacheKey),
            CancellationToken.None));
    }

    /// <summary>Adds the NPU's provider to <paramref name="sessionOptions"/> as the pack described it.</summary>
    public void Apply(SessionOptions sessionOptions, NpuDeviceStatus device, NpuSessionDescription description) =>
        Apply(sessionOptions, registry, device.Provider, device.VendorId, device.DeviceId, description);

    /// <summary>Applies a session description (also in the preparation worker, which has no pack).</summary>
    public static void Apply(SessionOptions sessionOptions, IOrtEpRegistry registry, string provider, uint vendorId, uint deviceId, NpuSessionDescription description)
    {
        foreach (var (key, value) in description.SessionConfig) sessionOptions.AddSessionConfigEntry(key, value);
        var providerOptions = description.ProviderOptions.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (description.AppendByName) sessionOptions.AppendExecutionProvider(provider == "CoreMLExecutionProvider" ? "CoreML" : provider, providerOptions);
        else registry.Append(sessionOptions, provider, vendorId, deviceId, providerOptions);
    }

    /// <summary>The library a provider was registered from (the preparation worker registers it the same way).</summary>
    public string? LibraryOf(string provider)
    {
        lock (gate) return registered.GetValueOrDefault(provider);
    }

    /// <summary>
    /// Whether this system could run NPU execution providers at all (without the plugin): Windows 11 24H2+ on x64/arm64, macOS on Apple
    /// Silicon, Linux (OpenVINO's library for Intel NPUs). Null when it could, else why not.
    /// </summary>
    public static string? SystemUnsupported() =>
        OperatingSystem.IsWindows()
            ? !OperatingSystem.IsWindowsVersionAtLeast(10, 0, MinimumWindowsBuild)
                ? $"NPU execution providers need Windows 11 24H2 (build {MinimumWindowsBuild}) or later; this is build {Environment.OSVersion.Version.Build}"
                : RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64) ? $"no NPU execution providers exist for {RuntimeInformation.ProcessArchitecture}" : null
            : OperatingSystem.IsMacOS()
                ? RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? null : "Intel Macs have no Neural Engine"
                : OperatingSystem.IsLinux() ? null : "no NPU execution provider exists for this system";

    private NpuEnvironment DetectLocked(bool register)
    {
        var ort = SafeVersion();
        if (!options.Enabled)
            return new NpuEnvironment { Enabled = false, Unavailable = NpuSupportReasons.Disabled, Detail = "ContextIndex:Embeddings:Npu:Enabled is false.", OnnxRuntimeVersion = ort };
        if (SystemUnsupported() is { } unsupported)
            return new NpuEnvironment { Unavailable = NpuSupportReasons.UnsupportedOs, Detail = unsupported + ".", OnnxRuntimeVersion = ort };
        var handle = Pack();
        var status = SafeLicense();
        var trialEndsAt = status is { Trial: true } ? status.ValidUntil : null;
        // The trial ended: the resolver no longer offers the pack (its licence is not usable) and the pack refuses; every setting stays.
        if (status is { State: PluginLicenseStates.TrialEnded } || (status is { Trial: true } && !status.IsUsable))
            return new NpuEnvironment
            {
                Unavailable = NpuSupportReasons.TrialEnded, OnnxRuntimeVersion = ort, TrialEndsAt = trialEndsAt,
                Detail = "Trial ended: models run on the GPU or the processor again; every setting is kept.",
            };
        if (handle is null)
            return new NpuEnvironment
            {
                Unavailable = NpuSupportReasons.PluginRequired, OnnxRuntimeVersion = ort,
                Detail = "NPU acceleration needs a plugin of the npu-acceleration extension point: install one (Administration › Plugins) and select it under Extension points.",
            };
        NpuPackDetection detection;
        try
        {
            detection = Run(() => handle.Pack.DetectAsync(Request(handle, register), CancellationToken.None));
        }
        catch (PluginWorkRefusedException ex)
        {
            return new NpuEnvironment { Unavailable = NpuSupportReasons.PluginUnlicensed, Detail = ex.Message, OnnxRuntimeVersion = ort };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The NPU acceleration pack {Pack} failed to detect the NPU execution providers", handle.Key);
            return new NpuEnvironment { Unavailable = NpuSupportReasons.ProviderFailed, Detail = "The NPU plugin failed: " + ex.Message, OnnxRuntimeVersion = ort, PluginActive = true };
        }

        var providers = new List<NpuProviderStatus>();
        foreach (var offered in detection.Providers)
        {
            var state = offered.State switch
            {
                NpuPackProviderStates.NotInstalled => NpuProviderStates.NotInstalled,
                NpuPackProviderStates.Failed => NpuProviderStates.Failed,
                _ => registered.ContainsKey(offered.Name) || offered.Source == "built-in" ? NpuProviderStates.Ready : NpuProviderStates.Installed,
            };
            if (register && offered.State == NpuPackProviderStates.Ready && offered.LibraryPath is { Length: > 0 } library && !registered.ContainsKey(offered.Name))
                state = TryRegister(offered.Name, library) ? NpuProviderStates.Ready : NpuProviderStates.Failed;
            if (state == NpuProviderStates.Installed && failures.ContainsKey(offered.Name)) state = NpuProviderStates.Failed;
            providers.Add(new NpuProviderStatus
            {
                Name = offered.Name, Vendor = offered.Vendor, DisplayName = offered.DisplayName, Source = offered.Source, State = state, Version = offered.Version,
                Certified = offered.Certified, CanInstall = offered.CanInstall, Detail = failures.GetValueOrDefault(offered.Name) ?? offered.Detail,
            });
        }
        var unavailable = providers.Count == 0 ? detection.Unavailable ?? NpuSupportReasons.NoOnnxNpuProvider
            : providers.Any(p => p.State is NpuProviderStates.Ready or NpuProviderStates.Installed) ? null
            : providers.Any(p => p.State == NpuProviderStates.NotInstalled) ? NpuSupportReasons.ProviderNotInstalled
            : NpuSupportReasons.ProviderFailed;
        var detail = providers.Count == 0 ? detection.Detail : unavailable == NpuSupportReasons.ProviderFailed ? providers.Select(p => p.Detail).FirstOrDefault(d => d is not null) : null;
        return new NpuEnvironment
        {
            Unavailable = unavailable, Detail = detail, Providers = providers, Devices = Devices(providers), Registered = register || registered.Count > 0,
            OnnxRuntimeVersion = ort, PluginActive = true, TrialEndsAt = trialEndsAt, TrialDaysLeft = status?.TrialDaysLeft(DateTimeOffset.UtcNow),
        };
    }

    private PluginLicenseStatus? SafeLicense()
    {
        try { return license(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>
    /// Whether the plugin is active (licensed or in its trial) for a page render: false on any failure. Renders must never throw (a thrown
    /// exception ends the Blazor circuit of the page).
    /// </summary>
    public bool PluginActiveSafe()
    {
        try { return Current.PluginActive; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    private NpuPackRequest Request(NpuPackHandle handle, bool prepare) => new(
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : OperatingSystem.IsLinux() ? "linux" : "other",
        RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0, SafeVersion(),
        Path.Combine(dataDirectory, "npu", "pack"), handle.Directory, options.ProviderLibraries, prepare);

    private IReadOnlyList<NpuDeviceStatus> Devices(IReadOnlyList<NpuProviderStatus> providers)
    {
        var devices = new List<NpuDeviceStatus>();
        if (providers.FirstOrDefault(p => p.Source == "built-in" && p.State == NpuProviderStates.Ready) is { } builtIn)
            devices.Add(new NpuDeviceStatus("npu:apple-ane", "Apple Neural Engine", builtIn.Vendor, 0x106B, 0, builtIn.Name, null, builtIn.Version, builtIn.DisplayName));
        if (registered.Count == 0) return devices;
        try
        {
            foreach (var device in registry.Devices().Where(d => d.Type == "NPU" && registered.ContainsKey(d.EpName)))
            {
                var provider = providers.FirstOrDefault(p => p.Name == device.EpName);
                string? luid = device.Metadata.TryGetValue("LUID", out var raw) && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                    ? DeviceIdentity.Luid(value) : null;
                var id = string.Create(CultureInfo.InvariantCulture, $"npu:{device.VendorId:x4}-{device.DeviceId:x4}");
                if (devices.Any(d => d.Id == id)) continue;
                devices.Add(new NpuDeviceStatus(id, device.Description?.Trim() is { Length: > 0 } name ? name : (provider?.Vendor ?? device.EpVendor) + " NPU",
                    provider?.Vendor ?? device.EpVendor, device.VendorId, device.DeviceId, device.EpName, luid, provider?.Version, provider?.DisplayName ?? device.EpName));
            }
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            logger.LogWarning(ex, "The NPU devices of the registered execution providers could not be listed");
        }
        return devices;
    }

    private bool TryRegister(string name, string library)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            registry.Register(name, library);
            registered[name] = library;
            failures.Remove(name);
            Interlocked.Increment(ref version);
            logger.LogInformation("NPU execution provider {Provider} registered from {Library} in {Ms:0} ms.", name, library, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return true;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or ArgumentException)
        {
            failures[name] = "Registering the provider with ONNX Runtime failed: " + ex.Message;
            logger.LogWarning("The NPU execution provider {Provider} could not be registered from {Library}: {Reason}", name, library, ex.Message);
            return false;
        }
    }

    /// <summary>Runs a pack call on the thread pool and waits (the provider's model load is synchronous); the pack's exception surfaces as itself.</summary>
    private static T Run<T>(Func<Task<T>> call)
    {
        try
        {
            return Task.Run(call).GetAwaiter().GetResult();
        }
        catch (AggregateException ex) when (ex.InnerExceptions.Count == 1)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerExceptions[0]).Throw();
            throw;
        }
    }

    private string SafeVersion()
    {
        try { return registry.Version; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return "unknown"; }
    }
}
