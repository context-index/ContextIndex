// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// Per-circuit shell state: the breadcrumb leaf a page sets for its current item (project, document, entity) and the
/// project shown in the project switcher. Cleared on navigation by the shell.
/// </summary>
public sealed class ShellState(NavigationManager navigation)
{
    private string? leafPath;
    private string? leaf;
    private IReadOnlyList<Crumb> trail = [];

    /// <summary>Breadcrumb leaf of the current page (null when the page did not set one).</summary>
    public string? Leaf => leafPath == CurrentPath ? leaf : null;
    /// <summary>Trail between the section and the leaf.</summary>
    public IReadOnlyList<Crumb> Trail => leafPath == CurrentPath ? trail : [];
    public string? CurrentProjectId { get; private set; }
    public string? CurrentProjectName { get; private set; }

    public event Action? Changed;

    /// <summary>Sets the breadcrumb of the current page (call from OnParametersSet / after loading).</summary>
    public void SetCrumbs(string? leaf, params Crumb[] trail)
    {
        var path = CurrentPath;
        if (leafPath == path && this.leaf == leaf && this.trail.SequenceEqual(trail)) return;
        leafPath = path;
        this.leaf = leaf;
        this.trail = trail;
        Changed?.Invoke();
    }

    private string CurrentPath => navigation.ToBaseRelativePath(navigation.Uri).Split('?', '#')[0];

    public void SetProject(string? id, string? name)
    {
        if (CurrentProjectId == id && CurrentProjectName == name) return;
        CurrentProjectId = id;
        CurrentProjectName = name;
        Changed?.Invoke();
    }
}
