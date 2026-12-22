// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// Lists the Vulkan devices through the Vulkan loader of the GPU driver (vulkan-1.dll, libvulkan.so.1) without llama.cpp: name, type
/// (discrete, integrated, ...), Vulkan version, video memory and its free budget. Runs once per process on its own thread with a time limit
/// (a hanging driver never blocks a request) and never throws.
/// </summary>
public sealed class VulkanGpuProbe(ILogger<VulkanGpuProbe> logger) : IGpuProbe
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task<GpuProbeResult>? running;
    // What Vulkan itself found. The GPUs of an acceleration pack are added when the result is read (WithPackDevices): the pack may become
    // active, or install its llama.cpp build, after this probe ran, and the result is kept for the life of the process.
    private GpuProbeResult? last;

    public GpuProbeResult? Last => last is null ? null : WithPackDevices(last);

    /// <summary>
    /// Vulkan lists no GPU llama.cpp can use but an acceleration pack's llama.cpp build can (CUDA on a machine without a Vulkan ICD: Docker
    /// with <c>NVIDIA_DRIVER_CAPABILITIES=compute,utility</c>, notebooks): the pack's devices are the chat runtime's GPUs, so the plan offloads
    /// to them. Vulkan's own devices always win; macOS keeps Metal.
    /// </summary>
    internal static GpuProbeResult WithPackDevices(GpuProbeResult result) =>
        !OperatingSystem.IsMacOS() && !result.Devices.Any(d => d.Supported) && ChatNativeBackendHook.Devices() is { Count: > 0 } devices
            ? new GpuProbeResult { LoaderFound = true, Devices = devices, NvidiaVulkanReason = result.NvidiaVulkanReason, At = result.At }
            : result;

    public async Task<GpuProbeResult> ProbeAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        if (!refresh && last is { } cached) return WithPackDevices(cached);
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!refresh && last is { } current) return WithPackDevices(current);
            // A probe that is still stuck in the driver is not started twice.
            if (running is null || running.IsCompleted) running = StartThread();
            var finished = await Task.WhenAny(running, Task.Delay(TimeLimit, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            var result = finished == running ? running.Result
                : GpuProbeResult.Unavailable(GpuFallbackReasons.ProbeTimeout, $"The Vulkan driver did not answer within {TimeLimit.TotalSeconds:0} s.");
            if (result.Devices.Count > 0)
                logger.LogInformation("Vulkan {Version}: {Devices}", result.InstanceVersion,
                    string.Join("; ", result.Devices.Select(d => $"#{d.Index} {d.Name} ({d.Kind}, Vulkan {d.ApiVersion}, {d.StableId}, {d.MemoryBytes / 1048576} MB" +
                                                                 (d.FreeMemoryBytes is { } free ? $", {free / 1048576} MB free" : "") + (d.Supported ? ")" : ", not usable)"))));
            else logger.LogInformation("No Vulkan GPU: {Reason} {Detail}", result.Reason, result.Detail);
            if (result.NvidiaVulkanReason is { } reason) logger.LogInformation("NVIDIA Vulkan: {Reason}", reason);
            last = result;
            if (refresh) ChatNativeBackendHook.Reset();
            return WithPackDevices(result);
        }
        finally
        {
            gate.Release();
        }
    }

    private static Task<GpuProbeResult> StartThread()
    {
        var completion = new TaskCompletionSource<GpuProbeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var result = OperatingSystem.IsMacOS() ? MetalGpuProbe.Probe() : VulkanNative.Probe();
                var nvidiaReason = NvidiaVulkanDiagnostic.Detect(result.Devices.Any(d =>
                    d.VendorId == 0x10de && d.Backend == GpuBackends.Vulkan && d.Kind != GpuDeviceKind.Cpu));
                completion.TrySetResult(result with { NvidiaVulkanReason = nvidiaReason });
            }
            catch (Exception ex) { completion.TrySetResult(GpuProbeResult.Unavailable(GpuFallbackReasons.ProbeFailed, ex.GetBaseException().Message)); }
        }) { IsBackground = true, Name = "vulkan-probe" };
        // Without the caller's execution context: a probe that hangs in the driver must not keep the caller's async-local state (and with it
        // a host and its services) reachable.
        thread.UnsafeStart();
        return completion.Task;
    }
}

