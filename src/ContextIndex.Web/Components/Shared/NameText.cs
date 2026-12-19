// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics.CodeAnalysis;

namespace ContextIndex.Web.Components.Shared;

/// <summary>What a page shows for an item that may have no name of its own.</summary>
public static class NameText
{
    /// <summary><paramref name="name"/>, or <paramref name="fallback"/> (an id, a second name) when there is none.</summary>
    [return: NotNullIfNotNull(nameof(name))]
    [return: NotNullIfNotNull(nameof(fallback))]
    public static string? Or(string? name, string? fallback) => name ?? fallback;
}
