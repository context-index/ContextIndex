// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>Where a plugin can run (manifest and catalog <c>requirements</c>): each non-empty list must contain the machine's value; one hardware entry suffices.</summary>
/// <param name="OperatingSystems">windows, linux, macos.</param>
/// <param name="Architectures">x64, arm64.</param>
/// <param name="MinWindowsBuild">The oldest Windows build (26100 = Windows 11 24H2), null: any.</param>
/// <param name="Hardware">Devices the plugin needs (any of them).</param>
/// <param name="Note">What else it needs, shown with the verdict (English, at most 500 characters).</param>
public sealed record PluginRequirements(IReadOnlyList<string>? OperatingSystems, IReadOnlyList<string>? Architectures, int? MinWindowsBuild,
    IReadOnlyList<PluginHardwareRequirement>? Hardware, string? Note);

/// <summary>A device a plugin needs.</summary>
/// <param name="Kind">gpu or npu.</param>
/// <param name="Vendors">nvidia, amd, intel, apple, qualcomm (empty: any vendor).</param>
/// <param name="OperatingSystems">Only on these operating systems (empty: on all the plugin supports).</param>
public sealed record PluginHardwareRequirement(string? Kind, IReadOnlyList<string>? Vendors, IReadOnlyList<string>? OperatingSystems);

/// <summary>Whether a plugin is free (manifest and catalog <c>pricing</c>).</summary>
/// <param name="Model"><see cref="PluginPricingModels"/>.</param>
/// <param name="MayBecomePaid">A free plugin with free-plugin terms: installing it requires accepting <c>FreePluginTerms</c>.</param>
public sealed record PluginPricing(string? Model, bool MayBecomePaid)
{
    /// <summary>
    /// The plugin has a basic level (manifest <c>pricing.basicLevel</c>, with model <c>paid</c>): its code checks its licence's features
    /// (<c>PluginLicenseStatus.HasFeature</c>) for every function beyond the basic level, so a licence that carries only the basic level's
    /// features (the free licence the catalog offers for such a plugin) enables the basic level only. Hosts before 0.9.0-beta.6 refuse a
    /// manifest with the member (they reject unknown members), so it requires <c>host.minVersion</c> 0.9.0-beta.6 or later (manifest
    /// validation checks it). A released plugin may declare it only in a version that checks the features, with a minimum version so that
    /// no older version runs with such a licence.
    /// </summary>
    public bool BasicLevel { get; init; }

    /// <summary>The first host version that reads <see cref="BasicLevel"/>.</summary>
    public const string BasicLevelMinHostVersion = "0.9.0-beta.6";

    /// <summary>
    /// The plugin needs the free licence the catalog offers: a free plugin always; a paid plugin with a basic level when the catalog offers
    /// the free licence of that level.
    /// </summary>
    public bool UsesFreeLicence(bool catalogOffersBasicLevel) => Model == PluginPricingModels.Free || (Model == PluginPricingModels.Paid && BasicLevel && catalogOffersBasicLevel);
}

public static class PluginPricingModels
{
    public const string Free = "free";
    public const string Paid = "paid";
    public static IReadOnlyList<string> All { get; } = [Free, Paid];
}

/// <summary>The machine a plugin is checked against.</summary>
/// <param name="OperatingSystem">windows, linux, macos or other.</param>
/// <param name="Architecture">x64, arm64, ...</param>
/// <param name="WindowsBuild">The Windows build, 0 elsewhere.</param>
/// <param name="Devices">The GPUs and NPUs found (kind and vendor).</param>
public sealed record PluginHostPlatform(string OperatingSystem, string Architecture, int WindowsBuild, IReadOnlyList<PluginHostDevice> Devices);

/// <param name="Kind">gpu or npu.</param>
/// <param name="Vendor">nvidia, amd, intel, apple, qualcomm or other.</param>
public sealed record PluginHostDevice(string Kind, string Vendor, string Name);

/// <summary>A plugin's fit for this machine.</summary>
/// <param name="Compatible">It can run here (as far as the declaration tells).</param>
/// <param name="Reasons">Why not (English), empty when compatible.</param>
/// <param name="Declared">The plugin declared its requirements (false: compatible because nothing is known against it).</param>
public sealed record PluginPlatformVerdict(bool Compatible, IReadOnlyList<string> Reasons, bool Declared);

/// <summary>Evaluates <see cref="PluginRequirements"/> against a <see cref="PluginHostPlatform"/> (pure).</summary>
public static class PluginPlatformCompatibility
{
    public static IReadOnlyList<string> KnownOperatingSystems { get; } = ["windows", "linux", "macos"];
    public static IReadOnlyList<string> KnownArchitectures { get; } = ["x64", "arm64", "x86", "arm"];
    public static IReadOnlyList<string> KnownKinds { get; } = ["gpu", "npu"];
    public static IReadOnlyList<string> KnownVendors { get; } = ["nvidia", "amd", "intel", "apple", "qualcomm"];

