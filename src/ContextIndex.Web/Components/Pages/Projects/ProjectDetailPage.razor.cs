// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Projects;

public partial class ProjectDetailPage
{
    private string? folderQuery;
    private string? runQuery;
    private string? linkQuery;

    private bool MatchesFolder(ContextIndex.Core.Projects.SourceFolder folder) =>
        string.IsNullOrWhiteSpace(this.folderQuery) || folder.Name.Contains(this.folderQuery, StringComparison.OrdinalIgnoreCase)
        || folder.Path.Contains(this.folderQuery, StringComparison.OrdinalIgnoreCase);

    private void RevealIssue(string target)
    {
        this.folderQuery = null;
        this.Navigation.NavigateTo(this.Navigation.Uri.Split('#')[0] + "#" + Uri.EscapeDataString(target));
    }

    internal static readonly PageTab[] Views =
    [
        new("overview", "NavOverview", "project-structure"),
        new("sources", "Sources", "project-folders", "folder-*", "project-links"),
        new("indexing", "Indexing", "project-interval", "project-indexing-performance", "project-parse-workers", "project-embedding-sessions", "project-embedding-batch", "project-embedding-queue", "project-cpu-limit", "project-gpu-limit", "project-max-file-size"),
        new("search", "Search", "vector-spaces", "vector-*", "compositions", "composition-*", "project-embedding"),
        new("settings", "Settings", "project-name", "project-description", "project-database")
    ];
}
