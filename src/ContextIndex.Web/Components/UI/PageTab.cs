// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>A page view and the section anchors that previously linked to its contents.</summary>
public sealed record PageTab(string Key, string LabelKey, params string[] Anchors)
{
    public string? Icon { get; init; }
    public int? Count { get; init; }

    public bool ContainsAnchor(string anchor) => anchor == this.Key || this.Anchors.Any(pattern =>
        pattern.EndsWith('*') ? anchor.StartsWith(pattern[..^1], StringComparison.Ordinal) : anchor == pattern);
}
