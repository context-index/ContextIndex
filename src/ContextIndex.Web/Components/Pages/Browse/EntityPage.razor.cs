// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Browse;

public partial class EntityPage
{
    private string? memberQuery;
    private string? traceQuery;

    private string? definitionQuery;

    internal static readonly PageTab[] Views =
    [
        new("overview", "NavOverview", "definitions", "children"),
        new("relationships", "Relationships", "incoming", "outgoing"),
        new("trace", "Trace"),
        new("impact", "Impact"),
        new("diagram", "Diagram")
    ];
}
