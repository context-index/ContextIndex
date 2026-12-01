// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Media.Analysis;

/// <summary>
/// The stable UI ids of the feature catalog (AGENTS.md, "Stable UI ids"; the web app's <c>UiCatalog</c>): <c>data-ui-id</c> carries the
/// catalog id, <c>data-ui-key</c> the key of a repeated item. A page's id is its route without parameters, segments joined by dots;
/// the root route is <c>home</c>. Sections and elements nest below it.
/// </summary>
public static class UiIdConvention
{
    public const string IdAttribute = "data-ui-id";
    public const string KeyAttribute = "data-ui-key";

    /// <summary>
    /// The page id of a route: segments joined by dots, a parameter as its name in kebab case without constraint
    /// (<c>/indexing/runs/{runId:long}</c> → <c>indexing.runs.run-id</c>); the root is <c>home</c>.
    /// </summary>
    public static string PageId(string route)
    {
        var segments = route.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Segment).ToArray();
        return segments.Length == 0 ? "home" : string.Join('.', segments);
    }

    private static string Segment(string segment)
    {
        if (!segment.StartsWith('{')) return segment.ToLowerInvariant();
        var name = segment.Trim('{', '}', '*').Split(':', '=')[0].TrimEnd('?');
        return System.Text.RegularExpressions.Regex.Replace(name, "([a-z0-9])([A-Z])", "$1-$2").ToLowerInvariant();
    }

    /// <summary>Whether a catalog id lies on or below a page (<c>admin.ai-models.loaded-card</c> is below <c>admin.ai-models</c>).</summary>
    public static bool IsUnder(string id, string page) => id == page || id.StartsWith(page + ".", StringComparison.Ordinal);
}
