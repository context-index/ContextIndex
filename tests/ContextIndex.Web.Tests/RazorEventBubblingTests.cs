// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Blazor does not bubble the <c>change</c> event in the browser (bUnit does): an <c>@onchange</c> on an element around form controls
/// never runs, so a settings page that relies on it shows no save bar. The control reports its change itself (<c>ValueChanged</c>).
/// </summary>
public sealed partial class RazorEventBubblingTests
{
    [GeneratedRegex(@"<(div|section|article|fieldset|form|table|thead|tbody|tr|td|ul|ol|li|span|dl|main)\b[^<>]*\s@onchange\s*=")]
    private static partial Regex ContainerChangeHandler();

    [Fact]
    public void No_component_listens_for_change_on_an_element_around_its_controls()
    {
        var root = Path.Combine(TestHost.RepositoryRoot(), "src");
        var found = Directory.EnumerateFiles(root, "*.razor", SearchOption.AllDirectories)
            .Where(file => ContainerChangeHandler().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(root, file)).ToList();
        Assert.True(found.Count == 0, "@onchange on a container element never runs in the browser: " + string.Join(", ", found));
    }
}
