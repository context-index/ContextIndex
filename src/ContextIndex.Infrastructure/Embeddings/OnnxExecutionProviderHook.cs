// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// The process-wide hook through which the GPU sessions of local embedding models reach the execution provider pack of the
/// <c>execution-providers</c> extension point (set by the host; null: the built-in DirectML or CoreML only).
/// </summary>
public static class OnnxExecutionProviderHook
{
    /// <summary>Adds the pack's execution provider to the options; returns its name, or null for the built-in one.</summary>
    public static Func<SessionOptions, EmbeddingGpu, string, string?>? Configure { get; set; }

    /// <summary>Told when a pack's provider was added but the session could not be created or run (GPU, provider, reason).</summary>
    public static Action<EmbeddingGpu, string, string>? Failed { get; set; }

    internal static void ReportFailure(EmbeddingGpu gpu, string provider, string reason)
    {
        try { Failed?.Invoke(gpu, provider, reason); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    internal static string? TryConfigure(SessionOptions options, EmbeddingGpu gpu, string model)
    {
        try { return Configure?.Invoke(options, gpu, model); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
