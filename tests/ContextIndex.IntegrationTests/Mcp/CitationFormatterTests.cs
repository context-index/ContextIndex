// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Mcp;
using ContextIndex.Modules.Knowledge;

namespace ContextIndex.IntegrationTests.Mcp;

#pragma warning disable MCP9005 // Exercise legacy root URIs independent of the host OS.
public sealed class CitationFormatterTests
{
    [Theory]
    [InlineData("file:///C:/Work%20space", "file:///C:/Work%20space/src/R%C3%A9sum%C3%A9%20%23.cs")]
    [InlineData("file://server/share/work", "file://server/share/work/src/R%C3%A9sum%C3%A9%20%23.cs")]
    [InlineData("file:///", "file:///src/R%C3%A9sum%C3%A9%20%23.cs")]
    public void File_uri_escapes_each_segment(string root, string expected)
    {
        var link = CitationRoots.FileUri(new Uri(root), "src/Résumé #.cs");
        Assert.Equal(expected, link);
        Assert.Equal($"[src/Résumé #.cs:42]({expected}#L42)", CitationFormatter.Markdown("src/Résumé #.cs", 42, link + "#L42"));
    }

    [Fact]
    public void Remote_identity_normalizes_https_ssh_and_scp()
    {
        var remote = IndexedRepository.Origin("https://example.org/Org/App.git");
        Assert.NotNull(remote);
        Assert.Equal(remote, IndexedRepository.Origin("git@example.org:org/app"));
        Assert.Equal(remote, IndexedRepository.Origin("ssh://git@EXAMPLE.org/org/App.git"));
        Assert.NotEqual(remote, IndexedRepository.Origin("https://example.net/org/app.git"));
    }

    [Fact]
    public void Ambiguous_folder_names_do_not_emit_a_link()
    {
        var folder = new SourceFolder { Path = "/indexed/app" };
        Assert.Null(CitationRoots.Match([new() { Uri = "file:///one/app" }, new() { Uri = "file:///two/app" }], folder, "Code.cs", false));
    }

    [Fact]
    public void Remote_identity_maps_a_renamed_clone_and_preserves_the_source_subdirectory()
    {
        var folder = new SourceFolder { Path = "/index/repository/lib" };
        var repo = new IndexedRepository { Name = "repository", Prefix = "lib", OriginKey = IndexedRepository.Origin("https://example.org/team/app.git") };
        var match = CitationRoots.Match([new() { Uri = "file:///client/renamed", Meta = new System.Text.Json.Nodes.JsonObject
            { ["contextindex/gitRemote"] = "git@example.org:team/app" } }], folder, "Code.cs", false, repo);
        Assert.Equal("lib/Code.cs", match?.Relative);
        Assert.Null(CitationRoots.Match([new() { Uri = "file:///client/repository", Meta = new System.Text.Json.Nodes.JsonObject
            { ["contextindex/gitRemote"] = "https://example.org/other/app" } }], folder, "Code.cs", false, repo));
    }

    [Fact]
    public async Task Checkout_checks_only_cited_lines_and_removes_deleted_links()
    {
        var directory = Directory.CreateTempSubdirectory("ci-citation-");
        var root = new Uri(directory.FullName);
        var ct = TestContext.Current.CancellationToken;
        var cite = new SourceCitation { Id = "P1", ProjectId = "app", DocumentId = 1, Source = "src", Path = "file.txt",
            StartLine = 2, EndLine = 2, Commit = new string('a', 40) };
        Task<string> Indexed() => Task.FromResult("indexed text");
        Task<(string? Uri, string State)> Inspect() => CitationCheckout.InspectAsync(root, cite.Path, cite, Indexed, ct);
        try
        {
            Assert.Equal((null, "deletedLocally"), await Inspect());
            var path = Path.Combine(directory.FullName, cite.Path);
            await File.WriteAllTextAsync(path, "new first line\nindexed text", ct);
            Assert.Equal("unverified", (await Inspect()).State);
            Directory.CreateDirectory(Path.Combine(directory.FullName, ".git"));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, ".git", "HEAD"), new string('b', 40), ct);
            Assert.Equal("current", (await Inspect()).State);
            await File.WriteAllTextAsync(path, "first line\nchanged text", ct);
            Assert.Equal("changedSinceIndexing", (await Inspect()).State);
        }
        finally { directory.Delete(true); }
    }
}
