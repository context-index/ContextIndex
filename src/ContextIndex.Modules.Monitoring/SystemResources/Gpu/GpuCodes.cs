// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Values of <see cref="GpuMetrics.Kind"/>.</summary>
public static class GpuKinds
{
    public const string Gpu = "gpu";
    /// <summary>Neural processing unit: a compute-only AI accelerator without display output (AMD XDNA, Intel AI Boost, Qualcomm Hexagon).</summary>
    public const string Npu = "npu";
}

/// <summary>Values of <see cref="GpuMetrics.DeviceType"/>.</summary>
public static class GpuDeviceTypes
{
    public const string Discrete = "discrete";
    public const string Integrated = "integrated";
    public const string Npu = "npu";
    public const string Unknown = "unknown";
}

/// <summary>Vendor codes of <see cref="GpuMetrics.Vendor"/> (the UI shows the vendor's name; no logos).</summary>
public static class GpuVendorCodes
{
    public const string Nvidia = "nvidia";
    public const string Amd = "amd";
    public const string Intel = "intel";
    public const string Apple = "apple";
    public const string Qualcomm = "qualcomm";
    public const string Microsoft = "microsoft";
    public const string Arm = "arm";
    public const string Other = "other";

    /// <summary>The vendor from the PCI vendor id, else from the Linux driver, else from the name.</summary>
    public static string Of(int? vendorId, string? name, string? driver = null)
    {
        var byId = vendorId switch
        {
            0x10DE => Nvidia,
            0x1002 or 0x1022 => Amd,
            0x8086 or 0x8087 => Intel,
            0x106B => Apple,
            0x5143 or 0x17CB or 0x4D4F4351 => Qualcomm, // PCI ids and the ACPI-style id "QCOM" DXCore reports on Snapdragon
            0x1414 => Microsoft,
            0x13B5 => Arm,
            _ => null,
        };
        if (byId is not null) return byId;
        var byDriver = driver switch
        {
            "amdgpu" or "radeon" or "amdxdna" => Amd,
            "i915" or "xe" or "intel_vpu" or "ivpu" => Intel,
            "nvidia" or "nouveau" or "nvidia-drm" => Nvidia,
            "msm" or "qaic" => Qualcomm,
            "panfrost" or "panthor" or "mali" => Arm,
            "asahi" or "apple" => Apple,
            _ => null,
        };
        return byDriver ?? OfName(name);
    }

    public static string OfName(string? name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Contains("nvidia", StringComparison.Ordinal) || n.Contains("geforce", StringComparison.Ordinal) || n.Contains("quadro", StringComparison.Ordinal)
            || n.Contains("tesla", StringComparison.Ordinal)) return Nvidia;
        if (n.Contains("amd", StringComparison.Ordinal) || n.Contains("radeon", StringComparison.Ordinal)) return Amd;
        if (n.Contains("intel", StringComparison.Ordinal) || n.Contains("iris", StringComparison.Ordinal) || n.Contains("arc ", StringComparison.Ordinal)) return Intel;
        if (n.Contains("apple", StringComparison.Ordinal)) return Apple;
        if (n.Contains("qualcomm", StringComparison.Ordinal) || n.Contains("adreno", StringComparison.Ordinal) || n.Contains("snapdragon", StringComparison.Ordinal)) return Qualcomm;
        if (n.Contains("microsoft", StringComparison.Ordinal)) return Microsoft;
        if (n.Contains("mali", StringComparison.Ordinal)) return Arm;
        return Other;
    }

    /// <summary>The vendor's name as the vendor writes it (empty for <see cref="Other"/>).</summary>
    public static string DisplayName(string code) => code switch
    {
        Nvidia => "NVIDIA",
        Amd => "AMD",
        Intel => "Intel",
        Apple => "Apple",
        Qualcomm => "Qualcomm",
        Microsoft => "Microsoft",
        Arm => "Arm",
        _ => "",
    };
}
