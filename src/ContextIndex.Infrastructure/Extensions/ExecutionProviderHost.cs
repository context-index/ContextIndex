// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Infrastructure.Npu;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>A pack's report for the administration page and the API.</summary>
/// <param name="Key">The contribution key (<c>&lt;plugin id&gt;/&lt;extension id&gt;</c>).</param>
public sealed record ExecutionProviderPackReport(string Key, string PluginId, string PluginName, string Version, string? Name, int ContractVersion,
    IReadOnlyList<string> Providers, IReadOnlyDictionary<string, string> Usable, IReadOnlyList<string> Problems, IReadOnlyList<ExecutionProviderOffer> Offers,
    IReadOnlyList<ExecutionProviderComponent> Components);

/// <summary>Which provider a GPU uses.</summary>
/// <param name="Selection"><see cref="ExecutionProviderSelections.Auto"/>, <see cref="ExecutionProviderSelections.BuiltIn"/> or <c>&lt;key&gt;#&lt;provider&gt;</c>.</param>
/// <param name="EffectiveKey">The pack in use for the device (null: the built-in execution).</param>
/// <param name="Reason">Why the selection is not in effect (English), null when it is.</param>
public sealed record ExecutionProviderDeviceChoice(string DeviceId, string DeviceName, string? Vendor, string Selection, string? EffectiveKey, string? EffectiveProvider,
    string? Reason);

/// <summary>An install of a pack's component (in memory; the audit log keeps the record).</summary>
/// <param name="State">running, succeeded or failed.</param>
public sealed record ExecutionProviderInstallStatus(string Key, string Component, string State, string? Stage, long BytesDone, long BytesTotal, DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt, string? Error, string Actor);

/// <summary>The GPUs, every active acceleration pack, the per-device choice and the installs (administration page, API, CLI).</summary>
/// <param name="Key">The first pack's key (contract 1 view; see <see cref="Packs"/>).</param>
/// <param name="BuiltIn">The built-in execution of this platform (directml, coreml or cpu).</param>
public sealed record ExecutionProviderReport(string? Key, string? Name, IReadOnlyList<string> Providers, IReadOnlyDictionary<string, string> Usable,
    IReadOnlyList<string> Problems, IReadOnlyList<ExecutionDevice> Devices, string BuiltIn)
{
    public IReadOnlyList<ExecutionProviderPackReport> Packs { get; init; } = [];
    public IReadOnlyList<ExecutionProviderDeviceChoice> Choices { get; init; } = [];
    public IReadOnlyList<ExecutionProviderInstallStatus> Installs { get; init; } = [];
    /// <summary>The ONNX Runtime of this process (one per process; every pack's provider must work with it).</summary>
    public string OnnxRuntimeVersion { get; init; } = "";
    /// <summary>windows, linux, macos or other.</summary>
    public string Platform { get; init; } = "other";
    /// <summary>Where the host runs as far as the GPUs are concerned (<see cref="ExecutionEnvironments"/>: native, wsl2 or container).</summary>
    public string Environment { get; init; } = ExecutionEnvironments.Native;
}

/// <summary>The administrators' per-device choice (document <c>extension-points.execution-providers.devices</c>).</summary>
public sealed class ExecutionProviderSelections
{
    public const string Auto = "auto";
    public const string BuiltIn = "built-in";

