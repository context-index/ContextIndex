// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace ContextIndex.Modules.Projects;

/// <summary>
/// macOS path API of <see cref="OpenedFiles"/>: <c>fcntl(fd, F_GETPATH, buffer)</c> returns the path of the file an open descriptor
/// refers to (links resolved), like Windows' GetFinalPathNameByHandle and Linux' <c>/proc/self/fd</c>.
/// </summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacPaths
{
    private const string LibSystem = "/usr/lib/libSystem.dylib";
    /// <summary><c>F_GETPATH</c> of &lt;sys/fcntl.h&gt;.</summary>
    private const int GetPathCommand = 50;
    /// <summary><c>MAXPATHLEN</c> of &lt;sys/param.h&gt;: the size of the buffer F_GETPATH fills.</summary>
    internal const int MaxPathLength = 1024;
    private const int OpenReadOnly = 0x0000, OpenDirectory = 0x00100000, OpenCloseOnExec = 0x01000000;

    // fcntl and open are variadic C functions. On Apple arm64 variadic arguments are passed on the stack, not in registers, so a
    // plain three-argument declaration would hand fcntl a register it never reads. The arm64 declaration fills the remaining
    // argument registers (x2..x7) with unused values, which places the buffer in the first stack slot, where fcntl reads its
    // third argument. On x64 variadic arguments are passed like the others. open's mode argument is only read with O_CREAT.
    [LibraryImport(LibSystem, EntryPoint = "fcntl", SetLastError = true)]
    private static partial int FcntlPointer(int descriptor, int command, byte* buffer);

    [LibraryImport(LibSystem, EntryPoint = "fcntl", SetLastError = true)]
    private static partial int FcntlPointerArm64(int descriptor, int command, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, byte* buffer);

    [LibraryImport(LibSystem, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, int flags);

    [LibraryImport(LibSystem, EntryPoint = "close", SetLastError = true)]
    private static partial int Close(int descriptor);

    /// <summary>The path of the file <paramref name="handle"/> refers to (F_GETPATH), or null when the query fails.</summary>
    internal static string? FinalPath(SafeFileHandle handle)
    {
        var added = false;
        try
        {
            handle.DangerousAddRef(ref added);
            return FinalPath(checked((int)handle.DangerousGetHandle()));
        }
        finally
        {
            if (added) handle.DangerousRelease();
        }
    }

    /// <summary>The path of a directory as F_GETPATH reports it for an open descriptor of it (comparable with <see cref="FinalPath(SafeFileHandle)"/>).</summary>
    internal static string? FinalDirectoryPath(string directory)
    {
        var descriptor = Open(directory, OpenReadOnly | OpenDirectory | OpenCloseOnExec);
        if (descriptor < 0) return null;
        try
        {
            return FinalPath(descriptor);
        }
        finally
        {
            Close(descriptor);
        }
    }

    private static string? FinalPath(int descriptor)
    {
        var buffer = stackalloc byte[MaxPathLength];
        var result = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? FcntlPointerArm64(descriptor, GetPathCommand, 0, 0, 0, 0, 0, 0, buffer)
            : FcntlPointer(descriptor, GetPathCommand, buffer);
        return result == -1 ? null : OpenedFiles.PathFromBuffer(new ReadOnlySpan<byte>(buffer, MaxPathLength));
    }
}
