// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Resources;

/// <summary>Why a kind of model can or cannot run on the NPU (the UI localizes the codes; <see cref="NpuSupportStatus.Detail"/> adds facts).</summary>
public static class NpuSupportReasons
{
    /// <summary>The model's runtime can run it on the NPU of this computer.</summary>
    public const string Supported = "supported";
    /// <summary>This computer has no NPU (none was detected).</summary>
    public const string NoNpu = "no-npu";
    /// <summary>The ONNX Runtime of this build has no NPU execution provider (QNN, OpenVINO, VitisAI); DirectML reaches GPUs only.</summary>
    public const string NoOnnxNpuProvider = "no-onnx-npu-provider";
    /// <summary>An NPU execution provider is present, but ContextIndex does not run embedding models on it yet.</summary>
    public const string OnnxNpuProviderNotUsed = "onnx-npu-provider-not-used";
    /// <summary>llama.cpp (the chat runtime: CPU, Vulkan, CUDA builds) has no backend for this NPU.</summary>
    public const string NoLlamaNpuBackend = "no-llama-npu-backend";
    /// <summary>The model's provider runs elsewhere (a server such as Ollama): not this computer's NPU.</summary>
    public const string Remote = "remote";
    /// <summary>
    /// The operating system cannot run NPU execution providers (Windows before 11 24H2, an x86 or Intel Mac, Linux without a configured
    /// provider library).
    /// </summary>
    public const string UnsupportedOs = "npu-unsupported-os";
    /// <summary>An execution provider for this NPU exists (Windows ML catalog) but is not installed: an administrator installs it.</summary>
    public const string ProviderNotInstalled = "npu-provider-not-installed";
    /// <summary>The NPU execution provider is installed, but registering or loading it in this process failed (the detail says why).</summary>
    public const string ProviderFailed = "npu-provider-failed";
    /// <summary>The NPU can run embedding models, but this model has not been prepared for it yet (compiled and checked once by an administrator).</summary>
    public const string ModelNotPrepared = "npu-model-not-prepared";
    /// <summary>This model is being prepared for the NPU now.</summary>
    public const string ModelPreparing = "npu-model-preparing";
    /// <summary>This model was prepared and does not run on this NPU (the detail says why: operators, precision, shapes, compiler failure).</summary>
    public const string ModelUnsupported = "npu-model-unsupported";
    /// <summary>The NPU support is switched off by the configuration (<c>ContextIndex:Embeddings:Npu:Enabled = false</c>).</summary>
    public const string Disabled = "npu-disabled";
    /// <summary>
    /// The NPU could run the model, but no plugin of the <c>npu-acceleration</c> extension point is installed or selected (the option is
    /// offered: choosing it shows where to get one).
    /// </summary>
    public const string PluginRequired = "npu-plugin-required";
    /// <summary>The selected NPU plugin is installed but has no usable licence (it refuses work; every setting is kept).</summary>
    public const string PluginUnlicensed = "npu-plugin-unlicensed";
    /// <summary>The trial of the selected NPU plugin ended: models run on the GPU or the CPU again, every setting is kept.</summary>
    public const string TrialEnded = "npu-trial-ended";
    /// <summary>The model cannot run on an NPU in principle (a decoder with a key/value cache, inputs longer than NPUs are compiled for).</summary>
    public const string ModelIncompatible = "npu-model-incompatible";

    public static readonly IReadOnlyList<string> All =
    [
        Supported, NoNpu, NoOnnxNpuProvider, OnnxNpuProviderNotUsed, NoLlamaNpuBackend, Remote, UnsupportedOs, ProviderNotInstalled, ProviderFailed,
        ModelNotPrepared, ModelPreparing, ModelUnsupported, Disabled, PluginRequired, PluginUnlicensed, ModelIncompatible, TrialEnded,
    ];

    /// <summary>Reasons the option is offered although the NPU is not used yet: choosing it leads to the plugin (not a disabled option).</summary>
    public static bool OffersPlugin(string? reason) => reason is PluginRequired or PluginUnlicensed or TrialEnded;
}

/// <summary>Whether a kind of model can run on the NPU, and why not.</summary>
/// <param name="Kind"><see cref="ModelKinds"/>.</param>
/// <param name="Supported">True only when the runtime really runs such models on the NPU (never guessed).</param>
/// <param name="Reason"><see cref="NpuSupportReasons"/>.</param>
/// <param name="Detail">Facts behind the reason (e.g. the execution providers of this build), English, no secrets.</param>
/// <param name="Model">The model the status is for (null: the kind of model in general).</param>
public sealed record NpuSupportStatus(string Kind, bool Supported, string Reason, string? Detail, string? Model = null);

/// <summary>
/// The NPU support of the model runtimes of this process. Each runtime registers how it decides (the embedding runtime: the execution providers
/// of its ONNX Runtime; the chat runtime: its llama.cpp backends); a plugin that adds NPU support registers a new evaluator (extension point).
/// Without an NPU on the computer nothing is supported.
/// </summary>
public static class NpuSupport
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<string?, NpuSupportStatus>> Evaluators = new(StringComparer.Ordinal);

    /// <summary>Registers (or replaces) how the runtime of <paramref name="kind"/> decides (the same answer for every model).</summary>
    public static void Register(string kind, Func<NpuSupportStatus> evaluate) => Evaluators[kind] = _ => evaluate();

    /// <summary>
    /// Registers (or replaces) how the runtime of <paramref name="kind"/> decides per model (the argument: the model id, or null for the kind in
    /// general). Must be fast: the administration pages ask for every model they show.
    /// </summary>
    public static void Register(string kind, Func<string?, NpuSupportStatus> evaluate) => Evaluators[kind] = evaluate;

    /// <summary>
    /// The support of <paramref name="kind"/> (or of one <paramref name="model"/> of that kind) on a computer with (<paramref name="npuDetected"/>)
    /// or without an NPU. Only a model whose status is supported may be placed on the NPU.
    /// </summary>
    public static NpuSupportStatus For(string kind, bool npuDetected, string? model = null)
    {
        if (!npuDetected) return new NpuSupportStatus(kind, false, NpuSupportReasons.NoNpu, null, model);
        if (!Evaluators.TryGetValue(kind, out var evaluate))
            return new NpuSupportStatus(kind, false, kind == ModelKinds.Chat ? NpuSupportReasons.NoLlamaNpuBackend : NpuSupportReasons.NoOnnxNpuProvider, null, model);
        try
        {
            return evaluate(model) with { Kind = kind, Model = model };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new NpuSupportStatus(kind, false, kind == ModelKinds.Chat ? NpuSupportReasons.NoLlamaNpuBackend : NpuSupportReasons.NoOnnxNpuProvider, ex.Message, model);
        }
    }
}
