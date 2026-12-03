// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Where a Linux process runs, as far as the GPUs are concerned.</summary>
public static class GpuEnvironments
{
    /// <summary>A Linux kernel with its own GPU drivers (also a virtual machine with a passed-through GPU).</summary>
    public const string Native = "native";
    /// <summary>
    /// Windows Subsystem for Linux 2: no GPU kernel driver and no <c>/sys/class/drm</c>; the GPUs of Windows are reached through
    /// <c>/dev/dxg</c> and the Windows driver's libraries in <c>/usr/lib/wsl/lib</c> (<c>libcuda.so</c>, <c>libnvidia-ml.so.1</c>, <c>nvidia-smi</c>).
    /// Docker Desktop's containers on Windows run in it too.
    /// </summary>
    public const string Wsl2 = "wsl2";
    /// <summary>A container on a native Linux kernel (Docker, Podman, Kubernetes): GPUs only through the vendor's container toolkit.</summary>
    public const string Container = "container";

    public static IReadOnlyList<string> All { get; } = [Native, Wsl2, Container];

    /// <summary>The name for people: <c>WSL 2</c>, <c>Native Linux</c>, <c>Container</c>.</summary>
    public static string DisplayName(string environment) => environment switch
    {
        Wsl2 => "WSL 2",
        Container => "Container",
        _ => "Native Linux",
    };
}

/// <summary>An NVIDIA GPU found on Linux without the DRM inventory (nvidia-smi, the NVIDIA kernel driver's procfs, or WSL 2's driver).</summary>
/// <param name="Source"><c>nvml</c> (the driver library), <c>nvidia-smi</c>, <c>procfs</c> (<c>/proc/driver/nvidia/gpus</c>) or <c>dxg</c> (WSL 2: the Windows driver's CUDA library behind <c>/dev/dxg</c>).</param>
public sealed record LinuxNvidiaGpu(int Index, string Name, string? Uuid, string? PciAddress, long? MemoryTotalBytes, long? MemoryUsedBytes,
    double? UtilizationPercent, string? DriverVersion, string Source);

/// <summary>What <see cref="LinuxGpuEnvironment.Detect"/> found.</summary>
/// <param name="Environment"><see cref="GpuEnvironments"/>.</param>
/// <param name="NvidiaDriver">An NVIDIA driver is present (the kernel module, or in WSL 2 the Windows driver's CUDA library).</param>
/// <param name="DriverVersion">The NVIDIA driver version when known (<c>580.95.05</c>; in WSL 2 the Windows driver's, e.g. <c>591.84</c>).</param>
/// <param name="CudaLibrary">The CUDA driver library found (<c>/usr/lib/wsl/lib/libcuda.so.1</c>, <c>/usr/lib/x86_64-linux-gnu/libcuda.so.1</c>), or null.</param>
/// <param name="Nvidia">The NVIDIA GPUs found.</param>
/// <param name="Sources">What was read (<c>dxg</c>, <c>procfs</c>, <c>nvidia-smi</c>, <c>libcuda</c>).</param>
public sealed record LinuxGpuReport(string Environment, bool NvidiaDriver, string? DriverVersion, string? CudaLibrary, IReadOnlyList<LinuxNvidiaGpu> Nvidia,
    IReadOnlyList<string> Sources)
{
    public static LinuxGpuReport None { get; } = new(GpuEnvironments.Native, false, null, null, [], []);

    public bool Wsl2 => Environment == GpuEnvironments.Wsl2;
}

