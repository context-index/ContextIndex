// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Shared;

public partial class EdgeTable
{
    [Parameter]
    public bool Searchable { get; set; }

    private string? query;
}
