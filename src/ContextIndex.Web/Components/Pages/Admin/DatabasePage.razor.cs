// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class DatabasePage
{
    private (DatabaseProvider Provider, string Source, string? DatabaseName)? selected;

    private bool DraftChanged => this.selected.HasValue &&
        (this.selected.Value != (this.provider, this.source, this.databaseName) || !string.IsNullOrEmpty(this.connectionString));

    private void RememberSelection() => this.selected = (this.provider, this.source, this.databaseName);

    private void DiscardDraft()
    {
        if (this.selected is not { } original) return;
        (this.provider, this.source, this.databaseName) = original;
        this.connectionString = null;
        this.showConnectionString = false;
        this.refusal = null;
        this.testResult = null;
    }
}
