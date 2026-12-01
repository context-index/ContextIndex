// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Hierarchy;

/// <summary>
/// Reconstructs the documentation hierarchy from numbered headings (e.g. <c>1.2.3</c>) and document structure.
/// Identical numbering in unrelated places is never merged blindly: parents are searched in the same document,
/// then the same directory, then the same source folder; several candidates are reported as ambiguous and
/// a missing parent is reported as such.
/// </summary>
public static class HierarchyBuilder
{
    public sealed record Result(IReadOnlyList<HierarchyNode> Roots, IReadOnlyList<HierarchyIssue> Issues, int Total);

    public static Result Build(IReadOnlyList<SectionRecord> sections, bool includeUnnumbered)
    {
        var relevant = sections.Where(s => includeUnnumbered || !string.IsNullOrEmpty(s.Numbering)).ToList();
        var nodes = relevant.ToDictionary(s => s.Id, s => new MutableNode(s));
        var issues = new List<HierarchyIssue>();
        var bySource = relevant.Where(s => s.Numbering is not null)
            .GroupBy(s => (s.SourceId, s.Numbering!))
            .ToDictionary(g => g.Key, g => g.ToList());

        // Duplicate numbering inside one document or one directory of one source.
        foreach (var group in bySource.Values.Where(g => g.Count > 1))
        {
            foreach (var dup in group.GroupBy(s => Directory(s.DocumentPath)).Where(g => g.Count() > 1))
            {
                var list = dup.ToList();
                foreach (var s in list)
                {
                    nodes[s.Id].Issues.Add("duplicate-numbering");
                }
                issues.Add(new HierarchyIssue("duplicate-numbering", list[0].Id, list[0].DocumentPath, list[0].Numbering,
                    $"Numbering {list[0].Numbering} occurs {list.Count} times in '{dup.Key}'.",
                    list.Select(s => $"{s.DocumentPath}:{s.StartLine}").ToList()));
            }
        }

        var byDocument = relevant.GroupBy(s => s.DocumentId).ToDictionary(g => g.Key, g => g.OrderBy(s => s.StartLine).ToList());
        foreach (var section in relevant)
        {
            var node = nodes[section.Id];
            if (section.Numbering is { Length: > 0 } numbering)
            {
                var parentNumbering = ParentOf(numbering);
                if (parentNumbering is null)
                {
                    // Root numbering; it may still be nested structurally under an unnumbered document title.
                    AttachStructural(node, section, byDocument, nodes, numberedOnly: !includeUnnumbered);
                    continue;
                }
                var candidates = bySource.TryGetValue((section.SourceId, parentNumbering), out var list) ? list : [];
                var sameDoc = candidates.Where(c => c.DocumentId == section.DocumentId && c.StartLine < section.StartLine).OrderByDescending(c => c.StartLine).ToList();
                if (sameDoc.Count > 0)
                {
                    Link(nodes, node, sameDoc[0], "structural");
                    continue;
                }
                var sameDir = candidates.Where(c => Directory(c.DocumentPath) == Directory(section.DocumentPath)).ToList();
                var pool = sameDir.Count > 0 ? sameDir : candidates;
                var resolution = sameDir.Count > 0 ? "same-directory" : "source";
                if (pool.Count == 1)
                {
                    Link(nodes, node, pool[0], resolution);
                }
                else if (pool.Count > 1)
                {
                    node.Issues.Add("ambiguous-parent");
                    issues.Add(new HierarchyIssue("ambiguous-parent", section.Id, section.DocumentPath, numbering,
                        $"Parent {parentNumbering} of {numbering} is ambiguous ({pool.Count} candidates).",
                        pool.Select(c => $"{c.DocumentPath}:{c.StartLine}").ToList()));
                }
                else
                {
                    node.Issues.Add("missing-parent");
                    issues.Add(new HierarchyIssue("missing-parent", section.Id, section.DocumentPath, numbering,
                        $"No section numbered {parentNumbering} exists for {numbering}.", []));
                }
            }
            else
            {
                AttachStructural(node, section, byDocument, nodes, numberedOnly: false);
            }
        }

        var roots = nodes.Values.Where(n => n.Parent is null)
            .OrderBy(n => n.Section.DocumentPath, StringComparer.Ordinal).ThenBy(n => n.Section.StartLine)
            .Select(n => n.ToNode()).ToList();
        SortChildren(roots);
        return new Result(roots, issues, relevant.Count);
    }

