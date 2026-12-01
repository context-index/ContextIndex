// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Duplicate and nested source folders within one project (a UI hint: the server validates each location against its
/// source policy; overlapping folders are not rejected there, but their files are covered by more than one folder).
/// </summary>
public static class FolderOverlap
{
    public static FolderEditor.OverlapInfo? Check(SourceFolder folder, IReadOnlyList<SourceFolder>? siblings, IStringLocalizer localizer)
    {
        if (siblings is null || folder.GitMode == GitMode.RemoteMirror || string.IsNullOrWhiteSpace(folder.Path)) return null;
        var path = Normalize(folder.Path);
        foreach (var other in siblings)
        {
            if (ReferenceEquals(other, folder) || other.Id == folder.Id || other.GitMode == GitMode.RemoteMirror || string.IsNullOrWhiteSpace(other.Path)) continue;
            var otherPath = Normalize(other.Path);
            if (string.Equals(path, otherPath, Comparison))
                return new(PathState.Duplicate, localizer["PathDuplicateHint", Label(other)]);
            if (path.StartsWith(otherPath + "/", Comparison))
                return new(PathState.Nested, localizer["PathNestedHint", Label(other), other.Path.Trim()]);
        }
        return null;
    }

    private static string Label(SourceFolder folder) => string.IsNullOrWhiteSpace(folder.Name) ? folder.Path.Trim() : folder.Name;

    private static StringComparison Comparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static string Normalize(string path) => path.Trim().Replace('\\', '/').TrimEnd('/');
}
