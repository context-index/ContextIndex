// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.Pages.Projects;

namespace ContextIndex.Web.Tests;

public sealed class ProjectDetailPageTabTests
{
    [Theory]
    [InlineData("", "overview")]
    [InlineData("?tab=settings&range=24h", "settings")]
    [InlineData("#project-folders", "sources")]
    [InlineData("", "settings", "settings")]
    public Task Opens_requested_or_remembered_panel_in_Arabic(string suffix, string expected, string? remembered = null) =>
        PageTabAssertions.CheckAsync("/projects/advanced-calculator", "projects.id", ProjectDetailPage.Views,
            suffix, expected, remembered);
}
