// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;

namespace ContextIndex.UnitTests.Search;

/// <summary>Document kind groups of search filters and the shared name ranking of entity lookups.</summary>
public sealed class SearchSignalTests
{
    [Theory]
    [InlineData("documentation")]
    [InlineData("Documentation")]
    [InlineData(" DOCS ")]
    public void The_documentation_group_selects_every_documentation_format(string value) =>
        Assert.Equal(["markdown", "text", "html", "svg", "mermaid", "pdf", "docx", "pptx", "xlsx", "image"], DocumentKindGroups.Expand([value]));

    [Fact]
    public void Groups_and_kinds_combine_without_duplicates_and_keep_their_order()
    {
        Assert.Equal(["sql", "markdown", "text", "html", "svg", "mermaid", "pdf", "docx", "pptx", "xlsx", "image"], DocumentKindGroups.Expand(["SQL", "documentation", "markdown", null, ""]));
        Assert.Equal(["pdf", "docx", "pptx", "xlsx", "image"], DocumentKindGroups.Expand(["attachments"]));
        Assert.Equal(["csharp"], DocumentKindGroups.Expand(["CSharp"]));
        Assert.Empty(DocumentKindGroups.Expand(null));
        Assert.True(DocumentKindGroups.IsGroup("Code"));
        Assert.False(DocumentKindGroups.IsGroup("markdown"));
    }

    [Fact]
    public void The_code_group_holds_programming_languages_but_not_sql_documentation_or_configuration()
    {
        var code = DocumentKindGroups.Expand(["code"]);
        Assert.Contains("csharp", code);
        Assert.Contains("typescript", code);
        Assert.Contains("cpp", code);
        Assert.DoesNotContain("sql", code);
        Assert.DoesNotContain("markdown", code);
        Assert.DoesNotContain("yaml", code);
        Assert.Equal(["sql"], DocumentKindGroups.Expand(["schema"]));
        Assert.Contains("msbuild", DocumentKindGroups.Expand(["configuration"]));
        Assert.Equal(DocumentKindGroups.Expand(["configuration"]), DocumentKindGroups.Expand(["config"]));
    }

    [Theory]
    [InlineData("Dictionary", "dictionary", 0)]
    [InlineData("DictionaryEntry", "Dictionary", 1)]
    [InlineData("ConcurrentDictionary", "dictionary", 2)]
    [InlineData("Add", "dictionary", 3)]
    public void Names_match_exactly_by_prefix_by_substring_or_only_by_key(string name, string term, int tier) =>
        Assert.Equal(tier, EntityNameRanking.MatchTier(name, term));

    [Theory]
    [InlineData("class", 0)]
    [InlineData("struct", 0)]
    [InlineData("table", 0)]
    [InlineData("endpoint", 0)]
    [InlineData("method", 1)]
    [InlineData("constructor", 1)]
    [InlineData("field", 1)]
    [InlineData("column", 1)]
    [InlineData("plugin_kind", 1)]
    [InlineData("section", 2)]
    [InlineData("document", 2)]
    public void Definitions_rank_before_members_and_documentation_structure_last(string kind, int tier) =>
        Assert.Equal(tier, EntityNameRanking.KindTier(kind));

    [Fact]
    public void The_sql_kind_tier_lists_the_same_kinds()
    {
        var sql = EntityNameRanking.KindTierSql("e.kind");
        Assert.StartsWith("CASE WHEN e.kind IN ('application'", sql, StringComparison.Ordinal);
        foreach (var kind in EntityNameRanking.DefinitionKinds.Concat(EntityNameRanking.ProseKinds))
            Assert.Contains("'" + kind + "'", sql, StringComparison.Ordinal);
    }
}
