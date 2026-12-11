// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>An IOAccelerator service of macOS: its registry id, name, PCI vendor, class and <c>PerformanceStatistics</c> numbers.</summary>
internal sealed record MacAccelerator(string Id, string? Name, int? VendorId, string? ClassName, IReadOnlyDictionary<string, long> Statistics,
    long? VramTotalBytes = null);

/// <summary>macOS accelerator reader (fakeable for tests).</summary>
internal interface IMacAccelerators
{
    IReadOnlyList<MacAccelerator> Read();
}

/// <summary>
/// Maps the IOAccelerator statistics to device figures: <c>Device Utilization %</c> is the GPU share Activity Monitor's GPU history
/// shows, <c>Renderer</c> / <c>Tiler Utilization %</c> are engine shares, <c>In use system memory</c> the unified memory the GPU uses
/// (Apple silicon), <c>vramUsedBytes</c> / <c>vramFreeBytes</c> the video memory of discrete GPUs (Intel Macs). The Neural Engine has
/// no public utilization interface and is not listed.
/// </summary>
internal static class MacGpus
{
    public static List<GpuMetrics> Map(IReadOnlyList<MacAccelerator> accelerators)
    {
        var list = new List<GpuMetrics>();
        foreach (var accelerator in accelerators)
        {
            var stats = accelerator.Statistics;
            var apple = accelerator.VendorId == 0x106B || (accelerator.ClassName?.StartsWith("AGX", StringComparison.Ordinal) ?? false)
                        || (accelerator.Name?.StartsWith("Apple", StringComparison.Ordinal) ?? false);
            var vendor = apple ? GpuVendorCodes.Apple : GpuVendorCodes.Of(accelerator.VendorId, accelerator.Name ?? accelerator.ClassName);
            double? device = Percent(stats, "Device Utilization %") ?? Percent(stats, "GPU Activity(%)");
            var engines = new List<GpuEngineMetrics>();
            if (Percent(stats, "Renderer Utilization %") is { } renderer) engines.Add(new GpuEngineMetrics("3d", renderer));
            if (Percent(stats, "Tiler Utilization %") is { } tiler) engines.Add(new GpuEngineMetrics("other", tiler));
            long? vramUsed = stats.TryGetValue("vramUsedBytes", out var used) ? used : null;
            long? vramTotal = accelerator.VramTotalBytes
                              ?? (vramUsed is not null && stats.TryGetValue("vramFreeBytes", out var free) ? vramUsed + free : null);
            long? shared = stats.TryGetValue("In use system memory", out var inUse) ? inUse : null;
            list.Add(new GpuMetrics
            {
                Id = "iokit:" + accelerator.Id,
                Name = accelerator.Name ?? accelerator.ClassName ?? "GPU",
                Source = "iokit", Kind = GpuKinds.Gpu,
                DeviceType = apple || vendor == GpuVendorCodes.Intel ? GpuDeviceTypes.Integrated
                    : vendor is GpuVendorCodes.Amd or GpuVendorCodes.Nvidia ? GpuDeviceTypes.Discrete : GpuDeviceTypes.Unknown,
                Vendor = vendor, VendorId = accelerator.VendorId,
                HasUtilization = device is not null, UtilizationPercent = device, Engines = engines,
                MemoryUsedBytes = vramUsed, MemoryTotalBytes = vramTotal, SharedMemoryUsedBytes = shared,
            });
        }
        return list;
    }

    private static double? Percent(IReadOnlyDictionary<string, long> stats, string key) =>
        stats.TryGetValue(key, out var value) ? Math.Clamp(value, 0, 100) : null;
}

/// <summary>IOKit and CoreFoundation (part of every macOS installation; no elevation).</summary>
[SupportedOSPlatform("macos")]
internal sealed partial class MacAcceleratorReader : IMacAccelerators
{
    private const string IoKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;
    private const nint SInt64 = 4;

