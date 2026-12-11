// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Mcp;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Account;

public partial class CitationLinkSettings
{
    [Parameter]
    public string? Value { get; set; }

    [Parameter, EditorRequired]
    public Func<string, Task<bool>> Persist { get; set; } = default!;

    private string? saved;
    private string draft = CitationLinkPreferences.Both;
    private bool busy;

    protected override void OnParametersSet()
    {
        if (this.Value != this.saved)
        {
            this.saved = this.Value;
            this.Discard();
        }
    }

    private void Discard() => this.draft = this.saved ?? CitationLinkPreferences.Both;

    private async Task SaveAsync()
    {
        this.busy = true;
        try
        {
            if (await this.Persist(this.draft)) this.saved = this.draft;
        }
        finally { this.busy = false; }
    }
}
