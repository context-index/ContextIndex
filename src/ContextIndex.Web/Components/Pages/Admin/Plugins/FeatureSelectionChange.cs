// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public sealed record FeatureSelectionChange(ExtensionPointInfo Point, IReadOnlyList<string> Before, IReadOnlyList<string> After)
{
    /// <summary>The change that switches the contribution <paramref name="key"/> of <paramref name="point"/> on or off.</summary>
    public static FeatureSelectionChange For(ExtensionPointInfo point, string key, bool enabled) => new(point, point.Selected,
        enabled ? point.Cardinality == "single" ? [key] : point.Selected.Union([key]).ToArray() : point.Selected.Except([key]).ToArray());
}
