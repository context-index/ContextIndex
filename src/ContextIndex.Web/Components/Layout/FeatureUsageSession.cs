// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Layout;

/// <summary>Per circuit (scoped): whether the session's theme and UI language were counted for the feature usage already.</summary>
public sealed class FeatureUsageSession
{
    public bool Counted { get; set; }
}
