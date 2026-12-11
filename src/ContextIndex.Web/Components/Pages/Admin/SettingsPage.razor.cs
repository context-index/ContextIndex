// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Web.Components.UI;
namespace ContextIndex.Web.Components.Pages.Admin;

public partial class SettingsPage
{
    private string? savedDraft;
    private string Draft => JsonSerializer.Serialize(new { this.settings, this.documentationExtensions, this.codeExtensions, this.excludePatterns, this.skipFolders });
    private bool IsDirty => this.settings is not null && this.savedDraft != this.Draft;

    internal static readonly PageTab[] Views =
    [
        new("general", "General"),
        new("indexing-search", "SettingsTabIndexingSearch"),
        new("privacy-retention", "PrivacyRetention"),
        new("code-extensions", "SettingsTabCodeExtensions"),
    ];

}
