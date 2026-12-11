// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Explains a Linux NVIDIA device missing from the Vulkan inventory, independently of other usable adapters.</summary>
public static class NvidiaVulkanDiagnostic
{
    public const string MissingGraphics = "NVIDIA_DRIVER_CAPABILITIES does not include graphics.";
    public const string MissingContainerIcd = "The container has no NVIDIA Vulkan ICD.";
    public const string ContainerDriver = "The container exposes an NVIDIA Vulkan ICD, but Vulkan cannot enumerate the NVIDIA GPU.";
    public const string HostDriver = "Vulkan cannot enumerate the NVIDIA GPU. Check the host NVIDIA Vulkan driver package.";
    public const string Wsl2 = "WSL 2 reaches the NVIDIA GPU through the Windows driver; Vulkan lists only a software renderer there.";

    private static readonly Lazy<Nvml?> NvidiaLibrary = new(Nvml.TryLoad);

    public static string? Detect(bool vulkanHasNvidia)
    {
        if (!OperatingSystem.IsLinux() || vulkanHasNvidia) return null;
        var report = LinuxGpuEnvironment.Current();
        var nvml = report.Nvidia.Count == 0 && NvidiaLibrary.Value?.Sample().Count > 0;
        if (report.Nvidia.Count == 0 && !nvml) return null;
        var selected = Environment.GetEnvironmentVariable("VK_DRIVER_FILES");
        if (string.IsNullOrWhiteSpace(selected)) selected = Environment.GetEnvironmentVariable("VK_ICD_FILENAMES");
        return Diagnose(report.Nvidia.Count > 0, nvml, vulkanHasNvidia, LinuxSources.InContainer("/"),
            Environment.GetEnvironmentVariable("NVIDIA_DRIVER_CAPABILITIES"), HasNvidiaIcd("/", selected), report.Wsl2);
    }

    internal static string? Diagnose(bool hostGpu, bool nvmlGpu, bool vulkanGpu, bool container, string? capabilities, bool hasIcd, bool wsl2 = false)
    {
        if (vulkanGpu || !(hostGpu || nvmlGpu)) return null;
        if (wsl2) return Wsl2;
        if (!container) return HostDriver;
        if (!(capabilities ?? "").Split(',', StringSplitOptions.TrimEntries).Any(c => c is "graphics" or "all"))
            return MissingGraphics;
        return hasIcd ? ContainerDriver : MissingContainerIcd;
    }

    internal static bool HasNvidiaIcd(string root, string? selected)
    {
        if (!string.IsNullOrWhiteSpace(selected))
            return selected.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(IsNvidiaManifest);
        foreach (var relative in new[] { "etc/vulkan/icd.d", "usr/share/vulkan/icd.d", "usr/local/share/vulkan/icd.d" })
        {
            var directory = Path.Combine(root, relative);
            try
            {
                if (Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*.json").Any(IsNvidiaManifest)) return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Try the next loader directory. */ }
        }
        return false;
    }

    private static bool IsNvidiaManifest(string path) =>
        LinuxSources.ReadText(path)?.Contains("nvidia", StringComparison.OrdinalIgnoreCase) == true;
}
