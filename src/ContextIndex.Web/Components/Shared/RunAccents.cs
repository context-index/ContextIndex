// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// The accent colours of the running indexing cards (the chart palette, --ci-chart-1 to --ci-chart-4, in both themes): each project keeps its
/// colour from a stable hash of its id while it runs; when two running projects would share a colour, the later one (in id order) takes the
/// next free one, so up to <see cref="Count"/> runs side by side always differ. The colour is never the only cue: the card also names its
/// project.
/// </summary>
public static class RunAccents
{
    /// <summary>Accent colours available (ci-run-accent-0 to ci-run-accent-3).</summary>
    public const int Count = 4;

    /// <summary>The accent of every project in <paramref name="projectIds"/> (the projects running now).</summary>
    public static IReadOnlyDictionary<string, int> Assign(IEnumerable<string> projectIds)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var taken = new int[Count];
        foreach (var id in projectIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var preferred = Of(id);
            var chosen = preferred;
            // The least used colour, starting at the preferred one: unique while there are at most Count runs.
            for (var step = 0; step < Count; step++)
            {
                var candidate = (preferred + step) % Count;
                if (taken[candidate] < taken[chosen]) chosen = candidate;
            }
            taken[chosen]++;
            result[id] = chosen;
        }
        return result;
    }

    /// <summary>The preferred accent of a project: a stable hash of its id (FNV-1a, the same in every process).</summary>
    public static int Of(string projectId)
    {
        var hash = 2166136261u;
        foreach (var c in projectId)
        {
            hash ^= c;
            hash *= 16777619u;
        }
        return (int)(hash % Count);
    }
}
