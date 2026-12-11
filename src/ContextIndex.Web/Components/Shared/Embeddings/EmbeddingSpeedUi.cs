// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Embeddings;

/// <summary>Localized texts of the expected indexing speed: devices, speeds, confidence and the typical project.</summary>
public static class EmbeddingSpeedUi
{
    /// <summary>"CPU (12 threads)" or "GPU 0: RTX 5080".</summary>
    public static string Device(IStringLocalizer localizer, EmbeddingDeviceSpeed speed) =>
        speed.Gpu is { Backend: EmbeddingGpuBackend.CoreML } ? localizer["EmbHwOnCoreMl"]
        : speed.Gpu is { } gpu ? localizer["EmbHwOnGpu", gpu.AdapterIndex, GpuNames.Short(gpu.Name)] : localizer["EmbHwOnCpu", speed.Threads];

    /// <summary>"52 chunks/s" for a measurement, "≈ 52 chunks/s" for an estimate.</summary>
    public static string Speed(IStringLocalizer localizer, double? chunksPerSecond, bool measured)
    {
        if (chunksPerSecond is not { } value) return "–";
        var number = Number(value);
        return measured ? localizer["EmbSpeedMeasuredValue", number] : localizer["EmbSpeedEstimatedValue", number];
    }

    /// <summary>One decimal below ten, whole numbers above.</summary>
    public static string Number(double value) => value.ToString(value >= 10 ? "N0" : "0.#", CultureInfo.CurrentCulture);

    /// <summary>The time for the typical project ("&lt; 1m", "3m 00s"), "unknown" without a speed.</summary>
    public static string Duration(IStringLocalizer localizer, double? seconds) => EmbeddingUi.Estimate(localizer, seconds);

    /// <summary>The label of a confidence: "Measured here", "Estimated", "Rough estimate".</summary>
    public static string Confidence(IStringLocalizer localizer, string? confidence) => confidence switch
    {
        EmbeddingSpeedConfidence.Measured => localizer["EmbSpeedConfMeasured"],
        EmbeddingSpeedConfidence.Estimated => localizer["EmbSpeedConfEstimated"],
        EmbeddingSpeedConfidence.Rough => localizer["EmbSpeedConfRough"],
        _ => "",
    };

    /// <summary>What a confidence means (the badge's tooltip and the screen reader text).</summary>
    public static string ConfidenceHint(IStringLocalizer localizer, EmbeddingDeviceSpeed speed)
    {
        var hint = speed.Confidence switch
        {
            EmbeddingSpeedConfidence.Measured => localizer["EmbSpeedConfMeasuredHint", EmbeddingUi.Number(speed.MeasuredChunks)].Value,
            EmbeddingSpeedConfidence.Estimated => localizer["EmbSpeedConfEstimatedHint"].Value,
            EmbeddingSpeedConfidence.Rough => localizer["EmbSpeedConfRoughHint"].Value,
            _ => "",
        };
        return speed.Calibrated && speed.Confidence != EmbeddingSpeedConfidence.Measured ? $"{hint} {localizer["EmbSpeedCalibrated"]}" : hint;
    }

    public static Tone ConfidenceTone(string? confidence) => confidence switch
    {
        EmbeddingSpeedConfidence.Measured => Tone.Success,
        EmbeddingSpeedConfidence.Estimated => Tone.Info,
        _ => Tone.Neutral,
    };

    /// <summary>"Times for 12,345 chunks, the average of 3 indexed projects here" or the example size.</summary>
    public static string Typical(IStringLocalizer localizer, long chunks, int projects) =>
        projects > 0 ? localizer["EmbSpeedTypicalAverage", EmbeddingUi.Number(chunks), projects] : localizer["EmbSpeedTypicalExample", EmbeddingUi.Number(chunks)];

    /// <summary>The share of the fastest speed (the bar's length, 4–100 %).</summary>
    public static double Share(double? chunksPerSecond, double fastest) =>
        chunksPerSecond is > 0 && fastest > 0 ? Math.Clamp(100 * chunksPerSecond.Value / fastest, 4, 100) : 0;
}
