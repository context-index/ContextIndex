// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

public partial class RepositoryLink
{
    [Inject]
    private FeatureUsageCounters Usage { get; set; } = default!;

    [Parameter, EditorRequired]
    public string UsageKey { get; set; } = default!;

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    private void CountOpen() => this.Usage.Count(FeatureUsageKeys.Feature, this.UsageKey);
}
