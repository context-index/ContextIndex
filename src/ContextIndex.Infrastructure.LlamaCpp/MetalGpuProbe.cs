// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Infrastructure.LlamaCpp;

internal static partial class MetalGpuProbe
{
    // Called on the bounded probe thread before llama.cpp is loaded.
    internal static GpuProbeResult Probe()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
            return GpuProbeResult.Unavailable(GpuFallbackReasons.NoBackend);
        // Metal requires CoreGraphics to be linked even in a headless host.
        var graphics = NativeLibrary.Load("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics");
        var pool = objc_autoreleasePoolPush();
        var device = nint.Zero;
        try
        {
            device = MTLCreateSystemDefaultDevice();
            if (device == 0) return GpuProbeResult.Unavailable(GpuFallbackReasons.NoDevice);
            var name = Send(device, Selector("name"));
            var description = Marshal.PtrToStringUTF8(Send(name, Selector("UTF8String")));
            if (string.IsNullOrWhiteSpace(description)) return GpuProbeResult.Unavailable(GpuFallbackReasons.NoDevice);
            var budget = (long)Send(device, Selector("recommendedMaxWorkingSetSize"));
            return new GpuProbeResult
            {
                LoaderFound = true,
                Devices = [new GpuDevice { Index = 0, Name = description, Backend = GpuBackends.Metal,
                    VendorId = 0x106B, Kind = GpuDeviceKind.Integrated, MemoryBytes = budget }],
            };
        }
        finally
        {
            if (device != 0) objc_release(device);
            objc_autoreleasePoolPop(pool);
            NativeLibrary.Free(graphics);
        }
    }

    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

    [LibraryImport("/System/Library/Frameworks/Metal.framework/Metal")]
    private static partial nint MTLCreateSystemDefaultDevice();

    [LibraryImport(ObjectiveC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveC)]
    private static partial void objc_release(nint value);

    [LibraryImport(ObjectiveC)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(ObjectiveC)]
    private static partial void objc_autoreleasePoolPop(nint pool);
}
