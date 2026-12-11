// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// This machine as plugin requirements see it (<see cref="PluginPlatformCompatibility"/>): operating system, processor architecture, Windows
/// build and the GPUs and NPUs found - the resource monitor's device list (every vendor, GPUs and NPUs), the embedding hardware probe's GPUs
/// and the DXGI adapters, whichever are available. The plugin store, the installer and the plugin list show each plugin's verdict.
/// </summary>
public static class PluginHostPlatformProvider
{
    private static IServiceProvider? services;

    /// <summary>Connects the provider to a host's services (the device sources); null: the DXGI adapters only.</summary>
    public static void Use(IServiceProvider? provider) => services = provider;

    /// <summary>Disconnects <paramref name="provider"/> if it is still the connected one (a stopped host; tests run several in one process).</summary>
    public static void Release(IServiceProvider provider) => Interlocked.CompareExchange(ref services, null, provider);

    /// <summary>windows, linux, macos or other.</summary>
    public static string OperatingSystemName =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "other";

    public static PluginHostPlatform Current() => new(OperatingSystemName, RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
        OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0, Devices());

    /// <summary>The verdict of a plugin's requirements on this machine.</summary>
    public static PluginPlatformVerdict Evaluate(PluginRequirements? requirements) => PluginPlatformCompatibility.Evaluate(requirements, Current());

    private static IReadOnlyList<PluginHostDevice> Devices()
    {
        var devices = new List<PluginHostDevice>();
        var provider = services;
        try
        {
            if (provider?.GetService<IGpuUtilizationSource>()?.Current.Devices is { Count: > 0 } monitored)
                devices.AddRange(monitored.Select(d => new PluginHostDevice(d.Kind == GpuKinds.Npu ? "npu" : "gpu", Known(d.Vendor), d.Name)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try
        {
            if (provider?.GetService<EmbeddingHardwareProbe>()?.Last is { } environment)
                devices.AddRange(environment.SystemGpus.Where(g => g.Backend is not (EmbeddingGpuBackend.CoreML or EmbeddingGpuBackend.Npu))
                    .Select(g => new PluginHostDevice("gpu", PluginPlatformCompatibility.VendorOf(g.VendorId), g.Name)));
            if (Npu.NpuExecutionProviders.Shared?.Current is { Registered: true } npu)
                devices.AddRange(npu.Devices.Select(d => new PluginHostDevice("npu", PluginPlatformCompatibility.VendorOf(d.VendorId), d.Name)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        if (OperatingSystem.IsLinux())
        {
            if (devices.All(d => d.Kind != "gpu"))
                devices.AddRange(new LinuxGpuEnvironment().Cards().Select(d => new PluginHostDevice("gpu", Known(d.Vendor), d.Name)));
            if (devices.All(d => d.Vendor != "nvidia"))
                devices.AddRange(LinuxGpuEnvironment.Current().Nvidia.Select(d => new PluginHostDevice("gpu", "nvidia", d.Name)));
        }
        if (OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.Arm64)
        {
            devices.Add(new PluginHostDevice("gpu", "apple", "Apple GPU"));
            devices.Add(new PluginHostDevice("npu", "apple", "Apple Neural Engine"));
        }
        if (devices.All(d => d.Kind != "gpu") && OperatingSystem.IsWindows())
        {
            try
            {
                devices.AddRange(DxgiAdapters.Enumerate().Where(a => !a.Software)
                    .Select(a => new PluginHostDevice("gpu", PluginPlatformCompatibility.VendorOf(a.VendorId), a.Name)));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }
        return devices.DistinctBy(d => (d.Kind, d.Vendor, d.Name)).ToList();
    }

    private static string Known(string? vendor) => vendor is "nvidia" or "amd" or "intel" or "apple" or "qualcomm" ? vendor : "other";
}
