// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.AspNetCore.Components;
using ContextIndex.Modules.Knowledge;

namespace ContextIndex.Web.Components.Shared;

public partial class RelationshipTable
{
    [Parameter]
    public bool Searchable { get; set; }

    private string? query;

    private IReadOnlyList<RelationshipItem> Filtered => !this.Searchable || this.Items.Count <= 10 || string.IsNullOrWhiteSpace(this.query)
        ? this.Items : this.Items.Where(r => r.Kind.Contains(this.query, StringComparison.OrdinalIgnoreCase)
            || r.OtherKey.Contains(this.query, StringComparison.OrdinalIgnoreCase)
            || r.OtherName?.Contains(this.query, StringComparison.CurrentCultureIgnoreCase) == true).ToList();
}
