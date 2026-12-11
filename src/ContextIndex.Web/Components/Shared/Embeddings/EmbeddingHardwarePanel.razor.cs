// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class EmbeddingHardwarePanel
{
    private string profileSearch = "";

    [Parameter]
    public bool ShowConsistency { get; set; } = true;

    [Parameter]
    public bool VectorSpacesOnly { get; set; }

    /// <summary>The result of a completed calibration as one text: the verdict, then the measurement. Built in code because markup
    /// inside a code block drops the whitespace between an element and the next expression, which ran the two sentences together.</summary>
    private string CalibrationResult(EmbeddingCalibration calibration)
    {
        string verdict = calibration.SelectGpu
            ? L["EmbHwCalibrationGpu", calibration.GpuSpeedup?.ToString("N1") ?? "—"]
            : L["EmbHwCalibrationCpu"];
        string detail = L["EmbHwCalibration", calibration.Device, calibration.CpuTextsPerSecond?.ToString("N1") ?? "—",
            calibration.GpuTextsPerSecond?.ToString("N1") ?? "—"];
        return $"{verdict} {detail}";
    }
}
