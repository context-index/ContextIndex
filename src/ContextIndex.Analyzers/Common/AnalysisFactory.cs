// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Common;

/// <summary>Helpers shared by built-in analyzers.</summary>
/// <remarks>
/// Analyzers only set <c>ContainerKey</c> on child entities. The indexing pipeline adds the document entity and the
/// <c>contains</c> relations (document → top-level entity, container → child) centrally, so analyzers must not emit them.
/// </remarks>
public static class AnalysisFactory
{
    public static IReadOnlyDictionary<string, string>? Props(params (string Key, string? Value)[] values)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (!string.IsNullOrWhiteSpace(value)) dict[key] = value;
        }
        return dict.Count == 0 ? null : dict;
    }
}
