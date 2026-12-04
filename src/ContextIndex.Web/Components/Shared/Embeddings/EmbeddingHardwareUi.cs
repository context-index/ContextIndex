// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Embeddings;

/// <summary>Localized texts of the embedding hardware: options, placements, reasons and warnings.</summary>
public static class EmbeddingHardwareUi
{
    /// <summary>Why a model runs on the CPU (or not on the chosen GPU), or why an option cannot be chosen.</summary>
    public static string Reason(IStringLocalizer localizer, string? reason) => reason switch
    {
        EmbeddingHardwareReasons.ChosenCpu => localizer["EmbHwReasonChosenCpu"],
        EmbeddingHardwareReasons.AutoCpu => localizer["EmbHwReasonAutoCpu"],
        EmbeddingHardwareReasons.ConfigurationCpu => localizer["EmbHwReasonConfigurationCpu"],
        EmbeddingHardwareReasons.UnsupportedOs => localizer["EmbHwReasonUnsupportedOs"],
        EmbeddingHardwareReasons.NoDirectMl => localizer["EmbHwReasonNoDirectMl"],
        EmbeddingHardwareReasons.NoWebGpu => localizer["EmbHwNoWebGpu"],
        EmbeddingHardwareReasons.NoDevice => localizer["EmbHwReasonNoDevice"],
        EmbeddingHardwareReasons.DeviceMissing => localizer["EmbHwReasonDeviceMissing"],
        EmbeddingHardwareReasons.LoadFailed => localizer["EmbHwReasonLoadFailed"],
        EmbeddingHardwareReasons.DeviceLost => localizer["EmbHwReasonDeviceLost"],
        EmbeddingHardwareReasons.GpuMemory => localizer["EmbHwReasonGpuMemory"],
        EmbeddingHardwareReasons.AutoNoDiscrete => localizer["EmbHwReasonAutoNoDiscrete"],
        EmbeddingHardwareReasons.DirectMlOutdated => localizer["EmbHwReasonDirectMlOutdated", DirectMlRuntime.MinimumVersion.ToString(3)],
        EmbeddingHardwareReasons.NoCoreMl => localizer["EmbHwReasonNoCoreMl"],
        EmbeddingHardwareReasons.IntegratedFp16 => localizer["EmbHwReasonIntegratedFp16"],
        EmbeddingHardwareReasons.GpuChatMemory => localizer["EmbHwReasonGpuChatMemory"],
        EmbeddingHardwareReasons.VectorSpace => localizer["EmbHwReasonVectorSpace"],
        null or "" => "",
        _ => reason,
    };

    /// <summary>Why an option works but is usually slower.</summary>
    public static string Warning(IStringLocalizer localizer, string? warning) => warning switch
    {
        EmbeddingDeviceWarnings.IntegratedGpu => localizer["EmbHwWarningIntegratedGpu"],
        EmbeddingDeviceWarnings.CpuModel => localizer["EmbHwWarningCpuModel"],
        EmbeddingDeviceWarnings.UntestedModel => localizer["EmbHwWarningUntestedModel"],
        EmbeddingDeviceWarnings.CoreMlUnverified => localizer["EmbHwWarningCoreMlUnverified"],
        null or "" => "",
        _ => warning,
    };

    /// <summary>A risk of using a device in a device pool: the translation of its code, else the host's text.</summary>
    public static string PoolWarning(IStringLocalizer localizer, string? code, string warning) => code switch
    {
        EmbeddingPoolWarnings.IntegratedGpuReset => localizer["DevicePoolWarningIntegratedGpuReset"],
        _ => warning,
    };

    /// <summary>Why no GPU can be chosen at all (the page's notice).</summary>
    public static string Unavailable(IStringLocalizer localizer, string? reason) => reason switch
    {
        EmbeddingHardwareReasons.UnsupportedOs => localizer["EmbHwUnavailableOs"],
        EmbeddingHardwareReasons.NoDirectMl => localizer["EmbHwUnavailableBuild"],
        EmbeddingHardwareReasons.ConfigurationCpu => localizer["EmbHwUnavailableConfiguration"],
        EmbeddingHardwareReasons.NoDevice => localizer["EmbHwUnavailableNoDevice"],
        EmbeddingHardwareReasons.DirectMlOutdated => localizer["EmbHwUnavailableDirectMlOutdated", DirectMlRuntime.MinimumVersion.ToString(3)],
        EmbeddingHardwareReasons.NoCoreMl => localizer["EmbHwUnavailableNoCoreMl"],
        _ => Reason(localizer, reason),
    };

    /// <summary>"RTX 5080 · discrete · 16.0 GB" (integrated GPUs: their own and the shared memory).</summary>
    public static string Gpu(IStringLocalizer localizer, EmbeddingGpu gpu)
    {
        if (gpu.Backend == EmbeddingGpuBackend.CoreML) return $"{gpu.Name} · {localizer["EmbHwCoreMlUnverifiedShort"].Value}";
        var kind = gpu.Kind switch
        {
            GpuDeviceKind.Discrete => localizer["AiGpuKindDiscrete"].Value,
            GpuDeviceKind.Integrated => localizer["AiGpuKindIntegrated"].Value,
            GpuDeviceKind.Virtual => localizer["AiGpuKindVirtual"].Value,
            _ => localizer["AiGpuKindOther"].Value,
        };
        var memory = gpu.DiscreteLike || gpu.SharedMemoryBytes == 0
            ? Ui.Bytes(gpu.DedicatedMemoryBytes)
            : localizer["EmbHwGpuMemoryShared", Ui.Bytes(gpu.DedicatedMemoryBytes), Ui.Bytes(gpu.SharedMemoryBytes)].Value;
        return $"{GpuNames.Short(gpu.Name)} · {kind} · {memory}";
    }