    private static void AttachStructural(MutableNode node, SectionRecord section, Dictionary<long, List<SectionRecord>> byDocument,
        Dictionary<long, MutableNode> nodes, bool numberedOnly)
    {
        if (!byDocument.TryGetValue(section.DocumentId, out var docSections)) return;
        var parent = docSections.LastOrDefault(s => s.StartLine < section.StartLine && s.Level < section.Level
            && (!numberedOnly || s.Numbering is not null) && nodes.ContainsKey(s.Id)
            // A numbered section is never placed below a numbered section of a different branch.
            && (section.Numbering is null || s.Numbering is null || section.Numbering.StartsWith(s.Numbering + ".", StringComparison.Ordinal)));
        if (parent is not null) Link(nodes, node, parent, "structural");
    }

    private static void Link(Dictionary<long, MutableNode> nodes, MutableNode child, SectionRecord parent, string resolution)
    {
        if (!nodes.TryGetValue(parent.Id, out var parentNode) || parentNode == child || IsAncestor(child, parentNode)) return;
        child.Parent = parentNode;
        child.Resolution = resolution;
        parentNode.Children.Add(child);
    }

    private static bool IsAncestor(MutableNode candidate, MutableNode node)
    {
        for (var current = node; current is not null; current = current.Parent)
            if (current == candidate) return true;
        return false;
    }

    private static void SortChildren(List<HierarchyNode> nodes)
    {
        foreach (var node in nodes)
        {
            node.Children.Sort((a, b) => CompareNumbering(a.Numbering, b.Numbering) is var c && c != 0 ? c
                : string.CompareOrdinal(a.Path, b.Path) is var p && p != 0 ? p : a.StartLine.CompareTo(b.StartLine));
            SortChildren(node.Children);
        }
    }

    public static int CompareNumbering(string? a, string? b)
    {
        if (a is null || b is null) return a is null ? (b is null ? 0 : 1) : -1;
        var pa = a.Split('.');
        var pb = b.Split('.');
        for (var i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            var c = int.TryParse(pa[i], out var na) && int.TryParse(pb[i], out var nb) ? na.CompareTo(nb) : string.CompareOrdinal(pa[i], pb[i]);
            if (c != 0) return c;
        }
        return pa.Length.CompareTo(pb.Length);
    }

    public static string? ParentOf(string numbering)
    {
        var idx = numbering.LastIndexOf('.');
        return idx <= 0 ? null : numbering[..idx];
    }

    private static string Directory(string path)
    {
        var idx = path.LastIndexOf('/');
        return idx < 0 ? "" : path[..idx];
    }

    private sealed class MutableNode(SectionRecord section)
    {
        public SectionRecord Section { get; } = section;
        public MutableNode? Parent { get; set; }
        public string Resolution { get; set; } = "none";
        public List<string> Issues { get; } = [];
        public List<MutableNode> Children { get; } = [];

        public HierarchyNode ToNode() => new()
        {
            SectionId = Section.Id, DocumentId = Section.DocumentId, Path = Section.DocumentPath, Numbering = Section.Numbering,
            Title = Section.Title, Level = Section.Level, StartLine = Section.StartLine, EndLine = Section.EndLine,
            ParentResolution = Resolution, Issues = Issues.Distinct().ToList(), Children = Children.Select(c => c.ToNode()).ToList(),
        };
    }
}
