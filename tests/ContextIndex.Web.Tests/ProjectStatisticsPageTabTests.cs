// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.Pages.Projects;

namespace ContextIndex.Web.Tests;

public sealed class ProjectStatisticsPageTabTests
{
    [Theory]
    [InlineData("", "overview")]
    [InlineData("?tab=usage&range=24h", "usage")]
    [InlineData("#quality-report", "quality")]
    [InlineData("", "usage", "usage")]
    public Task Opens_requested_or_remembered_panel_in_Arabic(string suffix, string expected, string? remembered = null) =>
        PageTabAssertions.CheckAsync("/projects/advanced-calculator/statistics", "projects.id.statistics", ProjectStatisticsPage.Views,
            suffix, expected, remembered);
}
