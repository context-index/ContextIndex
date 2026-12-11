// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using AngleSharp.Dom;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Queries the rendered DOM without bUnit's element wrappers (the wrappers are compiled against an older AngleSharp
/// than the version pinned by this solution).
/// </summary>
internal static class Dom
{
    public static IElement One<T>(IRenderedComponent<T> cut, string selector) where T : IComponent =>
        cut.Nodes.QuerySelector(selector) ?? throw new InvalidOperationException($"No element matches '{selector}'.");

    public static IReadOnlyList<IElement> All<T>(IRenderedComponent<T> cut, string selector) where T : IComponent =>
        cut.Nodes.QuerySelectorAll(selector).ToList();
}
