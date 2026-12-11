// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

public enum WarmupStepState
{
    Pending,
    Current,
    Done,
}

/// <summary>One phase in the list of <see cref="ModelWarmupMeter"/> ("Read the model file", done).</summary>
public sealed record WarmupStep(string Text, WarmupStepState State);
