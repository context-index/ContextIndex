// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Linking;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Linking writes only what changed: the mentions it infers are resolved by the same run (they used to stay "pending" until the next
/// run, which then updated every one of them), and a full re-link of unchanged knowledge keeps every row and writes nothing.
/// </summary>
public sealed class KnowledgeLinkerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Mentions_are_resolved_by_the_run_that_infers_them_and_a_full_relink_of_unchanged_knowledge_writes_nothing(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        const string project = "shop-docs";

        var linked = await SnapshotAsync(env, project);
        Assert.Contains(linked, r => r.Origin == KnowledgeLinker.MentionsOrigin);
        Assert.Contains(linked, r => r.Origin == KnowledgeLinker.MentionsOrigin && r.Resolution == Resolutions.Exact);
        // Every relation the linker resolves (all but "contains") is resolved, the new mentions included.
        var targets = await TargetsAsync(env, project);
        Assert.NotEmpty(targets);
        Assert.DoesNotContain(targets, t => t.Resolution == Resolutions.Pending);

        var generation = await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexReader>().GetGenerationAsync(Ct));
        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<KnowledgeLinker>().LinkProjectAsync(project, [], fullMentionScan: true, Ct));
        Assert.True(result.MentionsCreated > 0);
        Assert.True(result.DocumentsScanned > 0);
        // Every row is kept (same ids, keys, lines and resolutions) and the knowledge's change counter did not move.
        Assert.Equal(linked, await SnapshotAsync(env, project));
        Assert.Equal(targets, await TargetsAsync(env, project));
        Assert.Equal(generation, await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexReader>().GetGenerationAsync(Ct)));

        // The counts of a re-link are the counts of the stored resolutions.
        Assert.Equal(targets.Count(t => t.Resolution is Resolutions.Exact or Resolutions.Name), result.RelationsResolved);
        Assert.Equal(targets.Count(t => t.Resolution == Resolutions.Unresolved), result.Unresolved);
        Assert.Equal(targets.Count(t => t.Resolution == Resolutions.Ambiguous), result.Ambiguous);

        // No changed documents and nothing written since: the run reports the stored result.
        var again = await env.WithScopeAsync(sp => sp.GetRequiredService<KnowledgeLinker>().LinkProjectAsync(project, [], fullMentionScan: false, Ct));
        Assert.Equal(result with { MentionsCreated = 0, DocumentsScanned = 0 }, again);
        Assert.Equal(targets, await TargetsAsync(env, project));
    }

    [Fact]
    public async Task A_run_without_changes_links_again_once_the_knowledge_of_the_project_or_a_linked_project_was_written()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        const string project = "shop-docs";
        Task<LinkResult> LinkAsync() => env.WithScopeAsync(sp => sp.GetRequiredService<KnowledgeLinker>().LinkProjectAsync(project, [], fullMentionScan: false, Ct));
        await LinkAsync();
        var linked = await TargetsAsync(env, project);

        // A change made behind the store's back (no generation raised) is not seen: the run used the stored result.
        var file = Directory.GetFiles(Path.Combine(env.DataDirectory, "projects"), project + "-*.db").Single();
        await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE kn_relations SET resolution = 'pending', resolved_key = NULL, resolved_project_id = NULL WHERE kind <> 'contains'";
            Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0);
        }
        await LinkAsync();
        Assert.All(await TargetsAsync(env, project), t => Assert.Equal(Resolutions.Pending, t.Resolution));

        // Any write to the knowledge of a linked project (here: a resolution of shop-db) makes the next run link again.
        await env.WithScopeAsync(async sp =>
        {
            var writer = sp.GetRequiredService<IKnowledgeIndexWriter>();
            var target = (await writer.GetRelationTargetsAsync("shop-db", Ct)).First();
            await writer.UpdateResolutionsAsync([new RelationResolution(target.Id, target.ResolvedKey, target.ResolvedProjectId, target.Resolution)], Ct);
            return true;
        });
        await LinkAsync();
        Assert.Equal(linked, await TargetsAsync(env, project));
    }

    /// <summary>The relations the linker resolves (every relation of the project but "contains"), ordered by id.</summary>
    private static Task<List<RelationTargetItem>> TargetsAsync(TestEnvironment env, string project) => env.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<IKnowledgeIndexWriter>().GetRelationTargetsAsync(project, Ct)).OrderBy(t => t.Id).ToList());

    [Fact]
    public void Mentions_found_with_the_phrase_starts_are_the_mentions_found_by_trying_every_word()
    {
        EntityCatalogItem Item(int id, string key, string kind, string name) => new(id, "p", 1, key, kind, name);
        var dictionary = KnowledgeLinker.BuildMentionDictionary(
        [
            Item(1, "feature:order management", EntityKinds.Feature, "Order Management"),
            Item(2, "service:payment gateway service", EntityKinds.Service, "Payment Gateway Service"),
            Item(3, "module:order management export", EntityKinds.Module, "Order Management Export"),
            Item(4, "type:OrderService", EntityKinds.Class, "OrderService"),
            Item(5, "table:sales.orders", EntityKinds.Table, "orders"),
        ]);
        var starts = KnowledgeLinker.PhraseStarts(dictionary);
        Assert.Equal(["order", "payment"], starts.Order(StringComparer.Ordinal));
        string[] texts =
        [
            "The Order Management feature calls OrderService.\nPayment gateway service settles; order management export runs nightly.",
            "order\nmanagement on two lines, ORDER MANAGEMENT EXPORT in capitals, sales.Orders and Sales.Orders, payment gateway",
            "",
            "nothing to see here at all",
        ];
        foreach (var text in texts)
        {
            Assert.Equal(KnowledgeLinker.FindMentions(text, 3, dictionary).ToList(), KnowledgeLinker.FindMentions(text, 3, dictionary, starts).ToList());
        }
        Assert.NotEmpty(KnowledgeLinker.FindMentions(texts[0], 1, dictionary, starts));

        // Without multi-word forms no phrase is built at all; identifiers are still found.
        var identifiers = KnowledgeLinker.BuildMentionDictionary([Item(4, "type:OrderService", EntityKinds.Class, "OrderService")]);
        var none = KnowledgeLinker.PhraseStarts(identifiers);
        Assert.Empty(none);
        Assert.Equal(KnowledgeLinker.FindMentions(texts[0], 1, identifiers).ToList(), KnowledgeLinker.FindMentions(texts[0], 1, identifiers, none).ToList());
        Assert.Equal([("type:OrderService", 1)], KnowledgeLinker.FindMentions(texts[0], 1, identifiers, none).ToList());
    }

    /// <summary>All relations of the project's documents, ordered by id.</summary>
    private static async Task<List<(long Id, string Origin, string FromKey, string ToKey, string Kind, int Line, string Resolution, string? ResolvedKey,
        string? ResolvedProjectId)>> SnapshotAsync(TestEnvironment env, string project) => await env.WithScopeAsync(async sp =>
    {
        var writer = sp.GetRequiredService<IKnowledgeIndexWriter>();
        var reader = sp.GetRequiredService<IKnowledgeIndexReader>();
        var keys = (await writer.ListDocumentKeysAsync(project, Ct)).Select(d => d.DocumentKey).ToList();
        var entities = (await writer.GetEntityCatalogAsync([project], Ct)).Select(e => e.Key);
        var relations = await reader.GetRelationsAsync(new RelationQuery
        {
            ProjectIds = [project], Keys = keys.Concat(entities).Distinct(StringComparer.Ordinal).ToList(), Direction = RelationDirection.Outgoing,
            MaxCertainty = Certainty.Unknown, Limit = 100_000,
        }, Ct);
        return relations.Where(r => r.ProjectId == project)
            .Select(r => (r.Id, r.Origin, r.FromKey, r.ToKey, r.Kind, r.Line, r.Resolution, r.ResolvedKey, r.ResolvedProjectId))
            .DistinctBy(r => r.Id).OrderBy(r => r.Id).ToList();
    });
}
