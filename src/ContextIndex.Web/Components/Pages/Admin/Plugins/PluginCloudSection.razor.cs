// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginCloudSection
{
    private void DiscardEmail()
    {
        this.FieldErrors.Remove("licenseEmail");
        this.licenseEmail = this.overview?.LicenseEmail;
        this.catalogAutoCheck = this.overview?.CatalogAutoCheck ?? true;
    }

    // The free-licence declaration (owner decisions 2026-12-12): shown and changed on this page, asked by the dialogs that lead to the first free
    // licence (FreeLicenseDeclarationGate) and saved before the licence is requested.
    private FreeLicenseDeclarationPanel? declarationPanel;
    private FreeLicenseDeclarationGate? freeDeclaration, installDeclaration;

    /// <summary>
    /// The fields whose validation messages the free Personal licence dialog shows; <c>use</c>: the request was refused for want of the
    /// free-licence declaration (for example when it changed in another session meanwhile).
    /// </summary>
    internal static readonly string[] FreeLicenseErrorFields = ["nonCommercial", "termsVersion", "use", "email", "pluginId", "licenseEmail", "cloud", "license"];

    private async Task DeclarationChangedAsync() => await this.LoadAsync(refresh: false);

    private async Task DeclareThenRequestFreeAsync()
    {
        if (this.freeDeclaration is { } gate && !await gate.SaveAsync()) return;
        await this.RequestFreeAsync();
        if (this.declarationPanel is { } panel) await panel.LoadAsync();
    }

    private async Task DeclareThenInstallAsync()
    {
        if (this.installItem?.FreeLicenseAvailable == true && this.installDeclaration is { } gate && !await gate.SaveAsync()) return;
        await this.InstallAsync();
        if (this.declarationPanel is { } panel) await panel.LoadAsync();
    }

}
