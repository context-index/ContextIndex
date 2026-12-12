// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// ONNX Runtime's official builds collect telemetry and upload it to Microsoft unless <c>ORT_DISABLE_TELEMETRY=1</c> is set before ONNX
/// Runtime initializes (its Privacy.md). ContextIndex sends nothing of its models anywhere, so loading this assembly, the only one that uses
/// ONNX Runtime, sets the variable for .NET, for the native C runtime (which keeps its own copy) and for child processes.
/// </summary>
internal static class OnnxTelemetry
{
    public const string Variable = "ORT_DISABLE_TELEMETRY";

#pragma warning disable CA2255 // the one place that runs before any use of ONNX Runtime in every host
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Disable()
    {
        Environment.SetEnvironmentVariable(Variable, "1");
        try
        {
            if (OperatingSystem.IsWindows()) _ = WindowsPutEnv(Variable, "1");
            else _ = UnixSetEnv(Variable, "1", 1);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // The process environment is set; a C runtime without these functions reads it directly.
        }
    }

    [DllImport("ucrtbase.dll", EntryPoint = "_wputenv_s", CharSet = CharSet.Unicode)]
    private static extern int WindowsPutEnv(string name, string value);

    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int UnixSetEnv([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int overwrite);
}
