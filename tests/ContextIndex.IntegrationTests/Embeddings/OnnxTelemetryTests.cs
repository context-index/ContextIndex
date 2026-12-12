// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics.Tracing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Embeddings.HuggingFace;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

public sealed class OnnxTelemetryTests
{
    /// <summary>Tests open ONNX sessions directly, maybe before any Infrastructure code: switch the telemetry off first.</summary>
    [ModuleInitializer]
    internal static void SwitchOff() => OnnxTelemetry.Disable();

    [Fact]
    public void Onnx_runtime_telemetry_is_switched_off()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(OnnxEmbeddingProvider).Module.ModuleHandle);

        Assert.Equal("1", Environment.GetEnvironmentVariable(OnnxTelemetry.Variable));
        if (OperatingSystem.IsWindows()) Assert.Equal("1", Environment.GetEnvironmentVariable("ORT_RUNNING_UNIT_TESTS"));
    }

    /// <summary>
    /// What the Windows switch does, asked from Windows itself: after a session this process has not registered ONNX Runtime's event
    /// provider. Fails without the switch and when a later CPU build no longer reads it.
    /// </summary>
    [Fact]
    public void On_windows_a_cpu_build_session_registers_no_onnx_runtime_event_provider()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ETW is Windows only");
        var runtime = Directory.EnumerateFiles(AppContext.BaseDirectory, "onnxruntime.dll", SearchOption.AllDirectories)
            .First(f => !f.Contains("arm64", StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(Encoding.Latin1.GetString(File.ReadAllBytes(runtime)).Contains("DirectML.dll", StringComparison.Ordinal),
            "The DirectML build (ONNX Runtime 1.24.4) has no switch and registers the provider: see OnnxTelemetry.");
        OnnxTelemetry.DisableEvents();
        using var session = new InferenceSession(TinyOnnx.Projection());

        using var control = new EventSource("ContextIndex-Tests-EtwControl");
        Assert.True(RegisteredHere(control.Guid), "the query does not see this process's own provider");
        // Microsoft.ML.ONNXRuntime (onnxruntime/core/platform/windows/telemetry.cc)
        Assert.False(RegisteredHere(new Guid("3a26b1ff-7484-7484-7484-15261f42614d")), "ONNX Runtime registered its telemetry provider");
    }

    /// <summary>Every environment use and every session goes through the switch: a new path must too.</summary>
    [Fact]
    public void Every_onnx_runtime_path_switches_the_telemetry_off_first()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "ContextIndex.sln"))) root = root.Parent!;
        var files = Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => Path.GetFileName(f) != "OnnxTelemetry.cs")
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .ToList();
        var creating = files.Where(f => f.Text.Contains("new InferenceSession(", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(creating);
        Assert.All(creating, f => Assert.True(f.Text.Contains("OnnxTelemetry.DisableEvents()", StringComparison.Ordinal), f.File));
        Assert.All(files, f => Assert.False(f.Text.Contains("OrtEnv.Instance()", StringComparison.Ordinal), f.File));
    }

    /// <summary>Whether this process has registered the event provider (EnumerateTraceGuidsEx, TraceGuidQueryInfo; needs no rights).</summary>
    private static bool RegisteredHere(Guid provider)
    {
        var buffer = new byte[64 * 1024];
        var error = EnumerateTraceGuidsEx(1, ref provider, 16, buffer, buffer.Length, out _);
        if (error == 4200) return false; // ERROR_WMI_GUID_NOT_FOUND: no process registered it
        Assert.Equal(0, error);
        // TRACE_GUID_INFO {InstanceCount, Reserved}, then per instance {NextOffset, EnableCount, Pid, Flags} and its enable entries.
        var offset = 8;
        for (var i = BitConverter.ToInt32(buffer, 0); i > 0; i--)
        {
            if (BitConverter.ToInt32(buffer, offset + 8) == Environment.ProcessId) return true;
            offset += BitConverter.ToInt32(buffer, offset);
        }
        return false;
    }

    [DllImport("advapi32.dll")]
    private static extern int EnumerateTraceGuidsEx(int infoClass, ref Guid inBuffer, int inBufferSize, byte[] outBuffer, int outBufferSize, out int returnLength);
}