/// <summary>The few Vulkan calls of the probe (function pointers from the loader; fixed offsets of the property structs of the Vulkan 1.x ABI).</summary>
internal static class VulkanNative
{
    private const int Success = 0;
    private const int StructureTypeApplicationInfo = 0;
    private const int StructureTypeInstanceCreateInfo = 1;
    private const int StructureTypeMemoryProperties2 = 1000059006;
    private const int StructureTypeMemoryBudget = 1000237000;
    private const int StructureTypeProperties2 = 1000059001;
    private const int StructureTypeIdProperties = 1000071004;
    private const int StructureTypePciBusInfo = 1000212000;
    private const uint MemoryHeapDeviceLocal = 0x1;
    private const int MaxHeaps = 16;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int EnumerateInstanceVersionFn(out uint version);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int CreateInstanceFn(ref InstanceCreateInfo info, IntPtr allocator, out IntPtr instance);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void DestroyInstanceFn(IntPtr instance, IntPtr allocator);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int EnumeratePhysicalDevicesFn(IntPtr instance, ref uint count, [Out] IntPtr[]? devices);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetPropertiesFn(IntPtr device, IntPtr properties);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int EnumerateDeviceExtensionsFn(IntPtr device, IntPtr layer, ref uint count, IntPtr properties);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr GetInstanceProcAddrFn(IntPtr instance, [MarshalAs(UnmanagedType.LPStr)] string name);

    [StructLayout(LayoutKind.Sequential)]
    private struct ApplicationInfo
    {
        public int SType;
        public IntPtr Next;
        public IntPtr ApplicationName;
        public uint ApplicationVersion;
        public IntPtr EngineName;
        public uint EngineVersion;
        public uint ApiVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceCreateInfo
    {
        public int SType;
        public IntPtr Next;
        public uint Flags;
        public IntPtr ApplicationInfo;
        public uint EnabledLayerCount;
        public IntPtr EnabledLayerNames;
        public uint EnabledExtensionCount;
        public IntPtr EnabledExtensionNames;
    }

    /// <summary>The loader's file name on this platform (null: no Vulkan backend here).</summary>
    public static string? LoaderName =>
        OperatingSystem.IsWindows() ? "vulkan-1.dll" : OperatingSystem.IsLinux() ? "libvulkan.so.1" : null;

    public static GpuProbeResult Probe()
    {
        if (LoaderName is not { } loaderName) return GpuProbeResult.Unavailable(GpuFallbackReasons.NoBackend, "Vulkan is not used on this operating system.");
        // Windows: the loader the GPU driver installs in System32, never the default search (a machine without Vulkan must not load
        // a vulkan-1.dll that someone put there). Elsewhere the system's library search applies.
        IntPtr loader;
        var loaded = OperatingSystem.IsWindows()
            ? NativeLibrary.TryLoad(loaderName, typeof(VulkanNative).Assembly, DllImportSearchPath.System32, out loader)
            : NativeLibrary.TryLoad(loaderName, out loader);
        if (!loaded)
            return GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, $"{loaderName} was not found: no GPU driver with Vulkan support is installed.");
        T Get<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(loader, name));

