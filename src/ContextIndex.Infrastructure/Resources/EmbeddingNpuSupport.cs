// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Resources;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.Infrastructure.Resources;

/// <summary>
/// Whether local embedding models (ONNX Runtime) can run on an NPU in this process. NPUs need an NPU execution provider: Qualcomm (QNN),
/// Intel (OpenVINO) or AMD XDNA (VitisAI, Ryzen AI), registered with ContextIndex's ONNX Runtime by the built-in NPU support
/// (<see cref="Npu.NpuModelPreparationService"/>: the Windows ML catalog, configured libraries, CoreML's Neural Engine on Apple Silicon), and a
/// model prepared for the NPU (compiled once for fixed shapes and checked). Hosts without the NPU support (the command-line tool) only
/// report the execution providers built into their ONNX Runtime: DirectML is used with DXGI adapters, which are GPUs only.
/// </summary>
public static class EmbeddingNpuSupport
{
    /// <summary>The ONNX Runtime execution providers that run models on NPUs.</summary>
    public static readonly IReadOnlyList<string> NpuProviders = ["QNNExecutionProvider", "OpenVINOExecutionProvider", "VitisAIExecutionProvider"];

    public static void Register() => NpuSupport.Register(ModelKinds.Embedding, model =>
        Npu.NpuModelPreparationService.Shared is { } npu ? npu.Evaluate(model) : Evaluate(EmbeddingGpuSupport.AvailableProviders));

    /// <summary>The status for the execution providers built into this process's ONNX Runtime, without the NPU support (pure; unit-tested).</summary>
    public static NpuSupportStatus Evaluate(IReadOnlyList<string> providers)
    {
        var available = string.Join(", ", providers.Select(p => p.Replace("ExecutionProvider", "", StringComparison.Ordinal)));
        var npu = providers.Where(p => NpuProviders.Contains(p, StringComparer.Ordinal)).ToList();
        return npu.Count == 0
            ? new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.NoOnnxNpuProvider,
                $"ONNX Runtime execution providers of this build: {(available.Length == 0 ? "none" : available)}.")
            : new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.OnnxNpuProviderNotUsed,
                $"ONNX Runtime has {string.Join(", ", npu)}, but ContextIndex does not place embedding models on it yet.");
    }
}
