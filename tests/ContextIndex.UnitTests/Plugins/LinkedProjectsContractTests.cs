// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>Plugin API 1.8: what a context the host did not fill offers, so that plugins written before 1.8 and hosts without it keep working.</summary>
public sealed class LinkedProjectsContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_context_the_host_did_not_fill_has_no_links_and_answers_not_linked_for_every_project()
    {
        var context = new AnalysisContext { ProjectId = "p", SourceName = "s", SourceKind = SourceKind.Code, DocumentKey = "document:s/a.txt" };
        Assert.Same(NoLinkedProjects.Instance, context.LinkedProjects);
        Assert.Empty(context.LinkedProjects.Links);
        var answer = await context.LinkedProjects.LookupKeysAsync("upstream", ["type:x"], Ct);
        Assert.False(answer.Linked);
        Assert.Equal("upstream", answer.ProjectId);
        Assert.Empty(answer.Keys);

        var corpus = new CorpusContext { ProjectId = "p", SourceName = "s", SourceKind = SourceKind.Code, DocumentKeyFor = path => path };
        Assert.Same(NoLinkedProjects.Instance, corpus.LinkedProjects);
        Assert.Equal(LinkedProjectKeys.NotLinked("x"), await corpus.LinkedProjects.LookupKeysAsync("x", [], Ct));
    }

    [Fact]
    public void Derived_analysis_contexts_keep_the_linked_projects_of_the_host()
    {
        var linked = new Fixed([new PluginProjectLink("upstream", PluginProjectLinkKind.DependsOn, PluginProjectLinkDirection.Outgoing)]);
        var context = new AnalysisContext { ProjectId = "p", SourceName = "s", SourceKind = SourceKind.Code, DocumentKey = "document:s/a.txt", LinkedProjects = linked };
        Assert.Same(linked, context.WithCertainty(Certainty.Documented).LinkedProjects);
    }

    [Fact]
    public async Task A_request_without_a_host_reader_returns_no_links_and_the_callers_token_reaches_the_reader()
    {
        var empty = new UiRequest("page", "admin", true, "en", false, "p", new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>());
        Assert.Empty(await empty.GetProjectLinksAsync(Ct));
        var request = empty with
        {
            ReadLinks = cancellationToken => Task.FromCanceled<IReadOnlyList<PluginProjectLink>>(cancellationToken),
        };
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.GetProjectLinksAsync(cancellation.Token));
        Assert.Equal(cancellation.Token, cancelled.CancellationToken);
    }

    private sealed class Fixed(IReadOnlyList<PluginProjectLink> links) : ILinkedProjects
    {
        public IReadOnlyList<PluginProjectLink> Links => links;

        public Task<LinkedProjectKeys> LookupKeysAsync(string linkedProjectId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default) =>
            Task.FromResult(LinkedProjectKeys.NotLinked(linkedProjectId));
    }
}
