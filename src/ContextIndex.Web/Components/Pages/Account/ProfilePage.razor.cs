// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Mcp;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Pages.Account;

public partial class ProfilePage
{
    private string? savedCitationStyle;
    private async Task LoadCitationStyleAsync() =>
        this.savedCitationStyle = await this.QueryAsync((services, scope, ct) =>
            services.GetRequiredService<CitationLinkPreferences>().GetAsync(scope, ct));

    private async Task<bool> SaveCitationStyleAsync(string value)
    {
        if (!await this.TryAsync(() => this.ExecuteAsync((services, scope, ct) =>
            services.GetRequiredService<CitationLinkPreferences>().SetAsync(scope, value, ct)))) return false;
        this.savedCitationStyle = value;
        return true;
    }
}
