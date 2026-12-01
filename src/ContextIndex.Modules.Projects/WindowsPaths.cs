// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Projects;

/// <summary>Windows path API used by <see cref="SourcePathPolicy"/> to expand 8.3 short names.</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsPaths
{
    /// <summary>The long form of an existing path; the required buffer size when it is too small, 0 on failure.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint GetLongPathName(string shortPath, [Out] char[] longPath, uint bufferLength);

    /// <summary>The path of the file an open handle refers to (links resolved); the required size when the buffer is too small, 0 on failure.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    /// <summary>Opens a file or (with FILE_FLAG_BACKUP_SEMANTICS) a directory; an invalid handle on failure.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation,
        uint flags, IntPtr template);
}
