// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Reflection;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Linking;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Indexing.LinkedProjectsProbe;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>Plugin API 1.8: relations to a missing key of a linked project are dropped, and analyzers can look keys up in linked projects.</summary>
public sealed class LinkedProjectKeyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_relation_to_a_missing_key_is_dropped_counted_logged_and_follows_the_upstream_project(TestDatabase database)
    {
        await using var env = await CreateEnvironmentAsync(database);
        const string upstream = "lk-up-drop", source = "lk-src-drop";
        await CreateProjectAsync(env, upstream, "entity type:exists\n");
        await CreateProjectAsync(env, source, "entity type:src\nrel type:src type:exists lk-up-drop\nrel type:src type:absent lk-up-drop\nrel type:src type:src\n",
            [Link(upstream)]);
        await env.IndexAsync(upstream);
        var run = await env.IndexAsync(source);

        // The relation to the existing key is kept; the one to the missing key is not created and counted once, not as unresolved.
        var rows = await TargetsAsync(env, source);
        var kept = Assert.Single(rows, r => r.ToKey == "type:exists");
        Assert.Equal((Resolutions.Exact, (string?)upstream, (string?)"type:exists"), (kept.Resolution, kept.ResolvedProjectId, kept.ResolvedKey));
        var dropped = Assert.Single(rows, r => r.ToKey == "type:absent");
        Assert.Equal((KnowledgeResolutions.TargetMissing, (string?)null, (string?)null), (dropped.Resolution, dropped.ResolvedProjectId, dropped.ResolvedKey));
        Assert.Equal($"corpus:{LinkedProjectsCorpusAnalyzer.AnalyzerId}", dropped.Origin);
        Assert.Contains(", 1 relations dropped: target missing in linked project;", run.Summary, StringComparison.Ordinal);
        var diagnostics = await DiagnosticsAsync(env, run);
        var warning = Assert.Single(diagnostics, d => d.Stage == "link");
        Assert.Equal(LinkedProjectsCorpusAnalyzer.AnalyzerId, warning.Component);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(ServiceMessages_Format(1, LinkedProjectsCorpusAnalyzer.AnalyzerId), warning.Message);

        // Nothing shows the dropped relation: no relation, no unresolved reference, no unresolved count.
        Assert.Equal(["type:exists"], (await ReadRelationsAsync(env, source)).Select(r => r.ToKey));
        Assert.Equal(0, (await StatisticsAsync(env, source)).UnresolvedRelations);

        // The key appears in the upstream project: its re-index revives the relation of the project that links to it.
        await File.WriteAllTextAsync(MainFile(env, upstream), "entity type:exists\nentity type:absent\n", Ct);
        await IndexSucceededAsync(env, upstream);
        Assert.Equal(Resolutions.Exact, Assert.Single(await TargetsAsync(env, source), r => r.ToKey == "type:absent").Resolution);
        Assert.Contains("type:absent", (await ReadRelationsAsync(env, source)).Select(r => r.ToKey));

        // The key disappears again: the next run of the upstream project drops the existing relation, and the next run of the source reports it.
        await File.WriteAllTextAsync(MainFile(env, upstream), "entity type:exists\n", Ct);
        await IndexSucceededAsync(env, upstream);
        Assert.Equal(KnowledgeResolutions.TargetMissing, Assert.Single(await TargetsAsync(env, source), r => r.ToKey == "type:absent").Resolution);
        Assert.DoesNotContain("type:absent", (await ReadRelationsAsync(env, source)).Select(r => r.ToKey));
        var next = await env.IndexAsync(source);
        Assert.Contains("1 relations dropped: target missing in linked project", next.Summary, StringComparison.Ordinal);
        Assert.Single(await DiagnosticsAsync(env, next), d => d.Stage == "link");
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_relation_with_an_unlinked_target_project_is_never_resolved_against_it(TestDatabase database)
    {
        await using var env = await CreateEnvironmentAsync(database);
        const string other = "lk-other-unlinked", source = "lk-src-unlinked";
        await CreateProjectAsync(env, other, "entity type:exists\n");
        await CreateProjectAsync(env, source, "entity type:src\nrel type:src type:exists lk-other-unlinked\nrel type:src type:exists\n");
        await env.IndexAsync(other);
        var run = await env.IndexAsync(source);

        // The relation that names a project the source does not link to is rejected by the host with a warning, not even stored.
        var rows = await TargetsAsync(env, source);
        Assert.Null(Assert.Single(rows).TargetProjectId);
        Assert.Contains(await DiagnosticsAsync(env, run), d => d.Message.Contains("target project 'lk-other-unlinked'", StringComparison.Ordinal));
        Assert.DoesNotContain("dropped: target missing", run.Summary, StringComparison.Ordinal);

        // A link that is removed later: without any file change the explicit relation can no longer be resolved against that project, so the
        // next run drops it (never left unresolved); a full rebuild analyses the files again and the host rejects the relation.
        await env.WithScopeAsync(async sp =>
        {
            var service = sp.GetRequiredService<ProjectService>();
            var project = await service.GetAsync(TestEnvironment.Admin, source, Ct) ?? throw new InvalidOperationException();
            project.Links = [Link(other)];
            return await service.UpdateAsync(TestEnvironment.Admin, project, Ct);
        });
        await File.WriteAllTextAsync(MainFile(env, source), "entity type:src\nrel type:src type:exists lk-other-unlinked\n", Ct);
        await env.IndexAsync(source);
        Assert.Equal(Resolutions.Exact, Assert.Single(await TargetsAsync(env, source)).Resolution);
        await env.WithScopeAsync(async sp =>
        {
            var service = sp.GetRequiredService<ProjectService>();
            var project = await service.GetAsync(TestEnvironment.Admin, source, Ct) ?? throw new InvalidOperationException();
            project.Links = [];
            return await service.UpdateAsync(TestEnvironment.Admin, project, Ct);
        });
        var afterUnlink = await env.IndexAsync(source);
        Assert.Equal(KnowledgeResolutions.TargetMissing, Assert.Single(await TargetsAsync(env, source)).Resolution);
        Assert.Contains(", 1 relations dropped: target missing in linked project;", afterUnlink.Summary, StringComparison.Ordinal);
        await env.IndexAsync(source, full: true);
        Assert.Empty(await TargetsAsync(env, source));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Analyzers_look_up_keys_only_in_linked_projects_and_see_only_the_links_of_their_own_project(TestDatabase database)
    {
        await using var env = await CreateEnvironmentAsync(database);
        const string upstream = "lk-up-ask", unlinked = "lk-other-ask", related = "lk-rel-ask", downstream = "lk-down-ask", source = "lk-src-ask", elsewhere = "lk-else-ask";
        await CreateProjectAsync(env, upstream, "entity type:x class\nentity method:y method\n");
        await CreateProjectAsync(env, unlinked, "entity type:x class\n");
        await CreateProjectAsync(env, related, "entity type:r class\n");
        // Links of projects other than the analysed one: the unlinked project links to the upstream project.
        await CreateProjectAsync(env, elsewhere, "entity type:e class\n", [Link(upstream), Link(unlinked, ProjectLinkKind.SharesDatabase)]);
        await CreateProjectAsync(env, source,
            "entity type:src\n" +
            "ask lk-up-ask type:x method:y type:missing type:x\n" +
            "ask lk-other-ask type:x\n" +
            "ask lk-else-ask type:e\n" +
            "ask no-such-project type:x\n" +
            "ask lk-src-ask type:src\n" +
            "relif type:src type:x lk-up-ask\n" +
            "relif type:src type:missing lk-up-ask\n" +
            "relif type:src type:x lk-other-ask\n",
            [Link(upstream), Link(related, ProjectLinkKind.Related)]);
        await CreateProjectAsync(env, downstream, "entity type:d class\n", [Link(source, ProjectLinkKind.SharesDatabase)]);
        foreach (var project in new[] { upstream, unlinked, related, elsewhere, downstream }) await env.IndexAsync(project);
        var run = await env.IndexAsync(source);

        var seen = Observed[source];
        // The batch answers every distinct key once, in request order, with the kind of an existing key.
        var up = seen.Answers[0];
        Assert.True(up.Linked);
        Assert.Equal(upstream, up.ProjectId);
        Assert.Equal([("type:x", true, "class"), ("method:y", true, "method"), ("type:missing", false, null)], up.Keys.Select(k => (k.Key, k.Exists, k.Kind)));
        // A project that is not linked, one that only links elsewhere, one that does not exist and the project itself: no data, the same answer.
        foreach (var answer in seen.Answers.Skip(1).Take(4))
        {
            Assert.False(answer.Linked);
            Assert.Empty(answer.Keys);
        }
        Assert.Equal([upstream, unlinked, elsewhere, "no-such-project", source], seen.Answers.Take(5).Select(a => a.ProjectId));
        // The links of the analysed project only: its own two (outgoing) and the one that points at it (incoming); never elsewhere's links.
        Assert.Equal(
        [
            (downstream, PluginProjectLinkKind.SharesDatabase, PluginProjectLinkDirection.Incoming),
            (related, PluginProjectLinkKind.Related, PluginProjectLinkDirection.Outgoing),
            (upstream, PluginProjectLinkKind.DependsOn, PluginProjectLinkDirection.Outgoing),
        ], seen.Links.Select(l => (l.ProjectId, l.Kind, l.Direction)));
        Assert.Equal([(source, PluginProjectLinkKind.DependsOn, PluginProjectLinkDirection.Incoming)],
            Observed[upstream].Links.Where(l => l.ProjectId == source).Select(l => (l.ProjectId, l.Kind, l.Direction)));
        Assert.DoesNotContain(Observed[upstream].Links, l => l.ProjectId == unlinked);

        // The relation that asked first: only the existing key of the linked project produced a relation; nothing was dropped by the core.
        var rows = await TargetsAsync(env, source);
        Assert.Equal([("type:x", Resolutions.Exact)], rows.Where(r => r.TargetProjectId == upstream).Select(r => (r.ToKey, r.Resolution)));
        Assert.DoesNotContain("dropped", run.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task File_analyzers_get_the_same_lookup_and_links(TestDatabase database)
    {
        await using var env = await CreateEnvironmentAsync(database);
        const string upstream = "lk-up-file", source = "lk-src-file";
        await CreateProjectAsync(env, upstream, "entity type:x class\n");
        await CreateProjectAsync(env, source, "entity type:src\n", [Link(upstream)]);
        await File.WriteAllTextAsync(Path.Combine(env.Root, "sources", source, "probe.lkf.txt"), "ask lk-up-file type:x type:y\nask lk-src-file type:x\n", Ct);
        await env.IndexAsync(upstream);
        await env.IndexAsync(source);
        var seen = ObservedByFileAnalyzer[source];
        Assert.Equal([("type:x", true), ("type:y", false)], seen.Answers[0].Keys.Select(k => (k.Key, k.Exists)));
        Assert.False(seen.Answers[1].Linked);
        Assert.Equal(upstream, Assert.Single(seen.Links).ProjectId);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_lookup_never_reads_a_project_the_analysed_project_does_not_link_to(TestDatabase database)
    {
        await using var env = await CreateEnvironmentAsync(database);
        await CreateProjectAsync(env, "lk-up-spy", "entity type:x class\n");
        await CreateProjectAsync(env, "lk-other-spy", "entity type:x class\n");
        await env.IndexAsync("lk-up-spy");
        await env.IndexAsync("lk-other-spy");
        var (reader, spy) = await env.WithScopeAsync(sp =>
        {
            var proxy = DispatchProxy.Create<IKnowledgeIndexReader, SpyReader>();
            var spyReader = (SpyReader)(object)proxy;
            spyReader.Inner = sp.GetRequiredService<IKnowledgeIndexReader>();
            return Task.FromResult((proxy, spyReader));
        });
        var access = new LinkedProjectsAccess("lk-src-spy",
            [new PluginProjectLink("lk-up-spy", PluginProjectLinkKind.DependsOn, PluginProjectLinkDirection.Outgoing),
             new PluginProjectLink("lk-down-spy", PluginProjectLinkKind.DependsOn, PluginProjectLinkDirection.Incoming)], reader);

        foreach (var id in new[] { "lk-other-spy", "lk-down-spy", "lk-src-spy", "missing", "", "LK-UP-SPY" })
        {
            var answer = await access.LookupKeysAsync(id, ["type:x"], Ct);
            Assert.False(answer.Linked);
            Assert.Empty(answer.Keys);
        }
        Assert.Empty(spy.Projects);

        // An empty list is answered without reading; a linked project is read once for the whole batch, and only that project.
        Assert.True((await access.LookupKeysAsync("lk-up-spy", [], Ct)).Linked);
        Assert.Empty(spy.Projects);
        var batch = await access.LookupKeysAsync("lk-up-spy", ["type:x", "type:x", "type:no", "TYPE:X"], Ct);
        Assert.Equal([("type:x", true), ("type:no", false), ("TYPE:X", false)], batch.Keys.Select(k => (k.Key, k.Exists)));
        Assert.Equal(["lk-up-spy"], spy.Projects);

        await Assert.ThrowsAsync<ArgumentException>(() => access.LookupKeysAsync("lk-up-spy", Enumerable.Range(0, ILinkedProjects.MaxKeysPerLookup + 1).Select(i => "k" + i).ToList(), Ct));
        Assert.Equal(1, spy.Calls);
        var none = await NoLinkedProjects.Instance.LookupKeysAsync("lk-up-spy", ["type:x"], Ct);
        Assert.False(none.Linked);
        Assert.Empty(NoLinkedProjects.Instance.Links);
    }

    private static string ServiceMessages_Format(int count, string plugin) =>
        ContextIndex.Core.Text.ServiceMessages.Format(ContextIndex.Core.Text.ServiceMessages.RelationsDroppedTargetMissingBy, count, plugin);

    /// <summary>Indexes a project and fails with the run's own error when the run did not succeed (a failed run would otherwise show up as a wrong resolution).</summary>
    private static async Task<IndexRun> IndexSucceededAsync(TestEnvironment env, string project)
    {
        var run = await env.IndexAsync(project);
        Assert.True(run.Status == IndexRunStatus.Succeeded, $"{project}: {run.Status} {run.Error} {run.Summary}");
        return run;
    }

    private static ProjectLink Link(string id, ProjectLinkKind kind = ProjectLinkKind.DependsOn) => new() { LinkedProjectId = id, Kind = kind };

    private static Task<TestEnvironment> CreateEnvironmentAsync(TestDatabase database) => TestEnvironment.CreateAsync(database: database, configureServices: services =>
    {
        services.AddSingleton<ICorpusAnalyzer, LinkedProjectsCorpusAnalyzer>();
        services.AddSingleton<IContentAnalyzer, LinkedProjectsFileAnalyzer>();
    });

    private static string MainFile(TestEnvironment env, string project) => Path.Combine(env.Root, "sources", project, "main.txt");

    private static async Task CreateProjectAsync(TestEnvironment env, string id, string content, List<ProjectLink>? links = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(env.Root, "sources", id)).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "main.txt"), content, Ct);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual, Links = links ?? [],
            Folders = [new SourceFolder { Name = "code", Path = folder, Kind = SourceKind.Code, GitMode = GitMode.Auto }],
        }, Ct));
    }

    private static Task<List<RelationTargetItem>> TargetsAsync(TestEnvironment env, string project) => env.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<IKnowledgeIndexWriter>().GetRelationTargetsAsync(project, Ct)).Where(r => r.Kind == RelationKind).ToList());

    private static Task<IReadOnlyList<RelationRecord>> ReadRelationsAsync(TestEnvironment env, string project) => env.WithScopeAsync(sp =>
        sp.GetRequiredService<IKnowledgeIndexReader>().GetRelationsAsync(new RelationQuery
        {
            ProjectIds = [project], Keys = ["type:src"], Direction = RelationDirection.Outgoing, Kinds = [RelationKind],
        }, Ct));

    private static Task<ProjectKnowledgeStatistics> StatisticsAsync(TestEnvironment env, string project) => env.WithScopeAsync(async sp =>
        Assert.Single(await sp.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync([project], Ct)));

    private static Task<List<IndexDiagnostic>> DiagnosticsAsync(TestEnvironment env, IndexRun run) => env.WithScopeAsync(sp =>
        sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id).ToListAsync(Ct));

    /// <summary>Records which projects the reader was asked about and delegates to the real knowledge reader.</summary>
    public class SpyReader : DispatchProxy
    {
        public IKnowledgeIndexReader Inner { get; set; } = null!;
        public List<string> Projects { get; } = [];
        public int Calls { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            if (args?.FirstOrDefault() is EntityQuery query) Projects.AddRange(query.ProjectIds);
            return targetMethod!.Invoke(this.Inner, args);
        }
    }
}
