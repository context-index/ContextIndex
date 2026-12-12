// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// ONNX Runtime's official builds collect telemetry by default. ContextIndex sends nothing of its models anywhere, so loading this assembly,
/// the only one that uses ONNX Runtime, switches it off for .NET, for the native C runtime (which keeps its own copy of the environment) and
/// for child processes. The switch differs per platform and build:
/// <list type="bullet">
/// <item>Linux and macOS: telemetry is uploaded over HTTPS by the process; <c>ORT_DISABLE_TELEMETRY=1</c> is the documented switch.</item>
/// <item>Windows, the CPU build (1.32): telemetry is ETW events that Windows may upload, and <c>ORT_DISABLE_TELEMETRY</c> has no effect.
/// <c>ORT_RUNNING_UNIT_TESTS=1</c> keeps ONNX Runtime from registering its event provider. That is an internal switch of ONNX Runtime's own
/// test runs, not a public one: in the 1.32 source it is read only by the two telemetry providers, and a later version may drop it.</item>
/// <item>Windows, the DirectML build (1.24.4, the default on Windows): it reads <b>neither variable</b>. <see cref="DisableEvents"/> stops the
/// events after start-up, but the start-up event (runtime version, CPU, memory) is emitted before that can be called, and an event trace
/// session can switch the events on again. Telemetry is therefore <b>not fully off</b> in that build.</item>
/// </list>
/// No elevated ETW trace has been recorded for any build.
/// </summary>
internal static class OnnxTelemetry
{
    public const string Variable = "ORT_DISABLE_TELEMETRY";

    /// <summary>The Windows switch of the CPU build (ONNX Runtime's internal one, see the class summary).</summary>
    public const string WindowsVariable = "ORT_RUNNING_UNIT_TESTS";

#pragma warning disable CA2255 // the one place that runs before any use of ONNX Runtime in every host
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Disable()
    {
        Set(Variable);
        if (OperatingSystem.IsWindows()) Set(WindowsVariable);
    }

    /// <summary>
    /// <see cref="Disable"/> and the API's switch for the events. Use it instead of <see cref="OrtEnv.Instance"/> and call it before every
    /// session: an event trace session on Windows can switch the events on again.
    /// </summary>
    internal static OrtEnv DisableEvents()
    {
        Disable();
        var env = OrtEnv.Instance();
        env.DisableTelemetryEvents();
        return env;
    }

    private static void Set(string name)
    {
        Environment.SetEnvironmentVariable(name, "1");
        try
        {
            if (OperatingSystem.IsWindows()) _ = WindowsPutEnv(name, "1");
            else _ = UnixSetEnv(name, "1", 1);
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
