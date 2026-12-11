// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>A Windows display or compute adapter (GPU, NPU) as DXCore or the DirectX adapter registry lists it.</summary>
/// <param name="Luid">"0x00000000_0x0001b2c3" (lower case): the key of the GPU performance counters.</param>
/// <param name="Integrated">True for an integrated GPU (shares system memory), false for a discrete one, null when unknown.</param>
/// <param name="Npu">A neural processing unit (DXCore hardware type NPU, or a compute-only adapter without graphics).</param>
/// <param name="Hardware">False for software adapters (Microsoft Basic Render Driver, WARP); they are not shown.</param>
internal sealed record WindowsAdapterInfo(string Luid, string Name, int? VendorId = null, int? DeviceId = null, string? DriverVersion = null,
    long? DedicatedBytes = null, long? SharedBytes = null, bool? Integrated = null, bool Npu = false, bool Hardware = true, string? PciAddress = null,
    string Source = "dxcore");

/// <summary>Adapter inventory and kernel adapter data of Windows (fakeable for tests).</summary>
internal interface IWindowsAdapters
{
    /// <summary>Every hardware GPU, NPU and compute accelerator, in the order DXCore lists them.</summary>
    IReadOnlyList<WindowsAdapterInfo> Enumerate();

    /// <summary>The adapter with this LUID (one that only the counters reported), or null.</summary>
    WindowsAdapterInfo? ByLuid(string luid);

    /// <summary>The adapter temperature the driver reports to Windows (Task Manager's "GPU temperature"), or null.</summary>
    double? TemperatureCelsius(string luid);
}

