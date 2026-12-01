// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginCatalogSection
{
    private bool IsDirty => this.catalog is { } saved && (this.enabled != saved.Enabled || this.url != saved.Url);

    private void Discard()
    {
        this.FieldErrors.Clear();
        this.enabled = this.catalog?.Enabled ?? false;
        this.url = this.catalog?.Url;
    }

}
