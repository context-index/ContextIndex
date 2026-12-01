// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Projects;

public partial class ProjectStatisticsPage
{
    private string? historyQuery;
    private bool MatchesHistory(string id, string status, string trigger) =>
        string.IsNullOrWhiteSpace(this.historyQuery) || id.Contains(this.historyQuery, StringComparison.OrdinalIgnoreCase)
        || status.Contains(this.historyQuery, StringComparison.CurrentCultureIgnoreCase)
        || trigger.Contains(this.historyQuery, StringComparison.CurrentCultureIgnoreCase);

    internal static readonly PageTab[] Views =
    [
        new("overview", "NavOverview", "project-kpis", "durations", "reindex-estimate", "embedding-info"),
        new("quality", "KnowledgeQuality", "quality-report", "file-limits"),
        new("indexing", "ProjectTabIndexingHistory", "run-history-chart", "statistics-runs"),
        new("usage", "Usage", "project-usage")
    ];
}