    /// <summary>Device id → <see cref="BuiltIn"/> or <c>&lt;key&gt;#&lt;provider&gt;</c> (absent: <see cref="Auto"/>).</summary>
    public Dictionary<string, string> Devices { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>A per-device change (API, UI, CLI).</summary>
/// <param name="DeviceId">The GPU's device id (<see cref="ExecutionDevice.Id"/>).</param>
/// <param name="Selection"><see cref="ExecutionProviderSelections.Auto"/>, <see cref="ExecutionProviderSelections.BuiltIn"/> or <c>&lt;key&gt;#&lt;provider&gt;</c>.</param>
public sealed record ExecutionProviderDeviceRequest(string? DeviceId, string? Selection);

/// <summary>An administrator's install of a pack's component.</summary>
/// <param name="Key">The pack (<c>&lt;plugin id&gt;/&lt;extension id&gt;</c>).</param>
/// <param name="Component">The component id the detection lists.</param>
/// <param name="AcceptLicenses">The administrator accepted the vendor licences the component lists.</param>
public sealed record ExecutionProviderInstallRequestBody(string Key, string Component, bool AcceptLicenses);

/// <summary>
/// The <c>execution-providers</c> extension point: every selected acceleration pack (one per vendor: NVIDIA, AMD, Intel) together. The host
/// asks each what it can use on this machine, keeps the administrators' choice per GPU (automatic, the built-in provider or one pack's
/// provider), registers the packs' provider libraries with its own ONNX Runtime (one ONNX Runtime per process; shared with the NPU support),
/// configures the ONNX Runtime sessions of GPU embedding models with the chosen pack, installs the packs' components on an administrator's
/// request (audited) and chooses the native llama.cpp build of chat models. The built-in choice (DirectML on Windows, CoreML on macOS, the
/// CPU; Vulkan or the CPU for chat) stays whenever there is no pack, it declines, fails or throws. On Linux the host also lists the NVIDIA GPUs
/// that only nvidia-smi, the NVIDIA kernel driver or WSL 2's driver library show (<see cref="LinuxGpuEnvironment"/>; WSL 2 has no DRM devices,
/// so the Vulkan probe may list none) and tells the packs where it runs (<see cref="ExecutionProviderDetectionRequest.Environment"/>). A change of an
/// offer's state (a provider that becomes unavailable, ready or failed) is audited as <c>execution-provider.offer-state-changed</c> (old → new, why).
/// </summary>
public sealed class ExecutionProviderHost
{
    public const string SelectionsDocument = "execution-providers.devices";
    private static readonly TimeSpan DetectionLifetime = TimeSpan.FromSeconds(30);

    private readonly IExtensionPointResolver resolver;
    private readonly IEmbeddingGpuDetector detector;
    private readonly ILogger<ExecutionProviderHost> logger;
    private readonly ExtensionUsageMeter? meter;
    private readonly IServiceProvider? services;
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, bool Prepared, ExecutionProviderDetection Detection)> detections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ExecutionProviderInstallStatus> installs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> registrationFailures = new(StringComparer.Ordinal);
    // Device id + '#' + provider → why the provider could not run the model there (this process; a pack update or install clears it).
    private readonly ConcurrentDictionary<string, string> sessionFailures = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> configuredBy = new(StringComparer.Ordinal);
    // Pack key + device + provider → the offer state last seen in this process (audited when it changes).
    private readonly ConcurrentDictionary<string, string> offerStates = new(StringComparer.Ordinal);
    private long version;
    // The pack that last chose a native chat build (a failure to load it is reported against it).
    private volatile string? chatPackKey;
    // The pack that last offered a native chat build to the chat runtime's GPU probe (a build it no longer offers when the runtime loads is
    // reported against it).
    private volatile string? offeredChatPackKey;

    /// <summary>
    /// The LLamaSharp package version this host is built with (<c>Directory.Packages.props</c>; a test keeps them equal). A pack's llama.cpp
    /// build must match it. Never read from the loaded assembly: LLamaSharp's assembly version is 0.0.0.0, and the assembly is not loaded
    /// before the first chat model (the pack then saw no version in the GPU probe and "0.0.0" when the native runtime loaded, offered its
    /// CUDA build to the one and refused it to the other: chat stayed on the CPU, Kaggle 2x Tesla T4, 2026-12-03).
    /// </summary>
    public const string LlamaSharpVersion = "0.30.0";

    /// <summary>
    /// Linux: the GPU environment and the NVIDIA GPUs found without the DRM inventory (null: this machine's, <see cref="LinuxGpuEnvironment.Current"/>;
    /// tests replace it).
    /// </summary>
    public Func<LinuxGpuReport>? LinuxReport { get; init; }

    public ExecutionProviderHost(IExtensionPointResolver resolver, IEmbeddingGpuDetector detector, ILogger<ExecutionProviderHost> logger,
        ExtensionUsageMeter? meter = null, IServiceProvider? services = null)
    {
        this.resolver = resolver;
        this.detector = detector;
        this.logger = logger;
        this.meter = meter;
        this.services = services;
    }

    /// <summary>The built-in execution of this platform.</summary>
    public static string BuiltIn => OperatingSystem.IsWindows() ? "directml" : OperatingSystem.IsMacOS() ? "coreml" : "cpu";

    /// <summary>windows, linux, macos or other.</summary>
    public static string Platform => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "other";

    /// <summary>Incremented when an install, a registration or a per-device choice changed what the packs can do (loaded models are planned again).</summary>
    public long Version => Interlocked.Read(ref version);

    /// <summary>The ONNX Runtime registry (shared with the NPU support; replaced in tests).</summary>
    private IOrtEpRegistry Registry => services?.GetService<IOrtEpRegistry>() ?? DefaultRegistry;
    private static readonly IOrtEpRegistry DefaultRegistry = new OrtEpRegistry();

    /// <summary>
    /// The GPUs as packs see them: the embedding devices of the hardware probe (the Vulkan device's stable id when matched; on Linux and
    /// macOS the Vulkan devices), else the DXGI adapters.
    /// </summary>
    public IReadOnlyList<ExecutionDevice> Devices()
    {
        List<ExecutionDevice> listed = [];
        try
        {
            if (services?.GetService<EmbeddingHardwareProbe>()?.Last is { } environment)
            {
                var gpus = environment.SystemGpus.Count > 0 ? environment.SystemGpus : environment.Gpus;
                listed = gpus.Where(g => g.Backend != EmbeddingGpuBackend.CoreML && g.Backend != EmbeddingGpuBackend.Npu).Select(DeviceOf).ToList();
            }
            if (listed.Count == 0)
                listed = detector.Adapters().Where(a => !a.Software)
                    .Select(a => new ExecutionDevice("dxgi:" + a.Index, a.Name, Vendor(a.VendorId), a.Index, a.DedicatedVideoMemory, a.DedicatedVideoMemory < 512L << 20)
                    {
                        VendorId = a.VendorId, DeviceId = a.DeviceId, Luid = a.Luid, DriverVersion = a.DriverVersion,
                    }).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Listing the GPUs for the execution provider packs failed");
        }
        if (OperatingSystem.IsLinux() && listed.Count == 0)
        {
            // Hyper-V's synthetic display adapter (Microsoft, 0x1414) is no GPU, like the software adapters left out on Windows.
            listed.AddRange(new LinuxGpuEnvironment().Cards().Where(card => card.VendorId != 0x1414).Select(card =>
                new ExecutionDevice(card.Id, card.Name, card.Vendor, -1, card.MemoryTotalBytes ?? 0, card.DeviceType == GpuDeviceTypes.Integrated)
                {
                    VendorId = (uint)(card.VendorId ?? 0), DriverVersion = card.DriverVersion,
                }));
        }
        return WithLinuxNvidia(listed, Linux());
    }

    /// <summary>
    /// Linux: the NVIDIA GPUs of <see cref="LinuxGpuEnvironment"/> (nvidia-smi, the kernel driver, WSL 2's driver library) when no listed device
    /// is an NVIDIA GPU (WSL 2 has no DRM devices, the Vulkan probe may list none): <c>nvidia:&lt;uuid&gt;</c> (or <c>nvidia:&lt;index&gt;</c>).
    /// </summary>
    internal static List<ExecutionDevice> WithLinuxNvidia(List<ExecutionDevice> listed, LinuxGpuReport? report)
    {
        if (report is null || report.Nvidia.Count == 0) return listed;
        if (listed.Any(IsNvidia))
        {
            // A DRM card of the NVIDIA driver has no product name and no memory size in sysfs (a container shows "NVIDIA (card0)"): the
            // report's nvidia-smi entry with the same PCI address supplies them. The id stays, so every choice keeps applying.
            for (var i = 0; i < listed.Count; i++)
                if (IsNvidia(listed[i]) && listed[i].Id.StartsWith("pci:", StringComparison.Ordinal)
                    && report.Nvidia.FirstOrDefault(g => g.PciAddress is { } pci && string.Equals("pci:" + pci, listed[i].Id, StringComparison.OrdinalIgnoreCase)) is { } known)
                    listed[i] = listed[i] with
                    {
                        Name = known.Name, MemoryBytes = known.MemoryTotalBytes is > 0 ? known.MemoryTotalBytes.Value : listed[i].MemoryBytes,
                        DriverVersion = listed[i].DriverVersion ?? known.DriverVersion,
                    };
            return DistinctNvidia(listed, report);
        }
        foreach (var gpu in report.Nvidia)
            listed.Add(new ExecutionDevice("nvidia:" + (gpu.Uuid ?? gpu.Index.ToString(CultureInfo.InvariantCulture)), gpu.Name, "NVIDIA", -1, gpu.MemoryTotalBytes ?? 0, false)
            {
                VendorId = 0x10DE, DriverVersion = gpu.DriverVersion,
            });
        return listed;
    }

    /// <summary>
    /// The driver's GPU (nvidia-smi, NVML) a listed device is: by its id, whichever source named it (<c>pci:&lt;address&gt;</c> of a DRM card,
    /// <c>nvidia:&lt;uuid&gt;</c> of the driver, <c>uuid:&lt;uuid&gt;</c> of a device the hardware probe numbered, the chat runtime's ids).
    /// </summary>
    internal static LinuxNvidiaGpu? KnownNvidia(ExecutionDevice d, LinuxGpuReport? report) => report?.Nvidia.FirstOrDefault(g =>
        (g.PciAddress is { } pci && string.Equals("pci:" + pci, d.Id, StringComparison.OrdinalIgnoreCase))
        || (g.Uuid is { } uuid && string.Equals(DeviceIdentity.UuidPrefix + uuid, d.Id, StringComparison.OrdinalIgnoreCase))
        || string.Equals("nvidia:" + (g.Uuid ?? g.Index.ToString(CultureInfo.InvariantCulture)), d.Id, StringComparison.Ordinal));

    /// <summary>
    /// Every NVIDIA GPU once: devices that are the same GPU of the driver (one listed by its UUID, the other by its PCI address or the
    /// driver's id) become the first of them, and a device only known by its name (<c>name:</c>: a source without a hardware id) is left out
    /// when the driver's GPUs of that name are all listed already. Other devices stay as they are.
    /// </summary>
    internal static List<ExecutionDevice> DistinctNvidia(List<ExecutionDevice> listed, LinuxGpuReport? report)
    {
        if (report is null || report.Nvidia.Count == 0) return listed;
        var seen = new HashSet<LinuxNvidiaGpu>();
        var result = new List<ExecutionDevice>(listed.Count);
        foreach (var device in listed)
            if (!IsNvidia(device) || KnownNvidia(device, report) is not { } known || seen.Add(known))
                result.Add(device);
        // Name-only devices: one per driver GPU of that name that no hardware id names yet.
        var free = report.Nvidia.Where(g => !seen.Contains(g)).ToList();
        return result.Where(d =>
        {
            if (!IsNvidia(d) || !d.Id.StartsWith(DeviceIdentity.NamePrefix, StringComparison.Ordinal)) return true;
            var same = free.FirstOrDefault(g => string.Equals(g.Name.Trim(), d.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (same is null) return !report.Nvidia.Any(g => string.Equals(g.Name.Trim(), d.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            free.Remove(same);
            return true;
        }).ToList();
    }

    private static bool IsNvidia(ExecutionDevice d) => d.VendorId == 0x10DE || string.Equals(d.Vendor, "NVIDIA", StringComparison.OrdinalIgnoreCase);

    /// <summary>The Linux GPU report (null elsewhere or when reading it failed).</summary>
    private LinuxGpuReport? Linux()
    {
        if (LinuxReport is null && !OperatingSystem.IsLinux()) return null;
        try { return LinuxReport?.Invoke() ?? LinuxGpuEnvironment.Current(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Reading the Linux GPU environment failed");
            return null;
        }
    }

    /// <summary>Where the host runs (<see cref="ExecutionEnvironments"/>).</summary>
    public string HostEnvironment()
    {
        if (Linux() is { } report)
            return report.Environment switch
            {
                GpuEnvironments.Wsl2 => ExecutionEnvironments.Wsl2,
                GpuEnvironments.Container => ExecutionEnvironments.Container,
                _ => ExecutionEnvironments.Native,
            };
        return System.Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true" ? ExecutionEnvironments.Container : ExecutionEnvironments.Native;
    }

    /// <summary>The device of an embedding GPU.</summary>
    public static ExecutionDevice DeviceOf(EmbeddingGpu gpu) =>
        new(gpu.StableId, gpu.Name, Vendor(gpu.VendorId), gpu.AdapterIndex, gpu.DedicatedMemoryBytes, gpu.Kind == GpuDeviceKind.Integrated)
        {
            VendorId = gpu.VendorId, DeviceId = gpu.DeviceId, Luid = gpu.Luid, DriverVersion = gpu.DriverVersion,
        };

    /// <summary>The active packs, in the order of the selection.</summary>
    public IReadOnlyList<ActiveExtension<IExecutionProviderPack>> Packs()
    {
        try { return resolver.ResolveAll<IExecutionProviderPack>(PluginExtensionPoints.ExecutionProviders); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Resolving the execution provider packs failed");
            return [];
        }
    }

    /// <summary>What the packs can use here (administration page, API, CLI); refreshes the hardware probe first.</summary>
    public async Task<ExecutionProviderReport> DescribeAsync(CancellationToken cancellationToken = default)
    {
        if (services?.GetService<EmbeddingHardwareProbe>() is { } probe)
        {
            try { await probe.GetAsync(false, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { logger.LogDebug(ex, "The hardware probe failed"); }
        }
        var selections = services?.GetService<ExtensionStateStore>() is { } state ? await state.GetAsync<ExecutionProviderSelections>(SelectionsDocument, cancellationToken) : new ExecutionProviderSelections();
        return Describe(selections);
    }

    /// <summary>What the packs can use here (synchronous; the last hardware probe and the cached selection).</summary>
    public ExecutionProviderReport Describe() => Describe(CachedSelections());

    private ExecutionProviderReport Describe(ExecutionProviderSelections selections)
    {
        var devices = Devices();
        var reports = new List<ExecutionProviderPackReport>();
        foreach (var pack in Packs())
        {
            var detection = Detect(pack, devices, prepare: false, out var failure);
            reports.Add(new ExecutionProviderPackReport(pack.Key, pack.PluginId, pack.PluginName, pack.Version, SafeName(pack), SafeContract(pack), SafeProviders(pack),
                detection?.Usable ?? new Dictionary<string, string>(), failure is null ? detection?.Problems ?? [] : [failure],
                detection?.Offers ?? [], detection?.Components ?? []));
        }
        var choices = devices.Select(d => Choice(d, selections, reports)).Select(c => c.EffectiveProvider is { } p && sessionFailures.TryGetValue(c.DeviceId + "#" + p, out var failed)
            ? c with { EffectiveKey = null, EffectiveProvider = null, Reason = $"{p} could not run on this GPU ({failed}): the built-in provider is used." }
            : c).ToList();
        var first = reports.FirstOrDefault();
        return new ExecutionProviderReport(first?.Key, first?.Name, first?.Providers ?? [], first?.Usable ?? new Dictionary<string, string>(), first?.Problems ?? [],
            devices, BuiltIn)
        {
            Packs = reports, Choices = choices, Installs = installs.Values.OrderByDescending(i => i.StartedAt).Take(20).ToList(),
            OnnxRuntimeVersion = OrtVersion(), Platform = Platform, Environment = HostEnvironment(),
        };
    }

    /// <summary>Changes the provider of a GPU (administrators only; audited).</summary>
    public async Task<ExecutionProviderReport> SelectDeviceAsync(AccessScope scope, ExecutionProviderDeviceRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var state = services?.GetService<ExtensionStateStore>() ?? throw new InvalidOperationException("The extension state store is not available.");
        var id = (request.DeviceId ?? "").Trim();
        var selection = string.IsNullOrWhiteSpace(request.Selection) ? ExecutionProviderSelections.Auto : request.Selection.Trim();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (id.Length is 0 or > 200) errors["deviceId"] = ["A device id is required (at most 200 characters)."];
        if (selection.Length > 300) errors["selection"] = ["The selection is too long."];
        else if (selection is not (ExecutionProviderSelections.Auto or ExecutionProviderSelections.BuiltIn))
        {
            var (key, provider) = Split(selection);
            if (key is null || provider is null || !key.Contains('/', StringComparison.Ordinal))
                errors["selection"] = ["The selection is 'auto', 'built-in' or '<plugin id>/<extension id>#<provider>'."];
            else if (Packs().FirstOrDefault(p => p.Key == key) is not { } pack)
                errors["selection"] = [$"The acceleration pack '{key}' is not active (install it and select it under Extension points)."];
            else if (!SafeProviders(pack).Contains(provider, StringComparer.Ordinal))
                errors["selection"] = [$"'{pack.PluginName}' offers no provider '{provider}' (it offers {string.Join(", ", SafeProviders(pack))})."];
        }
        if (errors.Count == 0 && !Devices().Any(d => d.Id == id)) errors["deviceId"] = [$"No GPU '{id}' was found on this machine."];
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);
        string? old = null;
        await state.UpdateAsync<ExecutionProviderSelections>(SelectionsDocument, scope.DisplayName, current =>
        {
            old = current.Devices.GetValueOrDefault(id) ?? ExecutionProviderSelections.Auto;
            if (selection == ExecutionProviderSelections.Auto) current.Devices.Remove(id);
            else current.Devices[id] = selection;
            return current;
        }, cancellationToken);
        if (old != selection)
        {
            Interlocked.Increment(ref version);
            await RefreshHardwareAsync();
            using var audit = services!.CreateScope();
            await PluginAccess.AuditAsync(audit.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "execution-provider.device-selection-changed", "gpu " + id, true,
                AuditChanges.Change("provider", old, selection) ?? "", cancellationToken);
            meter?.Count(selection switch
            {
                ExecutionProviderSelections.Auto => "execution-provider.device.auto",
                ExecutionProviderSelections.BuiltIn => "execution-provider.device.built-in",
                _ => "execution-provider.device.selected." + ProviderKind(Split(selection).Provider ?? "other"),
            });
        }
        return await DescribeAsync(cancellationToken);
    }

    /// <summary>
    /// Starts the install of a pack's component (administrators only): checks that the pack offers it, that the vendor licences were accepted
    /// where the vendor requires it, audits the acceptance and the outcome. Runs in the background; <see cref="Describe()"/> reports the progress.
    /// </summary>
    public async Task<ExecutionProviderInstallStatus> InstallAsync(AccessScope scope, ExecutionProviderInstallRequestBody request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var pack = Packs().FirstOrDefault(p => p.Key == request.Key?.Trim());
        if (pack is null) errors["key"] = [$"The acceleration pack '{Clip(request.Key ?? "", 200)}' is not active."];
        var detection = pack is null ? null : Detect(pack, Devices(), prepare: false, out _);
        var component = detection?.Components.FirstOrDefault(c => c.Id == request.Component?.Trim());
        if (pack is not null && component is null) errors["component"] = [$"'{pack.PluginName}' lists no component '{Clip(request.Component ?? "", 200)}' here."];
        else if (component is { CanInstall: false })
            errors["component"] = [$"'{component.DisplayName}' cannot be installed here ({component.State}{(component.Detail is { } d ? ": " + d : "")})."];
        else if (component is { RequiresLicenseAcceptance: true } && !request.AcceptLicenses)
            errors["acceptLicenses"] = [$"Accept the licence terms of {string.Join(", ", component.Licenses.Select(l => l.Name))} to install '{component.DisplayName}'."];
        if (pack is not null && component is not null && installs.TryGetValue(pack.Key + "|" + component.Id, out var running) && running.State == "running")
            errors["component"] = [$"'{component.DisplayName}' is being installed already."];
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);

        var auditLog = services?.CreateScope();
        try
        {
            if (auditLog is not null && component!.Licenses.Count > 0 && request.AcceptLicenses)
            {
                await PluginAccess.AuditAsync(auditLog.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "execution-provider.license-accepted",
                    pack!.Key + ":" + component.Id, true,
                    "Accepted: " + string.Join("; ", component.Licenses.Select(l => l.Name + " <" + l.Url + ">")) + $" (component {component.DisplayName} {component.Version})",
                    cancellationToken);
                meter?.Count("execution-provider.license.accepted");
            }
        }
        finally
        {
            auditLog?.Dispose();
        }

        var key = pack!.Key + "|" + component!.Id;
        var status = new ExecutionProviderInstallStatus(pack.Key, component.Id, "running", "Starting", 0, component.DownloadBytes, DateTimeOffset.UtcNow, null, null, scope.DisplayName);
        installs[key] = status;
        meter?.Count("execution-provider.install.started");
        var progress = new Progress(this, key);
        var devices = Devices();
        _ = Task.Run(async () =>
        {
            string? error = null;
            try
            {
                await pack.Extension.InstallAsync(new ExecutionProviderInstallRequest(Request(pack, devices, prepare: false), component.Id, request.AcceptLicenses)
                {
                    Progress = progress,
                }, CancellationToken.None);
            }
            catch (PluginWorkRefusedException ex) { error = "The plugin refused: " + ex.Message; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { error = Clip(ex.Message, 1000); }
            Forget(pack.Key);
            ChatNativeBackendHook.Reset();
            registrationFailures.Clear();
            sessionFailures.Clear();
            Interlocked.Increment(ref version);
            installs[key] = installs[key] with { State = error is null ? "succeeded" : "failed", FinishedAt = DateTimeOffset.UtcNow, Error = error, Stage = error is null ? "Installed" : "Failed" };
            meter?.Count(error is null ? "execution-provider.install.succeeded" : "execution-provider.install.failed");
            await RefreshHardwareAsync();
            if (error is null) logger.LogInformation("Acceleration pack {Key}: {Component} installed", pack.Key, component.Id);
            else logger.LogWarning("Acceleration pack {Key}: installing {Component} failed: {Error}", pack.Key, component.Id, error);
            try
            {
                if (services is null) return;
                using var scopeAfter = services.CreateScope();
                await PluginAccess.AuditAsync(scopeAfter.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "execution-provider.component-installed",
                    pack.Key + ":" + component.Id, error is null,
                    AuditChanges.Change("state", component.State, error is null ? ExecutionProviderStates.Ready : ExecutionProviderStates.Failed)
                    + $"; {component.DisplayName} {component.Version} ({component.Source}{(component.DownloadBytes > 0 ? $", {component.DownloadBytes / (1024 * 1024)} MB" : "")})"
                    + (error is null ? "" : "; " + error), CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "Auditing an acceleration install failed");
            }
        });
        return status;
    }

    /// <summary>Forgets the packs' detections (a pack was selected or removed) and detects the hardware again.</summary>
    public async Task InvalidateAsync()
    {
        detections.Clear();
        ChatNativeBackendHook.Reset();
        registrationFailures.Clear();
        sessionFailures.Clear();
        Interlocked.Increment(ref version);
        await RefreshHardwareAsync();
    }

    private async Task RefreshHardwareAsync()
    {
        if (services?.GetService<EmbeddingHardwareProbe>() is not { } probe) return;
        try { await probe.GetAsync(true, CancellationToken.None); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Detecting the hardware again failed"); }
    }

    /// <summary>The state of an install (null: none in this process).</summary>
    public ExecutionProviderInstallStatus? InstallStatus(string key, string component) => installs.GetValueOrDefault(key + "|" + component);

    /// <summary>
    /// Lets the chosen pack configure a GPU embedding session. Returns the provider the pack added, or null for the built-in execution provider
    /// (no pack, the built-in choice, declined, failed).
    /// </summary>
    public string? ConfigureEmbeddingSession(SessionOptions options, EmbeddingGpu gpu, string model)
    {
        if (gpu.Backend is EmbeddingGpuBackend.CoreML or EmbeddingGpuBackend.Npu) return null;
        var packs = Packs();
        if (packs.Count == 0) return null;
        var device = DeviceOf(gpu);
        var devices = Devices();
        if (!devices.Any(d => d.Id == device.Id)) devices = [.. devices, device];
        var selection = CachedSelections().Devices.GetValueOrDefault(device.Id) ?? ExecutionProviderSelections.Auto;
        if (selection == ExecutionProviderSelections.BuiltIn) return null;
        var (wantedKey, wantedProvider) = selection == ExecutionProviderSelections.Auto ? (null, null) : Split(selection);
        foreach (var pack in packs)
        {
            if (wantedKey is not null && pack.Key != wantedKey) continue;
            var detection = Detect(pack, devices, prepare: true, out var failure);
            if (detection is null)
            {
                if (wantedKey is not null) resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, failure ?? "Detection failed.");
                continue;
            }
            var provider = wantedProvider ?? detection.Usable.GetValueOrDefault(device.Id);
            if (provider is not null && sessionFailures.ContainsKey(device.Id + "#" + provider))
            {
                if (wantedKey is not null) return null;
                continue;
            }
            if (provider is null)
            {
                if (wantedKey is not null) resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, $"{wantedProvider} cannot be used for {Clip(gpu.Name, 80)}.");
                continue;
            }
            if (Configure(pack, detection, options, device, model, provider) is { } configured) return configured;
            if (wantedKey is not null) return null;
        }
        if (wantedKey is not null && packs.All(p => p.Key != wantedKey))
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, wantedKey, "The pack chosen for the GPU is not active.");
        return null;
    }

    private string? Configure(ActiveExtension<IExecutionProviderPack> pack, ExecutionProviderDetection detection, SessionOptions options, ExecutionDevice device, string model,
        string provider)
    {
        try
        {
            var request = new EmbeddingSessionRequest(options, device, model)
            {
                Provider = provider, CacheDirectory = CacheDirectory(pack.PluginId, provider), DataDirectory = DataDirectory(pack.PluginId),
            };
            if (pack.Extension.ContractVersion >= 2 && pack.Extension.PlanEmbeddingSession(request) is { } plan)
            {
                if (!RegisterLibraries(pack, detection, plan.OrtProvider)) return null;
                foreach (var (key, value) in plan.SessionConfig) options.AddSessionConfigEntry(key, value);
                Registry.AppendGpu(options, plan.OrtProvider, device.VendorId, device.DeviceId, device.Luid, plan.ProviderOptions);
                configuredBy[device.Id + "#" + plan.Provider] = pack.Key;
                meter?.Count("execution-provider.embedding." + ProviderKind(plan.Provider));
                return plan.Provider;
            }
            var result = pack.Extension.ConfigureEmbeddingSession(request);
            if (result is { Configured: true, Provider: { Length: > 0 } configured })
            {
                meter?.Count("execution-provider.embedding." + ProviderKind(configured));
                return configured;
            }
            if (result?.Problem is { } problem) resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, Clip(problem, 300));
            return null;
        }
        catch (PluginWorkRefusedException ex)
        {
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "The plugin refused: " + Clip(ex.Message, 200));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "Configuring a session failed: " + Failure(ex));
            return null;
        }
    }

    /// <summary>
    /// A pack's provider was added to a session but could not create or run it on the GPU (the embedding provider then uses the built-in one):
    /// reported as a fallback of the pack and remembered, so the provider is not used for that GPU again in this process.
    /// </summary>
    public void ReportSessionFailure(EmbeddingGpu gpu, string provider, string reason)
    {
        var key = gpu.StableId + "#" + provider;
        sessionFailures[key] = Clip(reason, 300);
        resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, configuredBy.GetValueOrDefault(key) ?? provider,
            $"{provider} could not run the model on {Clip(gpu.Name, 80)}: {Clip(reason, 200)}");
        meter?.Count("execution-provider.session-failed." + ProviderKind(provider));
    }

    /// <summary>Registers the libraries of a pack's provider with the host's ONNX Runtime (once per process); false when that failed.</summary>
    private bool RegisterLibraries(ActiveExtension<IExecutionProviderPack> pack, ExecutionProviderDetection detection, string ortProvider)
    {
        var libraries = detection.Libraries.Where(l => l.Provider == ortProvider).ToList();
        if (libraries.Count == 0)
        {
            // A provider built into this ONNX Runtime, or one another pack or the NPU support registered.
            if (OrtEpRegistry.Libraries.ContainsKey(ortProvider) || SafeDevicesOf(ortProvider)) return true;
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, $"{ortProvider} has no library to register.");
            return false;
        }
        foreach (var library in libraries)
        {
            if (registrationFailures.TryGetValue(library.Path, out var known))
            {
                resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, known);
                return false;
            }
            if (!Path.IsPathFullyQualified(library.Path) || !File.Exists(library.Path))
            {
                registrationFailures[library.Path] = $"The library of {ortProvider} does not exist.";
                resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, registrationFailures[library.Path]);
                return false;
            }
            try
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                Registry.Register(library.Provider, library.Path);
                logger.LogInformation("Execution provider {Provider} of {Pack} registered from {Library} in {Ms:0} ms", library.Provider, pack.Key, library.Path,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or ArgumentException)
            {
                registrationFailures[library.Path] = $"Registering {ortProvider} with ONNX Runtime {OrtVersion()} failed: {Clip(ex.Message, 200)}";
                resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, registrationFailures[library.Path]);
                return false;
            }
        }
        return true;
    }

    private bool SafeDevicesOf(string ortProvider)
    {
        try { return Registry.Devices().Any(d => d.EpName == ortProvider && d.Type == "GPU"); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>The native llama.cpp build the packs choose for chat models (the first pack that offers one), or null for the built-in choice.</summary>
    public ChatNativeBackend? SelectChatBackend() => SelectChatBackend(Devices(), count: true);

    /// <summary>
    /// The GPUs llama.cpp can use through a pack's CUDA build although the Vulkan probe lists none (a CUDA-only installation: Docker with
    /// the driver capabilities <c>compute,utility</c>, Kaggle and other notebooks have no Vulkan ICD). Empty while no active pack has a ready
    /// CUDA build for chat models. Asked by the chat runtime's GPU probe (<see cref="ChatNativeBackendHook.DeviceProbe"/>).
    /// </summary>
    internal IReadOnlyList<GpuDevice> ChatDevices()
    {
        var devices = Devices();
        if (SelectChatBackend(devices, count: false)?.UseCuda != true) return [];
        return CudaChatDevices(WithoutBuiltInChoice(devices), Linux());
    }

    /// <summary>
    /// The NVIDIA GPUs as llama.cpp's CUDA backend numbers them (<c>CUDA0</c>, <c>CUDA1</c>, ...: the CUDA runtime's order, PCI bus order with
    /// <c>CUDA_DEVICE_ORDER=PCI_BUS_ID</c>, which the native setup asks for): the listed devices in PCI address order, named, sized and
    /// identified by the Linux report's nvidia-smi entry with the same PCI address when there is one (a DRM card of the NVIDIA driver has
    /// neither a product name nor a memory size). A device whose name nothing confirms is matched to llama.cpp's device by its position.
    /// </summary>
    internal static IReadOnlyList<GpuDevice> CudaChatDevices(IReadOnlyList<ExecutionDevice> devices, LinuxGpuReport? report)
    {
        LinuxNvidiaGpu? Known(ExecutionDevice d) => KnownNvidia(d, report);
        string? Pci(ExecutionDevice d) => Known(d)?.PciAddress ?? (d.Id.StartsWith("pci:", StringComparison.Ordinal) ? d.Id[4..] : null);
        var listed = DistinctNvidia(devices.Where(IsNvidia).ToList(), report).OrderBy(d => Pci(d)?.ToLowerInvariant() ?? "￿", StringComparer.Ordinal).Select((d, i) =>
        {
            var known = Known(d);
            return new GpuDevice
            {
                Index = i, Name = known?.Name ?? d.Name, Luid = d.Luid, VendorId = 0x10DE, DeviceId = d.DeviceId, Backend = GpuBackends.Cuda,
                Kind = d.Integrated ? GpuDeviceKind.Integrated : GpuDeviceKind.Discrete,
                MemoryBytes = d.MemoryBytes > 0 ? d.MemoryBytes : known?.MemoryTotalBytes ?? 0, Uuid = known?.Uuid, PciAddress = Pci(d),
                MatchByIndex = known is null && (d.Id.StartsWith("pci:", StringComparison.Ordinal) || d.Id.StartsWith("drm:", StringComparison.Ordinal)),
            };
        }).ToList();
        return DeviceIdentity.Number(listed);
    }

    /// <summary>The devices an administrator did not give to the built-in execution (the choice "built-in" keeps a GPU away from every pack).</summary>
    private IReadOnlyList<ExecutionDevice> WithoutBuiltInChoice(IReadOnlyList<ExecutionDevice> devices)
    {
        var selections = CachedSelections();
        return selections.Devices.Count == 0 ? devices
            : devices.Where(d => selections.Devices.GetValueOrDefault(d.Id) != ExecutionProviderSelections.BuiltIn).ToList();
    }

    /// <summary>
    /// A pack's llama.cpp build was chosen for chat models but the native runtime could not load it (a missing vendor library, a driver that
    /// is too old): the chat models run on the CPU. Reported as a fallback of the pack (audited, counted) so the page says why.
    /// </summary>
    public void ReportChatBackendFailure(string backend, string reason) =>
        resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, chatPackKey ?? offeredChatPackKey ?? backend,
            $"The chat backend {Clip(backend, 80)} could not be loaded; chat models run on the CPU ({Clip(reason, 200)}).");

    private ChatNativeBackend? SelectChatBackend(IReadOnlyList<ExecutionDevice> devices, bool count)
    {
        devices = WithoutBuiltInChoice(devices);
        foreach (var pack in Packs())
        {
            try
            {
                var backend = pack.Extension.SelectChatBackend(new ChatBackendRequest(devices, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString())
                {
                    Platform = Platform, DataDirectory = DataDirectory(pack.PluginId),
                    LlamaSharpVersion = LlamaSharpVersion,
                });
                if (backend is null) continue;
                if (backend.LlamaLibraryPath is { } path && (!Path.IsPathFullyQualified(path) || !File.Exists(path)))
                {
                    resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "The chat backend's library does not exist.");
                    continue;
                }
                offeredChatPackKey = pack.Key;
                if (count)
                {
                    chatPackKey = pack.Key;
                    meter?.Count("execution-provider.chat." + (backend.UseCuda ? "cuda" : "other"));
                }
                return backend;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "Choosing the chat backend failed: " + Failure(ex));
            }
        }
        return null;
    }

    /// <summary>
    /// The GPUs a pack can run embedding models on although this build has no built-in GPU provider for them (Linux: no DirectML), by
    /// device id. The hardware probe lists them as GPUs of <see cref="EmbeddingGpuBackend.ExecutionProvider"/>.
    /// </summary>
    public IReadOnlySet<string> PackOnlyDevices(IReadOnlyList<EmbeddingGpu> systemGpus) =>
        PackOnlyGpus(systemGpus).Select(g => g.StableId).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The GPUs the active packs can run embedding models on (as <see cref="EmbeddingGpuBackend.ExecutionProvider"/> GPUs): the probe's
    /// <paramref name="systemGpus"/> a pack serves, and the GPUs the probe could not list but the host sees (the DRM cards and nvidia-smi:
    /// a CUDA-only installation has no Vulkan ICD, so the Vulkan probe lists no NVIDIA GPU there; <see cref="Devices"/>). A GPU the
    /// administrators gave to the built-in execution is left out.
    /// </summary>
    public IReadOnlyList<EmbeddingGpu> PackOnlyGpus(IReadOnlyList<EmbeddingGpu> systemGpus)
    {
        var packs = Packs();
        if (packs.Count == 0) return [];
        var listed = systemGpus.Where(g => g.Backend != EmbeddingGpuBackend.CoreML && g.Backend != EmbeddingGpuBackend.Npu).ToList();
        var devices = listed.Select(DeviceOf).ToList();
        // The host's own list names a GPU the probe lists too by another id (a DRM card by its PCI address, the probe by the Vulkan UUID): only
        // a vendor's GPUs beyond the probe's count are further GPUs.
        var extra = new List<ExecutionDevice>();
        foreach (var group in Devices().Where(d => devices.All(k => k.Id != d.Id)).GroupBy(d => d.VendorId))
            extra.AddRange(group.Skip(devices.Count(k => k.VendorId == group.Key)));
        devices.AddRange(extra);
        var selections = CachedSelections();
        var usable = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pack in packs)
            if (Detect(pack, devices, prepare: false, out _) is { } detection)
                foreach (var id in detection.Usable.Keys)
                    if (selections.Devices.GetValueOrDefault(id) != ExecutionProviderSelections.BuiltIn) usable.Add(id);
        return
        [
            .. listed.Where(g => usable.Contains(g.StableId)).Select(g => g with { Backend = EmbeddingGpuBackend.ExecutionProvider }),
            .. extra.Where(d => usable.Contains(d.Id)).Select(GpuOf),
        ];
    }

    /// <summary>A GPU only the host lists (not the hardware probe) as a GPU of the acceleration packs.</summary>
    internal static EmbeddingGpu GpuOf(ExecutionDevice device) => new()
    {
        StableId = device.Id, Name = device.Name, AdapterIndex = device.AdapterIndex, VendorId = device.VendorId, DeviceId = device.DeviceId,
        // NVIDIA's proprietary driver serves discrete GPUs only; any other GPU of unknown kind counts as discrete only with its own memory (2 GB).
        Kind = device.Integrated ? GpuDeviceKind.Integrated : device.VendorId == 0x10DE || device.MemoryBytes > 0 ? GpuDeviceKind.Discrete : GpuDeviceKind.Other,
        DedicatedMemoryBytes = device.MemoryBytes, DriverVersion = device.DriverVersion, Luid = device.Luid, Backend = EmbeddingGpuBackend.ExecutionProvider,
    };

    /// <summary>
    /// The pack and provider that run embedding models on a GPU now (null: the built-in execution): the administrators' choice, else the first
    /// pack that can use the GPU; a provider that failed on it in this process is not in use. Shown with the plan ("CUDA by NVIDIA acceleration pack").
    /// </summary>
    public (string Provider, string PackName)? EffectiveProvider(string deviceId)
    {
        var packs = Packs();
        if (packs.Count == 0) return null;
        var selection = CachedSelections().Devices.GetValueOrDefault(deviceId) ?? ExecutionProviderSelections.Auto;
        if (selection == ExecutionProviderSelections.BuiltIn) return null;
        var (wantedKey, wantedProvider) = selection == ExecutionProviderSelections.Auto ? (null, null) : Split(selection);
        var devices = Devices();
        foreach (var pack in packs)
        {
            if (wantedKey is not null && pack.Key != wantedKey) continue;
            if (Detect(pack, devices, prepare: false, out _) is not { } detection) continue;
            var provider = wantedProvider ?? detection.Usable.GetValueOrDefault(deviceId);
            if (provider is null) continue;
            if (sessionFailures.ContainsKey(deviceId + "#" + provider)) return null;
            return (provider, pack.PluginName);
        }
        return null;
    }

    /// <summary>
    /// Changes whenever what the packs can do for the GPUs may have changed: another set of active packs (a plugin that became active after
    /// the hardware was detected), an install, a selection. The hardware probe detects again when it differs from the one it detected with.
    /// </summary>
    public string StateKey => Version.ToString(CultureInfo.InvariantCulture) + "|" + string.Join(',', Packs().Select(p => p.Key + "@" + p.Version));

    /// <summary>A known execution provider name for the usage statistics, else "other".</summary>
    public static string ProviderKind(string provider)
    {
        var name = provider.Trim().ToLowerInvariant();
        return ExtensionUsageMeter.KnownExecutionProviders.Contains(name) ? name : "other";
    }

    private ExecutionProviderDeviceChoice Choice(ExecutionDevice device, ExecutionProviderSelections selections, IReadOnlyList<ExecutionProviderPackReport> packs)
    {
        var selection = selections.Devices.GetValueOrDefault(device.Id) ?? ExecutionProviderSelections.Auto;
        if (selection == ExecutionProviderSelections.BuiltIn) return new(device.Id, device.Name, device.Vendor, selection, null, null, null);
        if (selection == ExecutionProviderSelections.Auto)
        {
            var pack = packs.FirstOrDefault(p => p.Usable.ContainsKey(device.Id));
            return new(device.Id, device.Name, device.Vendor, selection, pack?.Key, pack?.Usable[device.Id], null);
        }
        var (key, provider) = Split(selection);
        var chosen = packs.FirstOrDefault(p => p.Key == key);
        if (chosen is null) return new(device.Id, device.Name, device.Vendor, selection, null, null, "The chosen pack is not active: the built-in provider is used.");
        var offer = chosen.Offers.FirstOrDefault(o => o.DeviceId == device.Id && o.Provider == provider);
        var ready = offer is { State: ExecutionProviderStates.Ready or ExecutionProviderStates.Installed } || chosen.Usable.GetValueOrDefault(device.Id) == provider;
        return ready
            ? new(device.Id, device.Name, device.Vendor, selection, key, provider, null)
            : new(device.Id, device.Name, device.Vendor, selection, null, null,
                (offer?.Detail ?? $"{provider} is not ready for this GPU") + ": the built-in provider is used until it is.");
    }

    /// <summary>Forgets a pack's detections (in every language).</summary>
    private void Forget(string packKey)
    {
        foreach (var key in detections.Keys.Where(k => k.StartsWith(packKey + "|", StringComparison.Ordinal)).ToList()) detections.TryRemove(key, out _);
    }

    private ExecutionProviderDetection? Detect(ActiveExtension<IExecutionProviderPack> pack, IReadOnlyList<ExecutionDevice> devices, bool prepare, out string? failure)
    {
        failure = null;
        var now = DateTimeOffset.UtcNow;
        // A pack may word its details in the reader's language (CurrentUICulture): one cached detection per language.
        var cacheKey = pack.Key + "|" + CultureInfo.CurrentUICulture.Name;
        if (detections.TryGetValue(cacheKey, out var cached) && now - cached.At < DetectionLifetime && (cached.Prepared || !prepare)) return cached.Detection;
        try
        {
            var request = Request(pack, devices, prepare);
            var detection = pack.Extension.Detect(request) ?? ExecutionProviderDetection.None("The pack detected nothing.");
            detections[cacheKey] = (now, prepare, detection);
            AuditOfferStates(pack.Key, detection, request.Environment);
            return detection;
        }
        catch (PluginWorkRefusedException ex)
        {
            failure = "The plugin refused: " + Clip(ex.Message, 200);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = "The pack's detection failed.";
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "Detection failed: " + Failure(ex));
        }
        return null;
    }

    private ExecutionProviderDetectionRequest Request(ActiveExtension<IExecutionProviderPack> pack, IReadOnlyList<ExecutionDevice> devices, bool prepare)
    {
        var options = services?.GetService<ContextIndexOptions>();
        return new ExecutionProviderDetectionRequest(devices, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), OrtVersion())
        {
            Platform = Platform, OsBuild = OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0, DataDirectory = DataDirectory(pack.PluginId),
            PluginDirectory = PluginDirectory(pack.PluginId), ConfiguredLibraries = options?.Acceleration.ProviderLibraries ?? new Dictionary<string, string>(),
            Prepare = prepare, Container = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true",
            DownloadsAllowed = options?.Acceleration.AllowDownloads ?? true, Environment = HostEnvironment(),
        };
    }

    /// <summary>
    /// Audits each offer whose state changed since this process last saw it (<c>execution-provider.offer-state-changed</c>, actor system): the
    /// first time only when the provider cannot be used (unavailable or failed, with the pack's reason), later every change (old → new).
    /// </summary>
    private void AuditOfferStates(string packKey, ExecutionProviderDetection detection, string environment)
    {
        var changes = new List<(string Target, string Details)>();
        foreach (var offer in detection.Offers)
        {
            var key = packKey + "|" + offer.DeviceId + "|" + offer.Provider;
            var old = offerStates.TryGetValue(key, out var seen) ? seen : null;
            if (old == offer.State) continue;
            offerStates[key] = offer.State;
            if (old is null && offer.State is not (ExecutionProviderStates.Unavailable or ExecutionProviderStates.Failed)) continue;
            changes.Add((Clip($"{packKey}#{offer.Provider} gpu {offer.DeviceId}", 512),
                Clip((AuditChanges.Change("state", old ?? "unknown", offer.State) ?? "") + $"; environment {environment}"
                     + (offer.Detail is { Length: > 0 } detail ? "; " + detail : ""), 1000)));
        }
        if (changes.Count == 0 || services is null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = services.CreateScope();
                if (scope.ServiceProvider.GetService<IAuditLog>() is not { } audit) return;
                foreach (var (target, details) in changes)
                    await audit.WriteAsync(new AuditEvent
                    {
                        Actor = "system", Channel = AuditChannels.System, Action = "execution-provider.offer-state-changed", Target = target, Details = details,
                        Success = true,
                    });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "Auditing an acceleration offer's state failed");
            }
        });
    }

    /// <summary>The pack's folder in the data directory (<c>&lt;data&gt;/acceleration/&lt;plugin id&gt;</c>), created on demand.</summary>
    private string? DataDirectory(string pluginId)
    {
        if (services?.GetService<IDataPaths>() is not { } paths) return null;
        var directory = Path.Combine(paths.DataDirectory, "acceleration", pluginId);
        try { Directory.CreateDirectory(directory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { logger.LogDebug(ex, "Creating {Directory} failed", directory); }
        return directory;
    }

    private string? CacheDirectory(string pluginId, string provider) =>
        DataDirectory(pluginId) is { } data ? Path.Combine(data, "cache", string.Concat(provider.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.'))) : null;

    private string? PluginDirectory(string pluginId)
    {
        if (services?.GetService<PluginRuntime>() is not { } runtime) return null;
        try
        {
            return runtime.Describe().FirstOrDefault(p => string.Equals(p.PluginId, pluginId, StringComparison.Ordinal)) is { } plugin
                ? Path.GetDirectoryName(Path.Combine(runtime.PluginsDirectory, plugin.RelativePath))
                : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private ExecutionProviderSelections CachedSelections()
    {
        try { return services?.GetService<ExtensionStateStore>()?.GetCached<ExecutionProviderSelections>(SelectionsDocument) ?? new ExecutionProviderSelections(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return new ExecutionProviderSelections(); }
    }

    private static (string? Key, string? Provider) Split(string selection)
    {
        var hash = selection.LastIndexOf('#');
        return hash <= 0 || hash == selection.Length - 1 ? (null, null) : (selection[..hash], selection[(hash + 1)..]);
    }

    private static string? SafeName(ActiveExtension<IExecutionProviderPack> pack)
    {
        try { return pack.Extension.DisplayName; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private static int SafeContract(ActiveExtension<IExecutionProviderPack> pack)
    {
        try { return pack.Extension.ContractVersion; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return 0; }
    }

    private static IReadOnlyList<string> SafeProviders(ActiveExtension<IExecutionProviderPack> pack)
    {
        try { return pack.Extension.Providers ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    private static string OrtVersion()
    {
        try { return OnnxTelemetry.DisableEvents().GetVersionString(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return typeof(InferenceSession).Assembly.GetName().Version?.ToString() ?? "unknown"; }
    }

    private static string? Vendor(uint id) => id switch { 0x10DE => "NVIDIA", 0x1002 or 0x1022 => "AMD", 0x8086 => "Intel", 0x106B => "Apple", 0x5143 => "Qualcomm", _ => null };

    private static string Clip(string text, int max) => text.Length > max ? text[..max] : text;

    /// <summary>
    /// What a failed call of a pack says, for the fallback reason (log, audit trail, administration page): the exception type and its message on one
    /// line, at most 200 characters, passed through <see cref="LogRedactor"/> (a message can carry a URL with credentials or a token).
    /// </summary>
    internal static string Failure(Exception ex)
    {
        var message = string.Join(" ", ex.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return message.Length == 0 ? ex.GetType().Name : ex.GetType().Name + ": " + Clip(LogRedactor.Redact(message), 200);
    }

    /// <summary>Reports a pack's install progress into the status (thread-safe; the UI polls it).</summary>
    private sealed class Progress(ExecutionProviderHost host, string key) : IProgress<ExecutionProviderInstallProgress>
    {
        public void Report(ExecutionProviderInstallProgress value)
        {
            if (host.installs.TryGetValue(key, out var current) && current.State == "running")
                host.installs[key] = current with { Stage = Clip(value.Stage ?? "", 200), BytesDone = value.BytesDone, BytesTotal = value.BytesTotal };
        }
    }
}