    /// <summary>Problems of a declaration (manifest validation); empty when valid or absent.</summary>
    public static IReadOnlyList<string> Validate(PluginRequirements? requirements)
    {
        var errors = new List<string>();
        if (requirements is null) return errors;
        foreach (var os in requirements.OperatingSystems ?? [])
            if (!KnownOperatingSystems.Contains(os, StringComparer.Ordinal)) errors.Add($"requirements.operatingSystems: unknown '{Clip(os)}' (known: {string.Join(", ", KnownOperatingSystems)}).");
        foreach (var arch in requirements.Architectures ?? [])
            if (!KnownArchitectures.Contains(arch, StringComparer.Ordinal)) errors.Add($"requirements.architectures: unknown '{Clip(arch)}' (known: {string.Join(", ", KnownArchitectures)}).");
        if (requirements.MinWindowsBuild is < 0 or > 1_000_000) errors.Add("requirements.minWindowsBuild must be a Windows build number.");
        if (requirements.Note is { Length: > 500 }) errors.Add("requirements.note is limited to 500 characters.");
        if (requirements.Hardware is { Count: > 20 }) errors.Add("requirements.hardware lists more than 20 entries.");
        foreach (var hardware in requirements.Hardware ?? [])
        {
            if (!KnownKinds.Contains(hardware.Kind ?? "", StringComparer.Ordinal)) errors.Add($"requirements.hardware[].kind must be one of {string.Join(", ", KnownKinds)}.");
            foreach (var vendor in hardware.Vendors ?? [])
                if (!KnownVendors.Contains(vendor, StringComparer.Ordinal)) errors.Add($"requirements.hardware[].vendors: unknown '{Clip(vendor)}' (known: {string.Join(", ", KnownVendors)}).");
            foreach (var os in hardware.OperatingSystems ?? [])
                if (!KnownOperatingSystems.Contains(os, StringComparer.Ordinal)) errors.Add($"requirements.hardware[].operatingSystems: unknown '{Clip(os)}'.");
        }
        return errors;
    }

    /// <summary>Whether the plugin fits the machine, and why not.</summary>
    public static PluginPlatformVerdict Evaluate(PluginRequirements? requirements, PluginHostPlatform platform)
    {
        if (requirements is null) return new PluginPlatformVerdict(true, [], false);
        var reasons = new List<string>();
        if (requirements.OperatingSystems is { Count: > 0 } systems && !systems.Contains(platform.OperatingSystem, StringComparer.Ordinal))
            reasons.Add($"Runs on {Names(systems)} only; this is {Name(platform.OperatingSystem)}.");
        if (requirements.Architectures is { Count: > 0 } architectures && !architectures.Contains(platform.Architecture, StringComparer.Ordinal))
            reasons.Add($"Needs the processor architecture {string.Join(" or ", architectures)}; this is {platform.Architecture}.");
        if (platform.OperatingSystem == "windows" && requirements.MinWindowsBuild is { } build && platform.WindowsBuild > 0 && platform.WindowsBuild < build)
            reasons.Add($"Needs Windows build {build} or later{(build >= 26100 ? " (Windows 11 24H2)" : "")}; this is build {platform.WindowsBuild}.");
        var hardware = (requirements.Hardware ?? []).Where(h => h.OperatingSystems is not { Count: > 0 } only || only.Contains(platform.OperatingSystem, StringComparer.Ordinal)).ToList();
        if (hardware.Count > 0 && !hardware.Any(h => platform.Devices.Any(d => Matches(h, d))))
        {
            var found = platform.Devices.Count == 0 ? "none was found" : "found: " + string.Join(", ", platform.Devices.Select(d => d.Name).Distinct(StringComparer.Ordinal).Take(4));
            reasons.Add($"Needs {string.Join(" or ", hardware.Select(Describe).Distinct(StringComparer.Ordinal))}; {found}.");
        }
        return new PluginPlatformVerdict(reasons.Count == 0, reasons, true);
    }

    /// <summary>The vendor name of a PCI vendor id (lower case, as in requirements), or "other".</summary>
    public static string VendorOf(uint pciVendorId) => pciVendorId switch
    {
        0x10DE => "nvidia",
        0x1002 or 0x1022 => "amd",
        0x8086 => "intel",
        0x106B => "apple",
        0x5143 or 0x4D4F4351 => "qualcomm",
        _ => "other",
    };

    private static bool Matches(PluginHardwareRequirement requirement, PluginHostDevice device) =>
        string.Equals(requirement.Kind, device.Kind, StringComparison.Ordinal)
        && (requirement.Vendors is not { Count: > 0 } vendors || vendors.Contains(device.Vendor, StringComparer.Ordinal));

    private static string Describe(PluginHardwareRequirement requirement) =>
        (requirement.Vendors is { Count: > 0 } vendors ? string.Join(" or ", vendors.Select(Vendor)) + " " : "a ") + (requirement.Kind ?? "device").ToUpperInvariant();

    private static string Vendor(string vendor) => vendor switch { "nvidia" => "an NVIDIA", "amd" => "an AMD", "intel" => "an Intel", "apple" => "an Apple", "qualcomm" => "a Qualcomm", _ => vendor };

    private static string Names(IEnumerable<string> systems) => string.Join(" and ", systems.Select(Name));

    private static string Name(string os) => os switch { "windows" => "Windows", "linux" => "Linux", "macos" => "macOS", _ => os };

    private static string Clip(string value) => value.Length > 40 ? value[..40] : value;
}
