// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// A Documentation source folder nested inside a Code source folder's tree (e.g. <c>project-root/docs/</c> under a Code root
/// <c>project-root/</c>): the Documentation folder's files must be indexed once, by it, not a second time by the outer Code scan.
/// </summary>
public sealed class NestedSourceFolderKindTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Indexes_a_nested_documentation_folder_once_and_keeps_code_and_documentation_search_apart()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var root = Path.Combine(env.Root, "sources", "nested");
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        File.WriteAllText(Path.Combine(root, "src", "calculator.cs"),
            "namespace Demo;\npublic static class Calculator { public static int AddNumbersZqx() => 42; }\n");
        File.WriteAllText(Path.Combine(root, "docs", "guide.md"), "# Guide\nThe PurpleFalconGuide explains usage.\n");

        await env.CreateProjectAsync("nested",
            ("code", root, SourceKind.Code),
            ("docs", Path.Combine(root, "docs"), SourceKind.Documentation));

        var run = await env.IndexAsync("nested");
        Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + " " + run.Error);

        var documents = await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexReader>()
            .ListDocumentsAsync(new DocumentListQuery { ProjectIds = ["nested"], Limit = 1000 }, Ct));

        // The nested file is indexed once, by the Documentation folder: not a second time (as "docs/guide.md") by the outer Code folder.
        Assert.Equal(2, documents.Count);
        Assert.Single(documents, d => d.SourceName == "docs" && d.Path == "guide.md");
        Assert.Single(documents, d => d.SourceName == "code" && d.Path == "src/calculator.cs");
        Assert.DoesNotContain(documents, d => d.SourceName == "code" && d.Path == "docs/guide.md");

        // A code-kind search does not surface the documentation folder's content, and vice versa.
        var docSearch = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "PurpleFalconGuide", Mode = SearchModes.Keyword }, Ct));
        Assert.Single(docSearch.Results, r => r.Source == "docs" && r.Path == "guide.md");

        var docSearchAsCode = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "PurpleFalconGuide", Mode = SearchModes.Keyword, DocumentKinds = ["code"] }, Ct));
        Assert.Empty(docSearchAsCode.Results);

        var codeSearch = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "AddNumbersZqx", Mode = SearchModes.Keyword }, Ct));
        Assert.Single(codeSearch.Results, r => r.Source == "code" && r.Path == "src/calculator.cs");

        var codeSearchAsDocs = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "AddNumbersZqx", Mode = SearchModes.Keyword, DocumentKinds = ["documentation"] }, Ct));
        Assert.Empty(codeSearchAsDocs.Results);
    }
}