/// <summary>
/// Finds NVIDIA GPUs on Linux where the DRM inventory (<c>/sys/class/drm</c>) and the Vulkan probe may not show them, and tells native Linux
/// from WSL 2 and containers (read below a root directory, <c>/</c>; tests use a fake tree and a fake <c>nvidia-smi</c>):
/// <list type="bullet">
/// <item>WSL 2: <c>/dev/dxg</c> (the paravirtualized GPU of Windows) or a <c>microsoft-standard</c> kernel in <c>/proc/version</c>; an NVIDIA GPU
/// when the Windows driver's <c>/usr/lib/wsl/lib/libcuda.so</c> is mapped in.</item>
/// <item>NVML (<c>libnvidia-ml.so.1</c>, in WSL 2 the Windows driver's; <see cref="NvmlDiscovery"/>) is asked first, in this process and with a time
/// limit: names, UUIDs, PCI addresses, memory and the driver version, GPUs in PCI bus order, so no GPU needs Vulkan, CUDA or a process to be found.</item>
/// <item>Without an NVML answer, native: the NVIDIA kernel module (<c>/proc/driver/nvidia/version</c>, one
/// <c>/proc/driver/nvidia/gpus/&lt;pci&gt;/information</c> per GPU).</item>
/// <item>Then <c>nvidia-smi --query-gpu</c> (also in WSL 2, <c>/usr/lib/wsl/lib/nvidia-smi</c>) for names, UUIDs, PCI addresses and memory, when asked
/// for (it starts a process: the callers cache the report).</item>
/// </list>
/// The NVML reader is the real library for this machine (<c>root</c> <c>/</c>), none for a fake tree unless a test passes one.
/// </summary>
public sealed class LinuxGpuEnvironment(string root = "/", Func<string, string, string?>? run = null, Func<NvmlAnswer?>? nvmlReader = null)
{
    private readonly Func<NvmlAnswer?>? nvml = nvmlReader ?? (root == "/" && OperatingSystem.IsLinux() ? () => NvmlDiscovery.Query(NvmlDiscovery.Read) : null);
    private static readonly TimeSpan SmiTimeout = TimeSpan.FromSeconds(5);
    private static readonly string[] SmiCandidates = ["usr/lib/wsl/lib/nvidia-smi", "usr/bin/nvidia-smi", "usr/local/bin/nvidia-smi", "bin/nvidia-smi"];
    private static readonly string[] WslCuda = ["usr/lib/wsl/lib/libcuda.so.1", "usr/lib/wsl/lib/libcuda.so"];
    private static readonly string[] NativeCuda =
    [
        "usr/lib/x86_64-linux-gnu/libcuda.so.1", "usr/lib/aarch64-linux-gnu/libcuda.so.1", "usr/lib64/libcuda.so.1", "usr/lib/libcuda.so.1",
        "usr/local/nvidia/lib64/libcuda.so.1", "usr/lib/x86_64-linux-gnu/nvidia/current/libcuda.so.1",
    ];

    private static readonly Lock CurrentGate = new();
    private static (LinuxGpuReport Report, bool WithSmi, DateTime At)? current;

    /// <summary>
    /// This machine's report (Linux only; <see cref="LinuxGpuReport.None"/> elsewhere), cached for a minute; <paramref name="withNvidiaSmi"/>
    /// also asks nvidia-smi (a report without it is upgraded once one with it is needed).
    /// </summary>
    public static LinuxGpuReport Current(bool withNvidiaSmi = true)
    {
        if (!OperatingSystem.IsLinux()) return LinuxGpuReport.None;
        lock (CurrentGate)
        {
            if (current is { } cached && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(1) && (cached.WithSmi || !withNvidiaSmi)) return cached.Report;
        }
        LinuxGpuReport report;
        try { report = new LinuxGpuEnvironment().Detect(withNvidiaSmi); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            report = LinuxGpuReport.None;
        }
        lock (CurrentGate) current = (report, withNvidiaSmi, DateTime.UtcNow);
        return report;
    }

