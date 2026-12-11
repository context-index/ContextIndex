// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// Sets an environment variable that native code reads with <c>getenv</c> (llama.cpp's <c>GGML_VK_VISIBLE_DEVICES</c>): .NET's
/// <see cref="Environment.SetEnvironmentVariable(string, string)"/> does not reach the C runtime's copy on Windows nor <c>environ</c> on Unix.
/// </summary>
internal static partial class NativeEnvironment
{
    public static void Set(string name, string value)
    {
        Environment.SetEnvironmentVariable(name, value);
        try
        {
            if (OperatingSystem.IsWindows()) _ = WindowsPutEnv(name, value);
            else _ = UnixSetEnv(name, value, 1);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // The process environment is set; a C runtime without these functions reads it directly.
        }
    }

    [LibraryImport("ucrtbase.dll", EntryPoint = "_wputenv_s", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsPutEnv(string name, string value);

    [LibraryImport("libc", EntryPoint = "setenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int UnixSetEnv(string name, string value, int overwrite);
}
