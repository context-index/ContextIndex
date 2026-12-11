// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Hierarchy;

namespace ContextIndex.IntegrationTests.Modules;

public sealed class HierarchyBuilderTests
{
    private static readonly Guid SourceA = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid SourceB = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static long nextId = 1;

    private static SectionRecord S(long document, string path, string? numbering, string title, int level, int line, Guid? source = null) =>
        new(Interlocked.Increment(ref nextId), document, "p", source ?? SourceA, path, title, numbering, title, level, line, line + 5);

    private static IEnumerable<HierarchyNode> Flatten(IEnumerable<HierarchyNode> nodes) => nodes.SelectMany(n => Flatten(n.Children).Prepend(n));

    [Fact]
    public void Children_attach_structurally_in_the_same_document_then_by_directory()
    {
        var chapter = S(1, "docs/1 Intro.md", "1", "Intro", 1, 1);
        var sub = S(1, "docs/1 Intro.md", "1.1", "Scope", 2, 10);
        var other = S(2, "docs/1.2 Goals.md", "1.2", "Goals", 1, 1);
        var result = HierarchyBuilder.Build([chapter, sub, other], includeUnnumbered: false);

        var root = Assert.Single(result.Roots);
        Assert.Equal("1", root.Numbering);
        Assert.Equal(["1.1", "1.2"], root.Children.Select(c => c.Numbering));
        Assert.Equal("structural", root.Children[0].ParentResolution);
        Assert.Equal("same-directory", root.Children[1].ParentResolution);
        Assert.Empty(result.Issues);
        Assert.Equal(3, result.Total);
    }

    [Fact]
    public void Missing_parents_are_reported_and_the_child_stays_a_root()
    {
        var result = HierarchyBuilder.Build([S(1, "docs/a.md", "2.3.1", "Deep", 1, 1)], includeUnnumbered: false);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("missing-parent", issue.Type);
        Assert.Equal("2.3.1", issue.Numbering);
        var node = Assert.Single(result.Roots);
        Assert.Contains("missing-parent", node.Issues);
        Assert.Equal("none", node.ParentResolution);
    }

    [Fact]
    public void Several_candidate_parents_in_other_directories_are_ambiguous_not_merged()
    {
        var parentA = S(1, "team-a/1 Overview.md", "1", "Overview A", 1, 1);
        var parentB = S(2, "team-b/1 Overview.md", "1", "Overview B", 1, 1);
        var child = S(3, "shared/1.4 Details.md", "1.4", "Details", 1, 1);
        var result = HierarchyBuilder.Build([parentA, parentB, child], includeUnnumbered: false);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("ambiguous-parent", issue.Type);
        Assert.Equal(["team-a/1 Overview.md:1", "team-b/1 Overview.md:1"], issue.Candidates.Order(StringComparer.Ordinal));
        Assert.Equal(3, result.Roots.Count);
        Assert.Contains("ambiguous-parent", result.Roots.Single(r => r.Numbering == "1.4").Issues);
    }

    [Fact]
    public void Duplicate_numbering_in_one_directory_is_reported()
    {
        var first = S(1, "docs/a.md", "3", "Three", 1, 1);
        var second = S(2, "docs/b.md", "3", "Also three", 1, 1);
        var result = HierarchyBuilder.Build([first, second], includeUnnumbered: false);
        var issue = Assert.Single(result.Issues, i => i.Type == "duplicate-numbering");
        Assert.Equal(2, issue.Candidates.Count);
        Assert.All(result.Roots, r => Assert.Contains("duplicate-numbering", r.Issues));
    }

    [Fact]
    public void Identical_prefixes_in_different_documents_and_sources_are_not_merged()
    {
        // Each document has its own "1" and "1.1": every 1.1 attaches to the "1" of its own document.
        var a1 = S(1, "x/a.md", "1", "A", 1, 1);
        var a11 = S(1, "x/a.md", "1.1", "A.1", 2, 10);
        var b1 = S(2, "x/b.md", "1", "B", 1, 1);
        var b11 = S(2, "x/b.md", "1.1", "B.1", 2, 10);
        // A different source folder with the same numbering never links across sources.
        var c11 = S(3, "y/c.md", "1.1", "C.1", 1, 1, SourceB);
        var result = HierarchyBuilder.Build([a1, a11, b1, b11, c11], includeUnnumbered: false);

        var a = result.Roots.Single(r => r.Title == "A");
        var b = result.Roots.Single(r => r.Title == "B");
        Assert.Equal("A.1", Assert.Single(a.Children).Title);
        Assert.Equal("B.1", Assert.Single(b.Children).Title);
        var orphan = result.Roots.Single(r => r.Title == "C.1");
        Assert.Contains("missing-parent", orphan.Issues);
        Assert.Contains(result.Issues, i => i.Type == "duplicate-numbering"); // "1" twice in directory x is still reported
    }

    [Fact]
    public void Unnumbered_headings_are_only_included_on_request_and_nest_structurally()
    {
        var title = S(1, "docs/a.md", null, "Handbook", 1, 1);
        var numbered = S(1, "docs/a.md", "1", "Start", 2, 5);
        var note = S(1, "docs/a.md", null, "Note", 3, 8);
        Assert.Equal(["1"], Flatten(HierarchyBuilder.Build([title, numbered, note], false).Roots).Select(n => n.Numbering));

        var all = HierarchyBuilder.Build([title, numbered, note], includeUnnumbered: true);
        var root = Assert.Single(all.Roots);
        Assert.Equal("Handbook", root.Title);
        Assert.Equal("Note", Assert.Single(Assert.Single(root.Children).Children).Title);
    }

    [Fact]
    public void Children_are_sorted_numerically()
    {
        var parent = S(1, "d/a.md", "1", "P", 1, 1);
        var ten = S(1, "d/a.md", "1.10", "Ten", 2, 30);
        var two = S(1, "d/a.md", "1.2", "Two", 2, 20);
        var nine = S(1, "d/a.md", "1.9", "Nine", 2, 25);
        var root = Assert.Single(HierarchyBuilder.Build([parent, ten, two, nine], false).Roots);
        Assert.Equal(["1.2", "1.9", "1.10"], root.Children.Select(c => c.Numbering));
    }

    [Theory]
    [InlineData("1.2", "1.10", -1)]
    [InlineData("2", "1.9", 1)]
    [InlineData("1.2", "1.2.1", -1)]
    [InlineData("A.1", "A.1", 0)]
    [InlineData(null, "1", 1)]
    [InlineData(null, null, 0)]
    public void Numbering_comparison_is_numeric_per_segment(string? a, string? b, int expected) =>
        Assert.Equal(expected, Math.Sign(HierarchyBuilder.CompareNumbering(a, b)));

    [Theory]
    [InlineData("1.2.3", "1.2")]
    [InlineData("1", null)]
    [InlineData("10.4", "10")]
    public void Parent_numbering(string numbering, string? parent) => Assert.Equal(parent, HierarchyBuilder.ParentOf(numbering));
}
