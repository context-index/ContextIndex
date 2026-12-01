// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Hierarchy;

public sealed class HierarchyService(IKnowledgeIndexReader reader, ProjectScopeService projectScope)
{
    public async Task<HierarchyResponse> GetAsync(AccessScope scope, HierarchyRequest request, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, [request.ProjectId], false, cancellationToken);
        var projectId = projects[0];
        var sections = await reader.GetSectionsAsync(projectId, request.DocumentId, cancellationToken);
        if (request.DocumentId is not null && sections.Count == 0)
        {
            var document = await reader.GetDocumentAsync(request.DocumentId.Value, false, cancellationToken);
            if (document is null || document.ProjectId != projectId) throw new NotFoundException("The document was not found in this project.");
        }
        var includeUnnumbered = request.IncludeUnnumbered || request.DocumentId is not null;
        var built = HierarchyBuilder.Build(sections, includeUnnumbered);
        IReadOnlyList<HierarchyNode> roots = built.Roots;
        if (!string.IsNullOrWhiteSpace(request.NumberingPrefix))
        {
            var prefix = request.NumberingPrefix.Trim().TrimEnd('.');
            roots = FindSubtrees(built.Roots, prefix).ToList();
        }
        var maxNodes = Math.Clamp(request.MaxNodes, 1, 5000);
        var maxDepth = Math.Clamp(request.MaxDepth, 1, 20);
        var budget = maxNodes;
        var limited = Limit(roots, 1, maxDepth, ref budget, out var truncated);
        return new HierarchyResponse
        {
            ProjectId = projectId, Roots = limited, Issues = built.Issues.Take(200).ToList(), TotalSections = built.Total,
            ReturnedNodes = maxNodes - budget, Truncated = truncated || built.Issues.Count > 200,
        };
    }

    private static IEnumerable<HierarchyNode> FindSubtrees(IEnumerable<HierarchyNode> nodes, string prefix)
    {
        foreach (var node in nodes)
        {
            if (node.Numbering == prefix) { yield return node; continue; }
            foreach (var match in FindSubtrees(node.Children, prefix)) yield return match;
        }
    }

    private static List<HierarchyNode> Limit(IReadOnlyList<HierarchyNode> nodes, int depth, int maxDepth, ref int budget, out bool truncated)
    {
        truncated = false;
        var result = new List<HierarchyNode>();
        foreach (var node in nodes)
        {
            if (budget <= 0) { truncated = true; break; }
            budget--;
            List<HierarchyNode> children = [];
            if (depth < maxDepth)
            {
                children = Limit(node.Children, depth + 1, maxDepth, ref budget, out var childTruncated);
                truncated |= childTruncated;
            }
            else if (node.Children.Count > 0) truncated = true;
            result.Add(node with { Children = children });
        }
        return result;
    }
}