/// <summary>
/// DXCore (<c>dxcore.dll</c>, Windows 10 2004+; the adapter list DirectML and Task Manager use) for the inventory: GPUs by the
/// hardware type GPU / the D3D11, D3D12 and core compute attributes, NPUs and compute accelerators by their hardware types (Windows 11
/// 24H2+) — name, LUID, PCI vendor and device id, driver version, dedicated and shared memory, integrated or discrete. The kernel
/// thunks of gdi32 (<c>D3DKMTQueryAdapterInfo</c>) add the PCI address and the temperature (the values Task Manager shows). Without
/// DXCore the DirectX adapter registry (<c>HKLM\SOFTWARE\Microsoft\DirectX</c>) is the fallback. Nothing needs elevation.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsAdapters : IWindowsAdapters
{
    private static readonly Guid FactoryIid = new("78ee5945-c36e-4b13-a669-005dd11c0f06");
    private static readonly Guid ListIid = new("526c7776-40e9-459b-b711-f32ad76dfc28");
    private static readonly Guid AdapterIid = new("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e");
    private static readonly Guid D3D11Graphics = new("8c47866b-7583-450d-f0f0-6bada895af4b");
    private static readonly Guid D3D12Graphics = new("0c9ece4d-2f6e-4f01-8c96-e89e331b47b1");
    private static readonly Guid D3D12CoreCompute = new("248e2800-a793-4724-abaa-23a6de1be090");
    private static readonly Guid HardwareGpu = new("b69eb219-3ded-4464-979f-a00bd4687006");
    private static readonly Guid HardwareComputeAccelerator = new("e0b195da-58ef-4a22-90f1-1f28169cab8d");
    private static readonly Guid HardwareNpu = new("d46140c4-add7-451b-9e56-06fe8c3b58ed");

    // DXCoreAdapterProperty
    private const uint InstanceLuid = 0, DriverVersionProperty = 1, DriverDescription = 2, HardwareId = 3, DedicatedAdapterMemory = 7,
        SharedSystemMemory = 9, IsHardware = 11, IsIntegrated = 12;

    private readonly void* factory;

    private WindowsAdapters(void* factory) => this.factory = factory;

    /// <summary>DXCore's adapter factory, or the registry-only fallback when DXCore is missing (Windows before 10 2004, Server Core).</summary>
    public static IWindowsAdapters Create()
    {
        try
        {
            if (NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "dxcore.dll"), out var library)
                && NativeLibrary.TryGetExport(library, "DXCoreCreateAdapterFactory", out var export))
            {
                var create = (delegate* unmanaged[Stdcall]<Guid*, void**, int>)export;
                var iid = FactoryIid;
                void* created;
                if (create(&iid, &created) == 0 && created is not null) return new WindowsAdapters(created);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
        }
        return new RegistryAdapters();
    }

    public IReadOnlyList<WindowsAdapterInfo> Enumerate()
    {
        var result = new List<WindowsAdapterInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // Hardware types first (Windows 11 24H2+ lists NPUs only this way); the API attributes cover older versions.
        foreach (var filter in new[] { HardwareGpu, HardwareNpu, HardwareComputeAccelerator, D3D12Graphics, D3D11Graphics, D3D12CoreCompute })
            foreach (var adapter in List(filter))
                if (seen.Add(adapter.Luid)) result.Add(adapter);
        if (result.Count == 0) return new RegistryAdapters().Enumerate();
        return result;
    }

    public WindowsAdapterInfo? ByLuid(string luid)
    {
        if (WindowsGpu.ParseLuid(luid) is not { } value) return null;
        var vtable = *(void***)factory;
        var iid = AdapterIid;
        void* adapter;
        if (((delegate* unmanaged[Stdcall]<void*, long*, Guid*, void**, int>)vtable[4])(factory, &value, &iid, &adapter) != 0 || adapter is null) return null;
        try { return Describe(adapter); }
        finally { Release(adapter); }
    }

    public double? TemperatureCelsius(string luid) => Kernel.Temperature(luid);

    private List<WindowsAdapterInfo> List(Guid filter)
    {
        var list = new List<WindowsAdapterInfo>();
        var vtable = *(void***)factory;
        var iid = ListIid;
        void* adapterList;
        if (((delegate* unmanaged[Stdcall]<void*, uint, Guid*, Guid*, void**, int>)vtable[3])(factory, 1, &filter, &iid, &adapterList) != 0 || adapterList is null)
            return list;
        try
        {
            var listTable = *(void***)adapterList;
            var count = ((delegate* unmanaged[Stdcall]<void*, uint>)listTable[4])(adapterList);
            for (uint i = 0; i < Math.Min(count, 64u); i++)
            {
                var adapterIid = AdapterIid;
                void* adapter;
                if (((delegate* unmanaged[Stdcall]<void*, uint, Guid*, void**, int>)listTable[3])(adapterList, i, &adapterIid, &adapter) != 0 || adapter is null) continue;
                try
                {
                    if (Describe(adapter) is { } info) list.Add(info);
                }
                finally
                {
                    Release(adapter);
                }
            }
        }
        finally
        {
            Release(adapterList);
        }
        return list;
    }

    private static WindowsAdapterInfo? Describe(void* adapter)
    {
        var vtable = *(void***)adapter;
        var isValid = (delegate* unmanaged[Stdcall]<void*, byte>)vtable[3];
        if (isValid(adapter) == 0) return null;
        long luidValue = 0;
        if (!Property(adapter, InstanceLuid, &luidValue, 8)) return null;
        var luid = WindowsGpu.Luid(luidValue);
        var name = Text(adapter, DriverDescription) ?? "";
        uint* hardware = stackalloc uint[4];
        var hasIds = Property(adapter, HardwareId, hardware, 16);
        ulong driver = 0, dedicated = 0, shared = 0;
        var hasDriver = Property(adapter, DriverVersionProperty, &driver, 8);
        Property(adapter, DedicatedAdapterMemory, &dedicated, 8);
        Property(adapter, SharedSystemMemory, &shared, 8);
        byte isHardware = 1, integrated = 0;
        Property(adapter, IsHardware, &isHardware, 1);
        var hasIntegrated = Property(adapter, IsIntegrated, &integrated, 1);
        var npuAttribute = Attribute(adapter, HardwareNpu) || Attribute(adapter, HardwareComputeAccelerator);
        var graphics = Attribute(adapter, D3D12Graphics) || Attribute(adapter, D3D11Graphics) || Attribute(adapter, HardwareGpu);
        var vendorId = hasIds ? (int?)hardware[0] : null;
        return new WindowsAdapterInfo(luid, name.Trim(), vendorId, hasIds ? (int)hardware[1] : null,
            hasDriver ? WindowsGpu.DriverVersionText(driver) : null, dedicated > 0 ? (long)dedicated : null, shared > 0 ? (long)shared : null,
            hasIntegrated && !npuAttribute ? integrated != 0 : null, npuAttribute || !graphics,
            isHardware != 0 && vendorId != 0x1414 && !name.Contains("Basic Render", StringComparison.OrdinalIgnoreCase), Kernel.Address(luid));
    }

    private static bool Attribute(void* adapter, Guid attribute)
    {
        var vtable = *(void***)adapter;
        return ((delegate* unmanaged[Stdcall]<void*, Guid*, byte>)vtable[4])(adapter, &attribute) != 0;
    }

    private static bool Property(void* adapter, uint property, void* buffer, int size)
    {
        var vtable = *(void***)adapter;
        if (((delegate* unmanaged[Stdcall]<void*, uint, byte>)vtable[5])(adapter, property) == 0) return false;
        return ((delegate* unmanaged[Stdcall]<void*, uint, nuint, void*, int>)vtable[6])(adapter, property, (nuint)size, buffer) == 0;
    }

    private static string? Text(void* adapter, uint property)
    {
        var vtable = *(void***)adapter;
        if (((delegate* unmanaged[Stdcall]<void*, uint, byte>)vtable[5])(adapter, property) == 0) return null;
        nuint size;
        if (((delegate* unmanaged[Stdcall]<void*, uint, nuint*, int>)vtable[7])(adapter, property, &size) != 0 || size == 0 || size > 4096) return null;
        var buffer = new byte[(int)size];
        fixed (byte* b = buffer)
            if (((delegate* unmanaged[Stdcall]<void*, uint, nuint, void*, int>)vtable[6])(adapter, property, size, b) != 0) return null;
        return System.Text.Encoding.UTF8.GetString(buffer).TrimEnd('\0');
    }

    private static void Release(void* unknown)
    {
        var vtable = *(void***)unknown;
        ((delegate* unmanaged[Stdcall]<void*, uint>)vtable[2])(unknown);
    }

    /// <summary>The registry fallback (no DXCore): names and memory sizes DXGI recorded; no NPUs, no integrated flag.</summary>
    private sealed class RegistryAdapters : IWindowsAdapters
    {
        public IReadOnlyList<WindowsAdapterInfo> Enumerate() =>
            WindowsGpu.RegisteredAdapters().Values
                .Select(a => new WindowsAdapterInfo(a.Luid, a.Name, a.VendorId, null, null, a.DedicatedBytes, a.SharedBytes, null, false, !a.Software,
                    Kernel.Address(a.Luid), "registry"))
                .ToList();

        public WindowsAdapterInfo? ByLuid(string luid) => null;

        public double? TemperatureCelsius(string luid) => Kernel.Temperature(luid);
    }

    /// <summary>
    /// gdi32's kernel thunks: <c>D3DKMTOpenAdapterFromLuid</c> and <c>D3DKMTQueryAdapterInfo</c> with <c>KMTQAITYPE_ADAPTERADDRESS</c> (PCI
    /// bus, device, function) and <c>KMTQAITYPE_ADAPTERPERFDATA</c> (temperature in tenths of °C: Task Manager's "GPU temperature").
    /// </summary>
    private static partial class Kernel
    {
        private const int AdapterAddress = 6, AdapterPerfData = 62;

        [StructLayout(LayoutKind.Sequential)]
        private struct OpenFromLuid { public long Luid; public uint Adapter; }

        [StructLayout(LayoutKind.Sequential)]
        private struct QueryInfo { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }

        [LibraryImport("gdi32.dll")] private static partial int D3DKMTOpenAdapterFromLuid(ref OpenFromLuid open);
        [LibraryImport("gdi32.dll")] private static partial int D3DKMTQueryAdapterInfo(ref QueryInfo query);
        [LibraryImport("gdi32.dll")] private static partial int D3DKMTCloseAdapter(ref uint adapter);

        public static string? Address(string luid)
        {
            Span<byte> buffer = stackalloc byte[12];
            if (!Query(luid, AdapterAddress, buffer)) return null;
            var bus = BitConverter.ToUInt32(buffer);
            var device = BitConverter.ToUInt32(buffer[4..]);
            var function = BitConverter.ToUInt32(buffer[8..]);
            return bus > 0xFF || device > 0x1F || function > 7 ? null
                : string.Create(CultureInfo.InvariantCulture, $"0000:{bus:x2}:{device:x2}.{function:x1}");
        }

        public static double? Temperature(string luid)
        {
            // D3DKMT_ADAPTER_PERFDATA: UINT PhysicalAdapterIndex; ULONGLONG ×5; ULONG FanRPM, Power, Temperature; UCHAR PowerStateOverride.
            Span<byte> buffer = stackalloc byte[64];
            if (!Query(luid, AdapterPerfData, buffer)) return null;
            var tenths = BitConverter.ToUInt32(buffer[56..]);
            return tenths is > 0 and < 2000 ? Math.Round(tenths / 10.0, 1) : null;
        }

        private static bool Query(string luid, int type, Span<byte> buffer)
        {
            if (WindowsGpu.ParseLuid(luid) is not { } value) return false;
            try
            {
                var open = new OpenFromLuid { Luid = value };
                if (D3DKMTOpenAdapterFromLuid(ref open) != 0) return false;
                try
                {
                    fixed (byte* data = buffer)
                    {
                        var query = new QueryInfo { Adapter = open.Adapter, Type = type, Data = (IntPtr)data, Size = (uint)buffer.Length };
                        return D3DKMTQueryAdapterInfo(ref query) == 0;
                    }
                }
                finally
                {
                    var handle = open.Adapter;
                    D3DKMTCloseAdapter(ref handle);
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                return false;
            }
        }
    }
}
