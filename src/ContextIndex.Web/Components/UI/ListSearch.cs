// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

internal static class ListSearch
{
    /// <summary>Lists longer than this get a search box (shorter lists are shown whole).</summary>
    internal const int Threshold = 10;

    /// <summary>Whether a list of <paramref name="count"/> items offers a search box.</summary>
    internal static bool Searchable(int count) => count > Threshold;

    internal static bool Matches(string? query, params ReadOnlySpan<string?> fields)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (var field in fields)
            if (field?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true) return true;
        return false;
    }
}