    /// <summary>The environment only (files, no process started).</summary>
    public string Environment()
    {
        if (Exists("dev/dxg")) return GpuEnvironments.Wsl2;
        var version = LinuxSources.ReadText(Path.Combine(root, "proc/version"));
        if (version is not null && (version.Contains("microsoft-standard", StringComparison.OrdinalIgnoreCase) || version.Contains("WSL2", StringComparison.Ordinal)))
            return GpuEnvironments.Wsl2;
        // The interop of Windows (binfmt_misc/WSLInterop) exists in WSL 1 too, which has no GPU at all: its kernel is "4.4.0-...-Microsoft".
        if ((Exists("proc/sys/fs/binfmt_misc/WSLInterop") || Exists("proc/sys/fs/binfmt_misc/WSLInterop-late")) && version?.Contains("-Microsoft", StringComparison.Ordinal) != true)
            return GpuEnvironments.Wsl2;
        return LinuxSources.InContainer(root) ? GpuEnvironments.Container : GpuEnvironments.Native;
    }

    /// <summary>Bound DRM cards for hardware compatibility before the first monitoring sample.</summary>
    public IReadOnlyList<GpuMetrics> Cards()
    {
        try { return new LinuxGpus(root).Cards(); }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    public LinuxGpuReport Detect(bool withNvidiaSmi = true)
    {
        var environment = Environment();
        var sources = new List<string>();
        var wsl = environment == GpuEnvironments.Wsl2;
        if (wsl && Exists("dev/dxg")) sources.Add("dxg");
        var cuda = (wsl ? WslCuda : NativeCuda.Concat(WslCuda)).FirstOrDefault(Exists);
        if (cuda is not null) sources.Add("libcuda");

        // Native: the NVIDIA kernel module.
        string? driver = null;
        var gpus = new List<LinuxNvidiaGpu>();
        if (LinuxSources.ReadText(Path.Combine(root, "proc/driver/nvidia/version")) is { } module)
        {
            sources.Add("procfs");
            driver = ModuleVersion(module);
        }
        gpus.AddRange(ProcGpus(driver));

        // NVML (native, containers and WSL 2): in-process and bounded, so it is asked before a process is started; it replaces procfs.
        var answer = AskNvml() is { Gpus.Count: > 0 } asked ? asked : null;
        if (answer is not null)
        {
            sources.Add("nvml");
            gpus = answer.Gpus.ToList();
            driver = answer.DriverVersion ?? driver;
        }

        // nvidia-smi (native and WSL 2): replaces the procfs entries when it answers and NVML did not.
        if (answer is null && withNvidiaSmi && (driver is not null || cuda is not null || wsl || SmiCandidates.Any(Exists)) && Smi() is { } smi)
        {
            var parsed = ParseNvidiaSmi(smi);
            if (parsed.Count > 0)
            {
                sources.Add("nvidia-smi");
                gpus = parsed.ToList();
                driver ??= parsed[0].DriverVersion;
            }
        }

        // WSL 2 without an answer from nvidia-smi: the Windows NVIDIA driver's CUDA library is mapped in only with an NVIDIA GPU.
        if (gpus.Count == 0 && wsl && cuda is not null && Exists("dev/dxg"))
            gpus.Add(new LinuxNvidiaGpu(0, "NVIDIA GPU", null, null, null, null, null, driver, "dxg"));

        var hasDriver = driver is not null || (wsl && cuda is not null) || gpus.Count > 0;
        return new LinuxGpuReport(environment, hasDriver, driver, cuda is null ? null : "/" + cuda, gpus, sources);
    }

    /// <summary>NVML's answer; a reader that fails is no answer (the real one never throws).</summary>
    private NvmlAnswer? AskNvml()
    {
        try { return nvml?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>"NVRM version: NVIDIA UNIX x86_64 Kernel Module  580.95.05  Tue Sep 23 ..." → 580.95.05 (also the open kernel module's line).</summary>
    internal static string? ModuleVersion(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith("NVRM version:", StringComparison.Ordinal)) continue;
            foreach (var word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (word.Length > 2 && char.IsAsciiDigit(word[0]) && word.Contains('.', StringComparison.Ordinal) && word.All(c => char.IsAsciiDigit(c) || c == '.'))
                    return word;
        }
        return null;
    }

    /// <summary>/proc/driver/nvidia/gpus/&lt;pci&gt;/information: "Model: NVIDIA GeForce RTX 4090", "GPU UUID: GPU-…", "Bus Location: 0000:01:00.0".</summary>
    private List<LinuxNvidiaGpu> ProcGpus(string? driver)
    {
        var list = new List<LinuxNvidiaGpu>();
        var directory = Path.Combine(root, "proc/driver/nvidia/gpus");
        if (!Directory.Exists(directory)) return list;
        foreach (var gpu in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
        {
            var info = ParseInformation(LinuxSources.ReadText(Path.Combine(gpu, "information")));
            var pci = ResourceProbe.PciAddress(info.GetValueOrDefault("Bus Location") ?? Path.GetFileName(gpu));
            list.Add(new LinuxNvidiaGpu(list.Count, info.GetValueOrDefault("Model") is { Length: > 0 } model ? model : "NVIDIA GPU", Uuid(info.GetValueOrDefault("GPU UUID")), pci,
                null, null, null, driver, "procfs"));
        }
        return list;
    }

    internal static Dictionary<string, string> ParseInformation(string? text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in (text ?? "").Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0) result[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }
        return result;
    }

    /// <summary>The query the report asks nvidia-smi.</summary>
    public const string NvidiaSmiArguments = "--query-gpu=index,name,uuid,pci.bus_id,memory.total,memory.used,utilization.gpu,driver_version --format=csv,noheader,nounits";

    /// <summary>
    /// The CSV of <see cref="NvidiaSmiArguments"/>: <c>0, NVIDIA GeForce RTX 5080 Laptop GPU, GPU-…, 00000000:01:00.0, 16303, 1203, 4, 591.84</c>
    /// (memory in MiB; <c>[N/A]</c> and <c>[Not Supported]</c> become null).
    /// </summary>
    internal static IReadOnlyList<LinuxNvidiaGpu> ParseNvidiaSmi(string csv)
    {
        var list = new List<LinuxNvidiaGpu>();
        foreach (var raw in csv.Split('\n'))
        {
            var fields = raw.Trim().Split(',').Select(f => f.Trim()).ToArray();
            if (fields.Length < 8 || !int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)) continue;
            list.Add(new LinuxNvidiaGpu(index, fields[1].Length > 0 ? fields[1] : "NVIDIA GPU", Uuid(fields[2]), Nvml.NormalizePciBusId(Value(fields[3])),
                Mebibytes(fields[4]), Mebibytes(fields[5]), double.TryParse(fields[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var load) ? load : null,
                Value(fields[7]), "nvidia-smi"));
        }
        return list;

        static long? Mebibytes(string text) => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mib) ? mib * 1024 * 1024 : null;
    }

    private static string? Value(string? text) => text is null || text.Length == 0 || text.StartsWith('[') ? null : text;

    /// <summary>"GPU-5f2c…-…" → 32 lower-case hex digits (as NVML and Vulkan report the UUID), or null.</summary>
    internal static string? Uuid(string? text)
    {
        if (Value(text) is not { } value) return null;
        var hex = new string(value.Replace("GPU-", "", StringComparison.OrdinalIgnoreCase).Where(char.IsAsciiHexDigit).Select(char.ToLowerInvariant).ToArray());
        return hex.Length == 32 ? hex : null;
    }

    private string? Smi()
    {
        var program = SmiCandidates.Select(c => Path.Combine(root, c)).FirstOrDefault(File.Exists) ?? (run is not null ? "nvidia-smi" : null);
        if (run is not null) return run(program ?? "nvidia-smi", NvidiaSmiArguments);
        return program is null ? null : RunProcess(program, NvidiaSmiArguments);
    }

    /// <summary>Starts a program and returns its standard output, or null (missing, failed, or slower than five seconds).</summary>
    private static string? RunProcess(string program, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(SmiTimeout))
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                return null;
            }
            return process.ExitCode == 0 && output.Wait(SmiTimeout) ? output.Result : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool Exists(string relative)
    {
        var path = Path.Combine(root, relative);
        try { return File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
}
