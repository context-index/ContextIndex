// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.Infrastructure.LiveUsage;

/// <summary>GPU vendors as the live cards show them: a neutral chip icon and the vendor's name (no vendor logo, see docs/MODEL-LIVE-USAGE.md).</summary>
public static class GpuVendors
{
    public const string Nvidia = "nvidia";
    public const string Amd = "amd";
    public const string Intel = "intel";
    public const string Apple = "apple";
    public const string Qualcomm = "qualcomm";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All = [Nvidia, Amd, Intel, Apple, Qualcomm, Other];

    /// <summary>The vendor from the PCI vendor id (DXGI, Vulkan), else from the adapter's name.</summary>
    public static string Of(uint vendorId, string? name) => vendorId switch
    {
        0x10DE => Nvidia,
        0x1002 or 0x1022 => Amd,
        0x8086 => Intel,
        0x106B => Apple,
        0x5143 => Qualcomm,
        _ => OfName(name),
    };

    public static string OfName(string? name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Contains("nvidia", StringComparison.Ordinal) || n.Contains("geforce", StringComparison.Ordinal) || n.Contains("quadro", StringComparison.Ordinal)
            || n.Contains("tesla", StringComparison.Ordinal) || n.Contains("rtx", StringComparison.Ordinal)) return Nvidia;
        if (n.Contains("amd", StringComparison.Ordinal) || n.Contains("radeon", StringComparison.Ordinal)) return Amd;
        if (n.Contains("intel", StringComparison.Ordinal) || n.Contains("arc ", StringComparison.Ordinal) || n.Contains("iris", StringComparison.Ordinal)) return Intel;
        if (n.Contains("apple", StringComparison.Ordinal)) return Apple;
        if (n.Contains("qualcomm", StringComparison.Ordinal) || n.Contains("adreno", StringComparison.Ordinal)) return Qualcomm;
        return Other;
    }

    /// <summary>The vendor's name as written by the vendor (shown next to the neutral chip icon; nominative use only).</summary>
    public static string DisplayName(string vendor) => vendor switch
    {
        Nvidia => "NVIDIA",
        Amd => "AMD",
        Intel => "Intel",
        Apple => "Apple",
        Qualcomm => "Qualcomm",
        _ => "",
    };
}

/// <summary>What is known about the GPU a model runs on, to find its live figures among the system monitor's GPUs.</summary>
/// <param name="Name">The adapter's name (DXGI, Vulkan).</param>
/// <param name="VendorId">PCI vendor id (0: unknown).</param>
/// <param name="Luid">Windows adapter LUID (DXGI, Vulkan <c>deviceLUID</c>).</param>
/// <param name="Uuid">Vulkan <c>deviceUUID</c> (32 hex digits).</param>
/// <param name="PciAddress">Vulkan <c>VK_EXT_pci_bus_info</c> address.</param>
public sealed record GpuIdentity(string? Name, uint VendorId = 0, string? Luid = null, string? Uuid = null, string? PciAddress = null)
{
    public string Vendor => GpuVendors.Of(VendorId, Name);

    public static GpuIdentity Of(GpuDevice device) => new(device.Name, device.VendorId, device.Luid, device.Uuid, device.PciAddress);
}

/// <summary>Why the live figures of a model's GPU are not shown (the UI localizes the codes).</summary>
public static class LiveUnavailableReasons
{
    /// <summary>System monitoring is switched off (configuration or settings): no live samples.</summary>
    public const string MonitoringOff = "monitoring-off";
    /// <summary>The operating system or driver reports no GPU figures here (macOS, a container, a GPU without counters).</summary>
    public const string NoGpuMetrics = "no-gpu-metrics";
    /// <summary>GPU figures exist, but none of them can be told to be this GPU (no shared id and no unique name).</summary>
    public const string NotMatched = "not-matched";
    /// <summary>The model runs on another server (Ollama, an OpenAI-compatible endpoint, a plugin's provider).</summary>
    public const string Remote = "remote";
    /// <summary>The first sample has no rates yet.</summary>
    public const string Warmup = "warmup";
}

/// <summary>A model's GPU and its live figures, or why there are none.</summary>
public sealed record GpuMatch(GpuMetrics? Metrics, string? Unavailable)
{
    public static GpuMatch None(string reason) => new(null, reason);
}

/// <summary>
/// Finds a model's GPU among the system monitor's GPU figures (pure; unit-tested): by the Windows adapter LUID (performance counters, DXGI and
/// Vulkan share it), the NVIDIA UUID (NVML and Vulkan), the PCI address (Linux DRM and Vulkan), else by a name that only one GPU on each side
/// has. Never by position: identical cards in another order would show each other's load.
/// </summary>
public static class LiveGpuMatcher
{
    public static GpuMatch Match(GpuIdentity device, IReadOnlyList<GpuMetrics> gpus)
    {
        var candidates = gpus.Where(g => g.Kind == "gpu").ToList();
        if (candidates.Count == 0) return GpuMatch.None(LiveUnavailableReasons.NoGpuMetrics);
        if (device.Luid is { Length: > 0 } luid && candidates.FirstOrDefault(g => Same(g.Luid, luid)) is { } byLuid) return new GpuMatch(byLuid, null);
        if (Hex(device.Uuid) is { } uuid && candidates.FirstOrDefault(g => Hex(g.Uuid) == uuid) is { } byUuid) return new GpuMatch(byUuid, null);
        if (device.PciAddress is { Length: > 0 } pci && candidates.FirstOrDefault(g => Same(g.PciAddress, pci)) is { } byPci) return new GpuMatch(byPci, null);
        if (device.Name is { Length: > 0 } name)
        {
            var named = candidates.Where(g => Same(g.Name, name)).ToList();
            if (named.Count == 1) return new GpuMatch(named[0], null);
        }
        return GpuMatch.None(LiveUnavailableReasons.NotMatched);
    }

    private static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string? Hex(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var hex = value.Replace("-", "", StringComparison.Ordinal).Trim().ToLowerInvariant();
        if (hex.StartsWith("gpu", StringComparison.Ordinal)) hex = hex[3..];
        return hex.Length == 32 ? hex : null;
    }
}
