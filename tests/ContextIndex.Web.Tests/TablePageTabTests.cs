// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.Pages.Browse;

namespace ContextIndex.Web.Tests;

public sealed class TablePageTabTests
{
    [Theory]
    [InlineData("", "columns")]
    [InlineData("?tab=definitions&range=24h", "definitions")]
    [InlineData("#foreign-keys", "relationships")]
    [InlineData("", "definitions", "definitions")]
    public Task Opens_requested_or_remembered_panel_in_Arabic(string suffix, string expected, string? remembered = null) =>
        PageTabAssertions.CheckAsync("/explore/table", "explore.table", TablePage.Views,
            suffix, expected, remembered);
}
