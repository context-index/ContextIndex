// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ContextIndex.Infrastructure.Npu;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;

namespace ContextIndex.Infrastructure.Embeddings;

internal static class WebGpuRuntime
{
    private static readonly OrtEpRegistry Registry = new();
    private static readonly Lock GraphLock = new();
    private static byte[]? e5Graph;

    private static void Register()
    {
        var library = OperatingSystem.IsWindows() ? "onnxruntime_providers_webgpu.dll" : "libonnxruntime_providers_webgpu.so";
        Registry.Register("contextindex-webgpu", Path.Combine(AppContext.BaseDirectory, library));
    }

    internal static IReadOnlyList<EmbeddingGpu> Detect(IReadOnlyList<EmbeddingGpu>? physical, out string? reason)
    {
        try
        {
            Register();
            var devices = Registry.Devices().Where(d => d.EpName == WebGpuEp.GetEpName() && d.Type == "GPU").ToArray();
            // Standalone providers have no chat-runtime probe. ORT still identifies physical PCI GPUs.
            physical ??= devices.Where(d => d.VendorId is 0x10de or 0x1002 or 0x8086).Select((d, index) =>
            {
                var device = new GpuDevice
                {
                    Index = index, Name = d.Description ?? $"PCI {d.VendorId:x4}:{d.DeviceId:x4}",
                    VendorId = d.VendorId, DeviceId = d.DeviceId,
                };
                return new EmbeddingGpu
                {
                    StableId = device.StableId, Name = device.Name, AdapterIndex = index, VendorId = d.VendorId, DeviceId = d.DeviceId,
                    Kind = d.Metadata.GetValueOrDefault("Discrete") switch
                    {
                        "1" => GpuDeviceKind.Discrete,
                        "0" => GpuDeviceKind.Integrated,
                        _ => GpuDeviceKind.Other,
                    },
                };
            }).ToList();
            var available = Match(physical, devices);
            reason = available.Count == 0 ? "No hardware Vulkan adapter matched a WebGPU execution device." : null;
            return available;
        }
        catch (Exception ex) when (IsDiscoveryFailure(ex))
        {
            reason = ex.Message;
            return [];
        }
    }

    // Vulkan, DXGI and ORT may enumerate adapters in different orders. A PCI product ID alone
    // cannot distinguish two identical boards. Dawn orders adapters by power preference.
    // Only name a GPU when its power class uniquely identifies it in that enumeration.
    internal static IReadOnlyList<EmbeddingGpu> Match(IReadOnlyList<EmbeddingGpu> physical, IReadOnlyList<OrtEpDeviceInfo> devices) =>
        physical.Where(g => (physical.Count == 1 ||
                             g.Kind is GpuDeviceKind.Integrated or GpuDeviceKind.Discrete &&
                             physical.All(p => p.Kind is GpuDeviceKind.Integrated or GpuDeviceKind.Discrete) &&
                             physical.Count(p => p.Kind == g.Kind) == 1) &&
                            physical.Count(p => p.DeviceId == g.DeviceId && p.VendorId == g.VendorId) == 1 &&
                            devices.Count(d => d.DeviceId == g.DeviceId && d.VendorId == g.VendorId) == 1)
            .Select(g => g with { Backend = EmbeddingGpuBackend.WebGPU, AdapterIndex = g.VulkanIndex ?? g.AdapterIndex }).ToList();

    internal static string? TryAppend(SessionOptions options, EmbeddingGpu gpu)
    {
        try
        {
            Register();
            var env = OnnxTelemetry.DisableEvents();
            var device = env.GetEpDevices().Single(d => d.EpName == WebGpuEp.GetEpName() &&
                d.HardwareDevice.Type == OrtHardwareDeviceType.GPU && d.HardwareDevice.VendorId == gpu.VendorId &&
                d.HardwareDevice.DeviceId == gpu.DeviceId);
            options.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_BASIC;
            options.AppendExecutionProvider(env, [device], new Dictionary<string, string>
            {
                ["dawnBackendType"] = "Vulkan",
                ["enableMatmulFp32Accumulation"] = "1",
                ["powerPreference"] = gpu.Kind == GpuDeviceKind.Integrated ? "low-power" : "high-performance",
                ["adapterIndex"] = "0",
                ["deviceId"] = gpu.AdapterIndex.ToString(CultureInfo.InvariantCulture),
            });
            return null;
        }
        catch (Exception ex) when (IsDiscoveryFailure(ex))
        {
            return ex.Message;
        }
    }

    // The graph uses byte offsets into the pinned catalog file. Keep the file open while ORT
    // reads the weights. A different file must never be interpreted using those offsets.
    internal static InferenceSession OpenE5Session(string modelPath, SessionOptions options)
    {
        const string sourceHash = "0e0fe349c99ea21c6f3aa273af21f7fb753c1e1174ef1647032029c2be3251c3";
        using var weights = File.OpenRead(modelPath);
        if (!Convert.ToHexStringLower(SHA256.HashData(weights)).Equals(sourceHash, StringComparison.Ordinal))
            throw new InvalidDataException("WebGPU could not verify the installed multilingual-e5-small-fp16 weights.");
        byte[] graph;
        lock (GraphLock) graph = e5Graph ??= new WebGpuE5Graph(weights).Build();
        options.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;
        options.AddSessionConfigEntry("session.model_external_initializers_file_folder_path", Path.GetDirectoryName(Path.GetFullPath(modelPath))!);
        OnnxTelemetry.DisableEvents();
        return new InferenceSession(graph, options);
    }

    private static bool IsDiscoveryFailure(Exception ex) =>
        ex is OnnxRuntimeException or IOException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException
            or InvalidOperationException or NotSupportedException or ExternalException or TypeInitializationException;
}
