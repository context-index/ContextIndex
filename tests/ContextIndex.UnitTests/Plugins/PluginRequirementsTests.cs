// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Plugins;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>
/// Plugin requirements (manifest and catalog <c>requirements</c>) against this machine: operating system, architecture, Windows build and the
/// GPUs/NPUs found, with a plain reason for every mismatch; pricing; and the extension point that takes several acceleration packs.
/// </summary>
public sealed class PluginRequirementsTests
{
    private static PluginHostPlatform Windows(params PluginHostDevice[] devices) => new("windows", "x64", 26200, devices);

    private static readonly PluginRequirements Nvidia = new(["windows", "linux"], ["x64"], null, [new PluginHardwareRequirement("gpu", ["nvidia"], null)], "An NVIDIA GPU.");

    [Fact]
    public void A_plugin_without_requirements_fits_everywhere_but_says_so()
    {
        var verdict = PluginPlatformCompatibility.Evaluate(null, Windows());
        Assert.Equal((true, false), (verdict.Compatible, verdict.Declared));
        Assert.Empty(verdict.Reasons);
    }

    [Fact]
    public void Operating_system_architecture_build_and_hardware_are_checked_with_a_reason_each()
    {
        Assert.True(PluginPlatformCompatibility.Evaluate(Nvidia, Windows(new PluginHostDevice("gpu", "nvidia", "RTX 5080"))).Compatible);

        var mac = PluginPlatformCompatibility.Evaluate(Nvidia, new PluginHostPlatform("macos", "arm64", 0, [new PluginHostDevice("gpu", "apple", "Apple GPU")]));
        Assert.False(mac.Compatible);
        Assert.Equal(["Runs on Windows and Linux only; this is macOS.", "Needs the processor architecture x64; this is arm64.",
            "Needs an NVIDIA GPU; found: Apple GPU."], mac.Reasons);

        var noGpu = PluginPlatformCompatibility.Evaluate(Nvidia, Windows(new PluginHostDevice("gpu", "amd", "Radeon 890M"), new PluginHostDevice("npu", "amd", "NPU")));
        Assert.Equal(["Needs an NVIDIA GPU; found: Radeon 890M, NPU."], noGpu.Reasons);
        Assert.Equal(["Needs an NVIDIA GPU; none was found."], PluginPlatformCompatibility.Evaluate(Nvidia, Windows()).Reasons);

        var build = new PluginRequirements(["windows"], null, 26100, [new PluginHardwareRequirement("gpu", ["amd", "intel"], null)], null);
        var old = PluginPlatformCompatibility.Evaluate(build, new PluginHostPlatform("windows", "x64", 22631, [new PluginHostDevice("gpu", "intel", "Arc")]));
        Assert.Equal(["Needs Windows build 26100 or later (Windows 11 24H2); this is build 22631."], old.Reasons);
        Assert.Equal(["Needs an AMD or an Intel GPU; none was found."], PluginPlatformCompatibility.Evaluate(build, Windows()).Reasons);

        // A hardware requirement of one operating system only applies there.
        var npuOnWindows = new PluginRequirements(null, null, null, [new PluginHardwareRequirement("npu", [], ["windows"])], null);
        Assert.True(PluginPlatformCompatibility.Evaluate(npuOnWindows, new PluginHostPlatform("linux", "x64", 0, [])).Compatible);
        Assert.False(PluginPlatformCompatibility.Evaluate(npuOnWindows, Windows()).Compatible);
    }

    [Fact]
    public void Manifests_declare_requirements_and_pricing_and_invalid_values_are_reported()
    {
        var json = """
            { "schemaVersion": 1, "id": "acme.gpu", "name": "GPU", "version": "1.0.0", "publisher": { "name": "Acme" }, "license": "MIT",
              "pluginApiVersion": 1, "pluginApiMinorVersion": 3, "host": { "minVersion": "0.9.0" }, "capabilities": [ "execution-providers" ],
              "requirements": { "operatingSystems": [ "windows", "linux" ], "architectures": [ "x64" ], "minWindowsBuild": 26100,
                                "hardware": [ { "kind": "gpu", "vendors": [ "nvidia" ] } ], "note": "An NVIDIA GPU." },
              "pricing": { "model": "free", "mayBecomePaid": true } }
            """;
        var manifest = PluginManifestReader.Parse(Encoding.UTF8.GetBytes(json), out var error);
        Assert.True(manifest is not null, error);
        Assert.Empty(PluginManifestReader.Validate(manifest));
        Assert.Equal(26100, manifest.Requirements!.MinWindowsBuild);
        Assert.Equal(("free", true), (manifest.Pricing!.Model, manifest.Pricing.MayBecomePaid));

        var bad = manifest with
        {
            Requirements = new PluginRequirements(["beos"], ["mips"], null, [new PluginHardwareRequirement("tpu", ["acme"], null)], null),
            Pricing = new PluginPricing("cheap", false),
        };
        var errors = PluginManifestReader.Validate(bad);
        Assert.Contains(errors, e => e.Contains("unknown 'beos'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("unknown 'mips'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("kind must be one of gpu, npu", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("unknown 'acme'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("pricing.model", StringComparison.Ordinal));
    }

    [Fact]
    public void Several_acceleration_packs_can_be_active_and_each_vendor_may_sell_its_own()
    {
        var point = PluginExtensionPoints.Find(PluginExtensionPoints.ExecutionProviders)!;
        Assert.Equal((ExtensionCardinality.Multiple, 2), (point.Cardinality, point.ContractVersion));
        Assert.True(point.AllowsFeature(["nvidia-acceleration"]));
        Assert.True(point.AllowsFeature(["amd-acceleration"]));
        Assert.True(point.AllowsFeature(["intel-acceleration"]));
        Assert.False(point.AllowsFeature(["npu-acceleration"]));
        Assert.Equal(ExtensionCardinality.Single, PluginExtensionPoints.Find(PluginExtensionPoints.NpuAcceleration)!.Cardinality);
        Assert.Equal("nvidia", PluginPlatformCompatibility.VendorOf(0x10DE));
        Assert.Equal("amd", PluginPlatformCompatibility.VendorOf(0x1022));
        Assert.Equal("other", PluginPlatformCompatibility.VendorOf(0x1234));
    }
}
