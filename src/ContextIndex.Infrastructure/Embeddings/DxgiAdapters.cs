// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>A display adapter as DXGI enumerates it: the order ONNX Runtime's DirectML execution provider uses for its <c>device_id</c>.</summary>
/// <param name="Index">Position in <c>IDXGIFactory1::EnumAdapters1</c> (DirectML's device id; adapter 0 drives the main display).</param>
/// <param name="Luid">The adapter LUID (<see cref="DeviceIdentity.Luid"/> format); the same value Vulkan reports, so devices are matched by it.</param>
/// <param name="DedicatedVideoMemory">Video memory of the adapter (a discrete GPU's VRAM; an integrated GPU's firmware carve-out).</param>
/// <param name="Software">The Microsoft Basic Render Driver or another software adapter (never used for embeddings).</param>
/// <param name="DriverVersion">
/// The user-mode driver version (<c>IDXGIAdapter::CheckInterfaceSupport</c>, e.g. <c>32.0.15.6094</c>); null when DXGI does not report it. A
/// driver update can change the vectors a GPU produces, so the vector-space probes are measured again when it changes.
/// </param>
public sealed record DxgiAdapter(int Index, string Name, uint VendorId, uint DeviceId, string Luid, long DedicatedVideoMemory, long SharedSystemMemory, bool Software,
    string? DriverVersion = null);

/// <summary>
/// Lists the DXGI adapters with a few COM calls through their vtables (<c>CreateDXGIFactory1</c>, <c>EnumAdapters1</c>, <c>GetDesc1</c>):
/// no Direct3D device is created. Never throws; an empty list when DXGI is unavailable (not Windows, Server Core without graphics).
/// </summary>
public static class DxgiAdapters
{
    private const int DxgiErrorNotFound = unchecked((int)0x887A0002);
    private const uint FlagSoftware = 0x2;
    // IUnknown 0-2, IDXGIObject 3-6, IDXGIFactory 7-11, IDXGIFactory1: EnumAdapters1 = 12. IDXGIAdapter 7-9, IDXGIAdapter1: GetDesc1 = 10.
    private const int SlotRelease = 2;
    private const int SlotEnumAdapters1 = 12;
    private const int SlotGetDesc1 = 10;
    // IDXGIAdapter: CheckInterfaceSupport = 9 (with IDXGIDevice's IID it returns the user-mode driver version).
    private const int SlotCheckInterfaceSupport = 9;
    private const string FactoryIid = "770aae78-f26f-4dba-a829-253c83d1b387";
    private const string DxgiDeviceIid = "54ec77fa-1377-44e6-8c32-88fd5f44c84c";

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int CreateFactoryFn(ref Guid iid, out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int EnumAdaptersFn(IntPtr self, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int GetDescFn(IntPtr self, IntPtr description);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate uint ReleaseFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int CheckInterfaceSupportFn(IntPtr self, ref Guid iid, out long version);

    /// <summary>The adapters in DXGI order (software adapters included and flagged).</summary>
    public static IReadOnlyList<DxgiAdapter> Enumerate()
    {
        if (!OperatingSystem.IsWindows()) return [];
        try
        {
            return EnumerateWindows();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return [];
        }
    }

    [SupportedOSPlatform("windows")]
    private static List<DxgiAdapter> EnumerateWindows()
    {
        var result = new List<DxgiAdapter>();
        if (!NativeLibrary.TryLoad("dxgi.dll", typeof(DxgiAdapters).Assembly, DllImportSearchPath.System32, out var library)) return result;
        if (!NativeLibrary.TryGetExport(library, "CreateDXGIFactory1", out var create)) return result;
        var iid = new Guid(FactoryIid);
        if (Marshal.GetDelegateForFunctionPointer<CreateFactoryFn>(create)(ref iid, out var factory) < 0 || factory == IntPtr.Zero) return result;
        // DXGI_ADAPTER_DESC1: WCHAR Description[128]; UINT VendorId, DeviceId, SubSysId, Revision; SIZE_T DedicatedVideoMemory,
        // DedicatedSystemMemory, SharedSystemMemory; LUID AdapterLuid; UINT Flags (312 bytes on 64-bit Windows).
        var description = Marshal.AllocHGlobal(512);
        try
        {
            var enumAdapters = Method<EnumAdaptersFn>(factory, SlotEnumAdapters1);
            for (uint index = 0; index < 64; index++)
            {
                var hr = enumAdapters(factory, index, out var adapter);
                if (hr == DxgiErrorNotFound || hr < 0 || adapter == IntPtr.Zero) break;
                try
                {
                    for (var i = 0; i < 512; i += 8) Marshal.WriteInt64(description, i, 0);
                    if (Method<GetDescFn>(adapter, SlotGetDesc1)(adapter, description) < 0) continue;
                    var size = IntPtr.Size;
                    var name = (Marshal.PtrToStringUni(description, 128) ?? "").TrimEnd('\0').Trim();
                    var vendor = (uint)Marshal.ReadInt32(description, 256);
                    var device = (uint)Marshal.ReadInt32(description, 260);
                    var dedicated = ReadSize(description, 272);
                    var shared = ReadSize(description, 272 + 2 * size);
                    var luidOffset = 272 + 3 * size;
                    var low = (uint)Marshal.ReadInt32(description, luidOffset);
                    var high = Marshal.ReadInt32(description, luidOffset + 4);
                    var flags = (uint)Marshal.ReadInt32(description, luidOffset + 8);
                    var software = (flags & FlagSoftware) != 0 || vendor == 0x1414 && device == 0x8c;
                    result.Add(new DxgiAdapter((int)index, name.Length == 0 ? $"Adapter {index}" : name, vendor, device,
                        DeviceIdentity.Luid(((long)high << 32) | low), dedicated, shared, software, software ? null : DriverVersion(adapter)));
                }
                finally
                {
                    Method<ReleaseFn>(adapter, SlotRelease)(adapter);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(description);
            Method<ReleaseFn>(factory, SlotRelease)(factory);
        }
        return result;

        static long ReadSize(IntPtr buffer, int offset) => IntPtr.Size == 8 ? Marshal.ReadInt64(buffer, offset) : (uint)Marshal.ReadInt32(buffer, offset);
    }

    /// <summary>The user-mode driver version of an adapter ("32.0.15.6094"), else null.</summary>
    private static string? DriverVersion(IntPtr adapter)
    {
        try
        {
            var iid = new Guid(DxgiDeviceIid);
            if (Method<CheckInterfaceSupportFn>(adapter, SlotCheckInterfaceSupport)(adapter, ref iid, out var version) < 0 || version == 0) return null;
            return Format(version);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>A packed driver version (four 16-bit parts, most significant first) as text.</summary>
    internal static string Format(long version) =>
        $"{(version >> 48) & 0xFFFF}.{(version >> 32) & 0xFFFF}.{(version >> 16) & 0xFFFF}.{version & 0xFFFF}";

    private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));
}