    [LibraryImport(IoKit, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr IOServiceMatching(string name);
    [LibraryImport(IoKit)] private static partial int IOServiceGetMatchingServices(uint mainPort, IntPtr matching, out uint iterator);
    [LibraryImport(IoKit)] private static partial uint IOIteratorNext(uint iterator);
    [LibraryImport(IoKit)] private static partial int IOObjectRelease(uint item);
    [LibraryImport(IoKit)] private static partial int IORegistryEntryCreateCFProperties(uint entry, out IntPtr properties, IntPtr allocator, uint options);
    [LibraryImport(IoKit, StringMarshalling = StringMarshalling.Utf8)] private static partial int IORegistryEntryGetParentEntry(uint entry, string plane, out uint parent);
    [LibraryImport(IoKit)] private static partial int IORegistryEntryGetRegistryEntryID(uint entry, out ulong id);
    [LibraryImport(CoreFoundation, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr CFStringCreateWithCString(IntPtr allocator, string text, uint encoding);
    [LibraryImport(CoreFoundation)] private static partial IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);
    [LibraryImport(CoreFoundation)] private static partial nint CFDictionaryGetCount(IntPtr dictionary);
    [LibraryImport(CoreFoundation)] private static partial void CFDictionaryGetKeysAndValues(IntPtr dictionary, [Out] IntPtr[] keys, [Out] IntPtr[] values);
    [LibraryImport(CoreFoundation)] private static partial nuint CFGetTypeID(IntPtr value);
    [LibraryImport(CoreFoundation)] private static partial nuint CFNumberGetTypeID();
    [LibraryImport(CoreFoundation)] private static partial nuint CFStringGetTypeID();
    [LibraryImport(CoreFoundation)] private static partial nuint CFDataGetTypeID();
    [LibraryImport(CoreFoundation)] private static partial nuint CFDictionaryGetTypeID();
    [LibraryImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool CFNumberGetValue(IntPtr number, nint type, out long value);
    [LibraryImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool CFStringGetCString(IntPtr text, [Out] byte[] buffer, nint size, uint encoding);
    [LibraryImport(CoreFoundation)] private static partial nint CFDataGetLength(IntPtr data);
    [LibraryImport(CoreFoundation)] private static partial IntPtr CFDataGetBytePtr(IntPtr data);
    [LibraryImport(CoreFoundation)] private static partial void CFRelease(IntPtr value);

    public IReadOnlyList<MacAccelerator> Read()
    {
        var list = new List<MacAccelerator>();
        var matching = IOServiceMatching("IOAccelerator");
        if (matching == IntPtr.Zero || IOServiceGetMatchingServices(0, matching, out var iterator) != 0) return list; // consumes matching
        try
        {
            uint entry;
            while ((entry = IOIteratorNext(iterator)) != 0)
            {
                try
                {
                    if (Describe(entry) is { } accelerator) list.Add(accelerator);
                }
                finally
                {
                    IOObjectRelease(entry);
                }
                if (list.Count >= 16) break;
            }
        }
        finally
        {
            IOObjectRelease(iterator);
        }
        return list;
    }

    private static MacAccelerator? Describe(uint entry)
    {
        if (IORegistryEntryCreateCFProperties(entry, out var properties, IntPtr.Zero, 0) != 0 || properties == IntPtr.Zero) return null;
        try
        {
            var statistics = new Dictionary<string, long>(StringComparer.Ordinal);
            if (Value(properties, "PerformanceStatistics") is var perf && perf != IntPtr.Zero && CFGetTypeID(perf) == CFDictionaryGetTypeID())
            {
                var count = (int)Math.Min(CFDictionaryGetCount(perf), 256);
                var keys = new IntPtr[count];
                var values = new IntPtr[count];
                CFDictionaryGetKeysAndValues(perf, keys, values);
                for (var i = 0; i < count; i++)
                    if (Text(keys[i]) is { } key && Number(values[i]) is { } number) statistics[key] = number;
            }
            var className = Text(Value(properties, "IOClass"));
            var name = Text(Value(properties, "model"));
            int? vendor = null;
            long? vramTotal = null;
            if (IORegistryEntryGetParentEntry(entry, "IOService", out var parent) == 0)
            {
                try
                {
                    if (IORegistryEntryCreateCFProperties(parent, out var parentProperties, IntPtr.Zero, 0) == 0 && parentProperties != IntPtr.Zero)
                    {
                        try
                        {
                            name ??= Text(Value(parentProperties, "model"));
                            if (Bytes(Value(parentProperties, "vendor-id")) is { Length: >= 2 } vendorBytes) vendor = vendorBytes[0] | (vendorBytes[1] << 8);
                            if (Number(Value(parentProperties, "VRAM,totalMB")) is > 0 and var megabytes) vramTotal = megabytes * 1024 * 1024;
                        }
                        finally
                        {
                            CFRelease(parentProperties);
                        }
                    }
                }
                finally
                {
                    IOObjectRelease(parent);
                }
            }
            var id = IORegistryEntryGetRegistryEntryID(entry, out var registryId) == 0
                ? registryId.ToString("x", CultureInfo.InvariantCulture) : entry.ToString(CultureInfo.InvariantCulture);
            return new MacAccelerator(id, name?.Trim(), vendor, className, statistics, vramTotal);
        }
        finally
        {
            CFRelease(properties);
        }
    }

    private static IntPtr Value(IntPtr dictionary, string key)
    {
        var cfKey = CFStringCreateWithCString(IntPtr.Zero, key, Utf8);
        if (cfKey == IntPtr.Zero) return IntPtr.Zero;
        try { return CFDictionaryGetValue(dictionary, cfKey); }
        finally { CFRelease(cfKey); }
    }

    private static long? Number(IntPtr value) =>
        value != IntPtr.Zero && CFGetTypeID(value) == CFNumberGetTypeID() && CFNumberGetValue(value, SInt64, out var number) ? number : null;

    /// <summary>A CFString, or a CFData holding text (PCI "model" properties), or null.</summary>
    private static string? Text(IntPtr value)
    {
        if (value == IntPtr.Zero) return null;
        var type = CFGetTypeID(value);
        if (type == CFStringGetTypeID())
        {
            var buffer = new byte[512];
            return CFStringGetCString(value, buffer, buffer.Length, Utf8) ? System.Text.Encoding.UTF8.GetString(buffer).TrimEnd('\0') : null;
        }
        return type == CFDataGetTypeID() && Bytes(value) is { Length: > 0 } bytes ? System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\0') : null;
    }

    private static byte[]? Bytes(IntPtr value)
    {
        if (value == IntPtr.Zero || CFGetTypeID(value) != CFDataGetTypeID()) return null;
        var length = (int)Math.Min(CFDataGetLength(value), 512);
        if (length <= 0) return null;
        var bytes = new byte[length];
        Marshal.Copy(CFDataGetBytePtr(value), bytes, 0, length);
        return bytes;
    }
}