        var instanceVersion = 1u << 22; // 1.0
        if (NativeLibrary.TryGetExport(loader, "vkEnumerateInstanceVersion", out var enumerateVersion))
            _ = Marshal.GetDelegateForFunctionPointer<EnumerateInstanceVersionFn>(enumerateVersion)(out instanceVersion);
        // Vulkan 1.1 for vkGetPhysicalDeviceMemoryProperties2 (the free-memory budget); llama.cpp needs 1.2 devices anyway.
        var requested = Math.Min(instanceVersion & ~0xFFFu, (1u << 22) | (3u << 12));
        var name = Marshal.StringToHGlobalAnsi("ContextIndex");
        var appInfo = Marshal.AllocHGlobal(Marshal.SizeOf<ApplicationInfo>());
        IntPtr instance = IntPtr.Zero;
        try
        {
            Marshal.StructureToPtr(new ApplicationInfo { SType = StructureTypeApplicationInfo, ApplicationName = name, EngineName = name, ApiVersion = requested }, appInfo, false);
            var create = new InstanceCreateInfo { SType = StructureTypeInstanceCreateInfo, ApplicationInfo = appInfo };
            var result = Get<CreateInstanceFn>("vkCreateInstance")(ref create, IntPtr.Zero, out instance);
            if (result != Success || instance == IntPtr.Zero)
                return GpuProbeResult.Unavailable(GpuFallbackReasons.ProbeFailed, $"vkCreateInstance failed (VkResult {result}).") with { LoaderFound = true, InstanceVersion = Version(instanceVersion) };
            var enumerate = Get<EnumeratePhysicalDevicesFn>("vkEnumeratePhysicalDevices");
            uint count = 0;
            if (enumerate(instance, ref count, null) != Success || count == 0)
                return GpuProbeResult.Unavailable(GpuFallbackReasons.NoDevice, "Vulkan lists no device.") with { LoaderFound = true, InstanceVersion = Version(instanceVersion) };
            var handles = new IntPtr[count];
            enumerate(instance, ref count, handles);
            var getProcAddr = Get<GetInstanceProcAddrFn>("vkGetInstanceProcAddr");
            var memory2Pointer = requested >= ((1u << 22) | (1u << 12)) ? getProcAddr(instance, "vkGetPhysicalDeviceMemoryProperties2") : IntPtr.Zero;
            var memory2 = memory2Pointer != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<GetPropertiesFn>(memory2Pointer) : null;
            var properties2Pointer = requested >= ((1u << 22) | (1u << 12)) ? getProcAddr(instance, "vkGetPhysicalDeviceProperties2") : IntPtr.Zero;
            var properties2 = properties2Pointer != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<GetPropertiesFn>(properties2Pointer) : null;
            var devices = new List<GpuDevice>();
            for (var i = 0; i < (int)count; i++)
                devices.Add(Describe(i, handles[i], Get<GetPropertiesFn>("vkGetPhysicalDeviceProperties"), Get<GetPropertiesFn>("vkGetPhysicalDeviceMemoryProperties"),
                    memory2, Get<EnumerateDeviceExtensionsFn>("vkEnumerateDeviceExtensionProperties"), properties2));
            // Identical cards without a UUID or PCI address are told apart by their order among themselves (never by the loader index alone).
            var probe = new GpuProbeResult { LoaderFound = true, InstanceVersion = Version(instanceVersion), Devices = DeviceIdentity.Number(devices) };
            return devices.Any(d => d.Supported) ? probe
                : probe with { Reason = GpuFallbackReasons.NoDevice, Detail = "No device can run llama.cpp's Vulkan backend (it needs a GPU with Vulkan 1.2 or later)." };
        }
        finally
        {
            if (instance != IntPtr.Zero)
            {
                try { Get<DestroyInstanceFn>("vkDestroyInstance")(instance, IntPtr.Zero); }
                catch (Exception) { /* the result is known; a failing cleanup changes nothing */ }
            }
            Marshal.FreeHGlobal(appInfo);
            Marshal.FreeHGlobal(name);
        }
    }

    private static GpuDevice Describe(int index, IntPtr device, GetPropertiesFn properties, GetPropertiesFn memoryProperties, GetPropertiesFn? memoryProperties2,
        EnumerateDeviceExtensionsFn extensions, GetPropertiesFn? properties2)
    {
        // VkPhysicalDeviceProperties: apiVersion, driverVersion, vendorID, deviceID, deviceType (uint32 each), char deviceName[256], ...
        var props = Marshal.AllocHGlobal(4096);
        var memory = Marshal.AllocHGlobal(1024);
        try
        {
            properties(device, props);
            var apiVersion = (uint)Marshal.ReadInt32(props, 0);
            var driverVersion = (uint)Marshal.ReadInt32(props, 4);
            var vendor = (uint)Marshal.ReadInt32(props, 8);
            var deviceId = (uint)Marshal.ReadInt32(props, 12);
            var type = Marshal.ReadInt32(props, 16);
            var nameBytes = new byte[256];
            Marshal.Copy(props + 20, nameBytes, 0, 256);
            var length = Array.IndexOf(nameBytes, (byte)0);
            var name = Encoding.UTF8.GetString(nameBytes, 0, length < 0 ? 256 : length).Trim();
            var kind = Enum.IsDefined(typeof(GpuDeviceKind), type) ? (GpuDeviceKind)type : GpuDeviceKind.Other;

            // VkPhysicalDeviceMemoryProperties: memoryTypeCount, memoryTypes[32] (8 bytes each), memoryHeapCount (offset 260),
            // memoryHeaps[16] at offset 264: { VkDeviceSize size; VkMemoryHeapFlags flags; } (16 bytes each).
            memoryProperties(device, memory);
            var heaps = Math.Min(MaxHeaps, Marshal.ReadInt32(memory, 260));
            var best = -1;
            long bestSize = 0;
            // A discrete GPU: its largest device-local heap (video memory). An integrated GPU shares the system memory: its device-local heap is
            // often only the firmware carve-out (256-512 MB) while ggml allocates from the shared heap, so the largest heap counts (the planner
            // caps it by the free system memory).
            var shared = kind != GpuDeviceKind.Discrete;
            for (var h = 0; h < heaps; h++)
            {
                var size = Marshal.ReadInt64(memory, 264 + h * 16);
                var flags = (uint)Marshal.ReadInt32(memory, 264 + h * 16 + 8);
                if ((shared || (flags & MemoryHeapDeviceLocal) != 0) && size > bestSize)
                {
                    best = h;
                    bestSize = size;
                }
            }
            long? free = null;
            if (best >= 0 && memoryProperties2 is not null && apiVersion >= ((1u << 22) | (1u << 12)) && HasExtension(device, extensions, "VK_EXT_memory_budget"))
                free = Budget(device, memoryProperties2, best);
            var (uuid, driverUuid, pci, luid) = properties2 is not null && apiVersion >= ((1u << 22) | (1u << 12))
                ? Identity(device, properties2, HasExtension(device, extensions, "VK_EXT_pci_bus_info"))
                : (null, null, null, null);
            return new GpuDevice
            {
                Index = index, Name = name.Length == 0 ? $"Vulkan device {index}" : name, Kind = kind, VendorId = vendor, DeviceId = deviceId, DriverVersion = driverVersion, ApiVersion = Version(apiVersion),
                MemoryBytes = bestSize, FreeMemoryBytes = free, Uuid = uuid, DriverUuid = driverUuid, PciAddress = pci, Luid = luid,
                // ggml's Vulkan backend requires Vulkan 1.2; software renderers (llvmpipe, SwiftShader) report the CPU type.
                Supported = apiVersion >= ((1u << 22) | (2u << 12)) && kind != GpuDeviceKind.Cpu,
            };
        }
        finally
        {
            Marshal.FreeHGlobal(props);
            Marshal.FreeHGlobal(memory);
        }
    }

    /// <summary>VkPhysicalDeviceMemoryProperties2 with VkPhysicalDeviceMemoryBudgetPropertiesEXT chained: budget minus usage of the heap.</summary>
    private static long? Budget(IntPtr device, GetPropertiesFn memoryProperties2, int heap)
    {
        var properties = Marshal.AllocHGlobal(1024);
        var budget = Marshal.AllocHGlobal(512);
        try
        {
            Clear(properties, 1024);
            Clear(budget, 512);
            Marshal.WriteInt32(properties, 0, StructureTypeMemoryProperties2);
            Marshal.WriteIntPtr(properties, 8, budget);
            Marshal.WriteInt32(budget, 0, StructureTypeMemoryBudget);
            memoryProperties2(device, properties);
            // heapBudget[16] at offset 16, heapUsage[16] at offset 144.
            var limit = Marshal.ReadInt64(budget, 16 + heap * 8);
            var used = Marshal.ReadInt64(budget, 144 + heap * 8);
            return limit > 0 ? Math.Max(0, limit - used) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(properties);
            Marshal.FreeHGlobal(budget);
        }
    }

    /// <summary>
    /// VkPhysicalDeviceProperties2 with VkPhysicalDeviceIDProperties chained (and VkPhysicalDevicePCIBusInfoPropertiesEXT when the extension is
    /// present): the device and driver UUIDs, the PCI address and, on Windows, the adapter LUID. Never throws (a driver without them reports nulls).
    /// </summary>
    private static (string? Uuid, string? DriverUuid, string? Pci, string? Luid) Identity(IntPtr device, GetPropertiesFn properties2, bool pciBusInfo)
    {
        var properties = Marshal.AllocHGlobal(4096);
        var id = Marshal.AllocHGlobal(256);
        var pci = Marshal.AllocHGlobal(256);
        try
        {
            Clear(properties, 4096);
            Clear(id, 256);
            Clear(pci, 256);
            Marshal.WriteInt32(properties, 0, StructureTypeProperties2);
            Marshal.WriteIntPtr(properties, 8, id);
            Marshal.WriteInt32(id, 0, StructureTypeIdProperties);
            if (pciBusInfo)
            {
                Marshal.WriteIntPtr(id, 8, pci);
                Marshal.WriteInt32(pci, 0, StructureTypePciBusInfo);
            }
            properties2(device, properties);
            // VkPhysicalDeviceIDProperties: deviceUUID[16] at 16, driverUUID[16] at 32.
            var bytes = new byte[32];
            Marshal.Copy(id + 16, bytes, 0, 32);
            var uuid = DeviceIdentity.Hex(bytes.AsSpan(0, 16));
            var driver = DeviceIdentity.Hex(bytes.AsSpan(16, 16));
            // deviceLUID[8] at 48 (a Windows LUID: LowPart, HighPart), deviceNodeMask at 56, deviceLUIDValid at 60.
            string? luid = null;
            if (Marshal.ReadInt32(id, 60) != 0)
                luid = DeviceIdentity.Luid(((long)Marshal.ReadInt32(id, 52) << 32) | (uint)Marshal.ReadInt32(id, 48));
            string? address = null;
            if (pciBusInfo)
            {
                // VkPhysicalDevicePCIBusInfoPropertiesEXT: pciDomain, pciBus, pciDevice, pciFunction (uint32 each) at 16.
                var domain = (uint)Marshal.ReadInt32(pci, 16);
                var bus = (uint)Marshal.ReadInt32(pci, 20);
                var slot = (uint)Marshal.ReadInt32(pci, 24);
                var function = (uint)Marshal.ReadInt32(pci, 28);
                if (domain != 0 || bus != 0 || slot != 0 || function != 0) address = DeviceIdentity.Pci(domain, bus, slot, function);
            }
            return (uuid, driver, address, luid);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return (null, null, null, null);
        }
        finally
        {
            Marshal.FreeHGlobal(properties);
            Marshal.FreeHGlobal(id);
            Marshal.FreeHGlobal(pci);
        }
    }

    private static bool HasExtension(IntPtr device, EnumerateDeviceExtensionsFn extensions, string wanted)
    {
        // VkExtensionProperties: char extensionName[256]; uint32 specVersion.
        uint count = 0;
        if (extensions(device, IntPtr.Zero, ref count, IntPtr.Zero) != Success || count == 0 || count > 4096) return false;
        var buffer = Marshal.AllocHGlobal((int)count * 260);
        try
        {
            if (extensions(device, IntPtr.Zero, ref count, buffer) is not (Success or 5)) return false;
            for (var i = 0; i < (int)count; i++)
                if (Marshal.PtrToStringAnsi(buffer + i * 260) == wanted) return true;
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void Clear(IntPtr buffer, int length)
    {
        for (var i = 0; i < length; i += 8) Marshal.WriteInt64(buffer, i, 0);
    }

    private static string Version(uint version) =>
        string.Create(CultureInfo.InvariantCulture, $"{(version >> 22) & 0x7F}.{(version >> 12) & 0x3FF}.{version & 0xFFF}");
}