    /// <summary>Where a plan puts the model: "GPU 0: RTX 5080" or "CPU (12 threads)".</summary>
    public static string Placement(IStringLocalizer localizer, EmbeddingDevicePlan plan, int threads) =>
        plan.Gpu is { Backend: EmbeddingGpuBackend.CoreML } ? localizer["EmbHwOnCoreMl"]
        : plan is { Gpu: { } packGpu, Provider: { } provider } ? OnPack(localizer, provider, plan.ProviderPack, packGpu.Name)
        : plan.Gpu is { } gpu ? localizer["EmbHwOnGpu", gpu.AdapterIndex, GpuNames.Short(gpu.Name)] : localizer["EmbHwOnCpu", threads];

    /// <summary>Where a loaded model runs.</summary>
    public static string Running(IStringLocalizer localizer, EmbeddingExecution execution) =>
        execution is { OnGpu: true, Backend: EmbeddingGpuBackend.CoreML } ? localizer["EmbHwOnCoreMl"]
        : execution is { OnGpu: true, Provider: { } provider } ? OnPack(localizer, provider, execution.ProviderPack, execution.DeviceName)
        : execution.OnGpu ? localizer["EmbHwOnGpu", execution.AdapterIndex ?? 0, GpuNames.Short(execution.DeviceName)] : localizer["EmbHwOnCpu", execution.Threads];

    /// <summary>"CUDA by NVIDIA acceleration pack: Tesla T4": the provider, the pack that serves it and the GPU (no Vulkan needed).</summary>
    private static string OnPack(IStringLocalizer localizer, string provider, string? pack, string? device) =>
        localizer["EmbHwOnGpuPack", OnnxEmbeddingProvider.ProviderLabel(provider), pack ?? "", GpuNames.Short(device)];

    /// <summary>
    /// The label of an option: "Automatic (CPU)", "CPU (12 threads)", "RTX 5080 · discrete · 16.0 GB", with the reason when it cannot be chosen.
    /// </summary>
    public static string Option(IStringLocalizer localizer, EmbeddingDeviceOption option, int threads, string? automaticNow = null)
    {
        var label = option.Choice switch
        {
            EmbeddingDeviceChoices.Auto when option.Plan is { } plan => localizer["EmbHwOptionAutoGives", Placement(localizer, plan, threads)].Value,
            EmbeddingDeviceChoices.Auto when automaticNow is not null => localizer["EmbHwOptionAutoGives", automaticNow].Value,
            EmbeddingDeviceChoices.Auto => localizer["EmbHwOptionAuto"].Value,
            EmbeddingDeviceChoices.Cpu => localizer["EmbHwOnCpu", threads].Value,
            _ => option.Gpu is { Backend: EmbeddingGpuBackend.CoreML } coreMl ? Gpu(localizer, coreMl)
                : option.Gpu is { } gpu ? localizer["EmbHwOptionGpu", gpu.AdapterIndex, Gpu(localizer, gpu)].Value : option.Choice,
        };
        return option.Enabled ? label : $"{label} · {ShortReason(localizer, option.Reason)}";
    }

    /// <summary>The reason in an option's label: short where the full one is a sentence (the (i) next to the select explains it).</summary>
    public static string ShortReason(IStringLocalizer localizer, string? reason) => reason switch
    {
        EmbeddingHardwareReasons.IntegratedFp16 => localizer["EmbHwReasonIntegratedFp16Short"],
        _ => Reason(localizer, reason),
    };

    /// <summary>
    /// Why a model is not loaded (its last unload): "Unloaded after 15 min idle", "Unloaded to free the GPU for qwen3-4b", "Unloaded by Anna";
    /// null without an unload.
    /// </summary>
    public static string? UnloadNote(IStringLocalizer localizer, EmbeddingUnloadInfo? unload) => unload?.Kind switch
    {
        EmbeddingUnloadKinds.Idle => localizer["LuUnloadedIdle", unload.IdleMinutes ?? 0].Value,
        EmbeddingUnloadKinds.GpuForChat => localizer["LuUnloadedForChat", ChatModelName(unload.ForModel)].Value,
        EmbeddingUnloadKinds.Manual => localizer["LuUnloadedManual", unload.Actor].Value,
        _ => null,
    };

    /// <summary>The name of a chat model reference ("local:qwen3-4b" → "qwen3-4b").</summary>
    public static string ChatModelName(string? reference) =>
        reference is null ? "" : ContextIndex.Modules.Chat.ChatModelRef.TryParse(reference, out var parsed) ? parsed.Name : reference;

    /// <summary>"16.0 GB" in the UI culture (bytes).</summary>
    public static string Bytes(long bytes) => Ui.Bytes(bytes);

    public static string Number(int value) => value.ToString("N0", CultureInfo.CurrentCulture);
}
