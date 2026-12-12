// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using ContextIndex.Infrastructure.Embeddings;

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
    }
}
