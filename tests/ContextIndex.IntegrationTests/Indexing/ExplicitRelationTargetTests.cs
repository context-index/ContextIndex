// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Mcp;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Linking;
using ContextIndex.Modules.Knowledge.Explorer;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Indexing.ExplicitRelationCorpusAnalyzer;

namespace ContextIndex.IntegrationTests.Indexing;

public sealed class ExplicitRelationTargetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void An_exact_key_resolves_in_the_requested_project_and_never_falls_back()
    {
        var resolver = new EntityResolver(
        [
            new EntityCatalogItem(1, SourceProject, 1, SharedKey, EntityKinds.Class, "PortVersion"),
            new EntityCatalogItem(2, TargetProject, 2, SharedKey, EntityKinds.Class, "UpstreamVersion"),
            new EntityCatalogItem(3, SourceProject, 1, LocalOnlyKey, EntityKinds.Class, "LocalOnly"),
        ], SourceProject);
        Assert.Equal((SharedKey, SourceProject, Resolutions.Exact), resolver.Resolve(SharedKey));
        Assert.Equal((SharedKey, TargetProject, Resolutions.Exact), resolver.Resolve(SharedKey, TargetProject));
        Assert.Equal((null, null, Resolutions.Unresolved), resolver.Resolve(LocalOnlyKey, TargetProject));
        Assert.Equal((null, null, Resolutions.Unresolved), resolver.Resolve(SharedKey, MissingProject));
    }

    [Fact]
    public void A_reader_cannot_see_explicit_references_into_a_project_they_cannot_read()
    {
        var explicitReference = new RelationRecord
        {
            ProjectId = SourceProject, DocumentPath = "linked.txt", SourceName = "code",
            FromKey = SourceKey, ToKey = SharedKey, Kind = RelationKind, TargetProjectId = TargetProject,
            ResolvedProjectId = TargetProject, ResolvedKey = SharedKey, Resolution = Resolutions.Exact,
        };
        var local = explicitReference with { TargetProjectId = null, ResolvedProjectId = SourceProject };
        Assert.Equal([local], RelationVisibility.Redact([local, explicitReference], Reader()));
        Assert.Equal([local, explicitReference], RelationVisibility.Redact([local, explicitReference], TestEnvironment.Admin));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Corpus_relations_with_duplicate_keys_resolve_to_the_explicit_project_and_appear_in_knowledge_reads(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database, configureServices: services =>
        {
            services.AddSingleton<ICorpusAnalyzer, ExplicitRelationCorpusAnalyzer>();
            services.AddSingleton<IMcpAccessContext, LocalMcpAccessContext>();
        });
        await CreateProjectAsync(env, TargetProject);
        await CreateProjectAsync(env, UnlinkedProject);
        await CreateProjectAsync(env, SourceProject, [new ProjectLink { LinkedProjectId = TargetProject }]);
        await env.IndexAsync(TargetProject);
        var run = await env.IndexAsync(SourceProject);

        var (rows, diagnostics) = await env.WithScopeAsync(async sp =>
        {
            var stored = await sp.GetRequiredService<IKnowledgeIndexWriter>().GetRelationTargetsAsync(SourceProject, Ct);
            var warnings = await sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.Where(d => d.RunId == run.Id).ToListAsync(Ct);
            return (stored.Where(r => r.Kind == RelationKind).ToList(), warnings.Select(w => w.Message).ToList());
        });
        Assert.Equal(3, rows.Count);
        Assert.Equal(SourceProject, Assert.Single(rows, r => r.TargetProjectId is null).ResolvedProjectId);
        var explicitTarget = Assert.Single(rows, r => r.TargetProjectId == TargetProject && r.ToKey == SharedKey);
        Assert.Equal(TargetProject, explicitTarget.ResolvedProjectId);
        Assert.Equal(Resolutions.Exact, explicitTarget.Resolution);
        var absentKey = Assert.Single(rows, r => r.ToKey == LocalOnlyKey);
        Assert.Null(absentKey.ResolvedProjectId);
        // Plugin API 1.8: an explicit target whose key is missing in the linked project is dropped, not left as an unresolved reference.
        Assert.Equal(Resolutions.TargetMissing, absentKey.Resolution);
        foreach (var rejected in new[] { UnlinkedProject, MissingProject, SourceProject })
            Assert.Contains(diagnostics, message => message.Contains($"target project '{rejected}'", StringComparison.Ordinal));

        var tools = new KnowledgeTools(env.Services);
        var relationships = await tools.GetEntityRelationships(SourceKey, cancellationToken: Ct);
        var cross = Assert.Single(relationships.Outgoing, r => r.Kind == RelationKind && r.CrossProject);
        Assert.Equal(SharedKey, cross.OtherKey);
        Assert.Equal(TargetProject, cross.OtherProjectId);
        Assert.Equal("UpstreamVersion", cross.OtherName);
        Assert.Contains(relationships.Outgoing, r => r.Kind == RelationKind && r.OtherKey == SharedKey && !r.CrossProject);

        var trace = await tools.TraceDependencies(SourceKey, depth: 1, relationKinds: [RelationKind], cancellationToken: Ct);
        Assert.Contains(trace.Edges, e => e.To == SharedKey && e.CrossProject && e.TargetProjectId == TargetProject);
        var sameKeyTrace = await tools.TraceDependencies(SharedKey, depth: 1, relationKinds: [SameKeyRelationKind], cancellationToken: Ct);
        var sameKeyEdge = Assert.Single(sameKeyTrace.Edges);
        Assert.True(sameKeyEdge.CrossProject);
        Assert.Equal(TargetProject, sameKeyEdge.TargetProjectId);

        var graph = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphExplorerService>().GetAsync(TestEnvironment.Admin,
            ExplorerViews.Knowledge, new ExplorerRequest { Focus = SourceKey, Depth = 1 }, Ct));
        var edge = Assert.Single(graph.Edges, e => e.Kind == RelationKind && e.CrossProject);
        Assert.Equal($"e:{TargetProject}|{SharedKey}", edge.Target);
        Assert.Equal("UpstreamVersion", Assert.Single(graph.Nodes, node => node.Id == edge.Target).Label);
        Assert.Contains(graph.Edges, e => e.Kind == RelationKind && e.Target == $"e:{SourceProject}|{SharedKey}" && !e.CrossProject);

        var map = await tools.GetCrossProjectMap(cancellationToken: Ct);
        Assert.Contains(map.Edges, e => e.Kind == RelationKind && !e.Declared && e.Target == $"p:{TargetProject}");
        Assert.Contains(map.Edges, e => e.Kind == SameKeyRelationKind && !e.Declared && e.Target == $"p:{TargetProject}");
        var restricted = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().GetEntityAsync(Reader(), SourceKey, null, false, 50, Ct));
        Assert.DoesNotContain(restricted.Outgoing, r => r.Kind == RelationKind && (r.CrossProject || r.OtherProjectId is not null));
        Assert.Single(restricted.Outgoing, r => r.Kind == RelationKind);
    }

    private static AccessScope Reader() => new()
    {
        IsAuthenticated = true, UserId = "reader", DisplayName = "Reader", ReadableProjects = new HashSet<string> { SourceProject },
    };

    private static async Task CreateProjectAsync(TestEnvironment env, string id, List<ProjectLink>? links = null)
    {
        var source = Path.Combine(env.Root, "sources", id);
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "version.txt"), "Version", Ct);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual, Links = links ?? [],
            Folders = [new SourceFolder { Name = "code", Path = source, Kind = SourceKind.Code, GitMode = GitMode.Auto }],
        }, Ct));
    }
}
