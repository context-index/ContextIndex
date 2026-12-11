// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// <see cref="AnalysisReplacement.SkipIfUnchanged"/> on a provider store (SQLite and PostgreSQL run the same scenario): identical facts
/// are left as stored (ids, resolutions, generation), changed documents are replaced, a document listed twice ends with its last list.
/// </summary>
internal static class AnalysisReplacementScenario
{
    private const string Origin = "linker:mentions";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task RunAsync(IKnowledgeStore store)
    {
        var project = "p-" + Guid.NewGuid().ToString("N")[..12];
        var source = Guid.NewGuid();
        var a = await store.UpsertDocumentAsync(Document(project, source, "a.md"), Ct);
        var b = await store.UpsertDocumentAsync(Document(project, source, "b.md"), Ct);
        ExtractedRelation orders = Mention("doc:a.md", "table:orders", 3), invoices = Mention("doc:a.md", "table:invoices", 7), customers = Mention("doc:b.md", "type:Customer", 2);
        await store.ReplaceAnalysisAsync([new AnalysisReplacement(a, Origin, [], [orders, invoices]), new AnalysisReplacement(b, Origin, [], [customers])], Ct);
        // The linker resolves the new rows.
        var targets = await store.GetRelationTargetsAsync(project, Ct);
        await store.UpdateResolutionsAsync(targets.Select(t => new RelationResolution(t.Id, t.ToKey, project, "exact")).ToList(), Ct);
        var resolved = await Rows(store, project);
        Assert.Equal(3, resolved.Count);
        Assert.All(resolved, r => Assert.Equal("exact", r.Resolution));

        // The same facts (in another order) again: nothing is written, the rows keep their ids and resolutions.
        var generation = await store.GetGenerationAsync(Ct);
        await store.ReplaceAnalysisAsync(
        [
            new AnalysisReplacement(a, Origin, [], [invoices, orders]) { SkipIfUnchanged = true },
            new AnalysisReplacement(b, Origin, [], [customers]) { SkipIfUnchanged = true },
        ], Ct);
        Assert.Equal(generation, await store.GetGenerationAsync(Ct));
        Assert.Equal(resolved, await Rows(store, project));

        // A changed line, changed properties or a removed mention is a change: only that document is replaced.
        foreach (var changed in new IReadOnlyList<ExtractedRelation>[]
                 {
                     [orders, Mention("doc:a.md", "table:invoices", 8)],
                     [orders, Mention("doc:a.md", "table:invoices", 8, "label-match")],
                     [orders],
                 })
        {
            var before = await Rows(store, project);
            await store.ReplaceAnalysisAsync(
            [
                new AnalysisReplacement(a, Origin, [], changed) { SkipIfUnchanged = true },
                new AnalysisReplacement(b, Origin, [], [customers]) { SkipIfUnchanged = true },
            ], Ct);
            var after = await Rows(store, project);
            Assert.True(await store.GetGenerationAsync(Ct) > generation);
            generation = await store.GetGenerationAsync(Ct);
            Assert.Equal(before.Where(r => r.Document == b), after.Where(r => r.Document == b));
            Assert.Equal(changed.Select(r => (r.ToKey, r.Line)).Order(), after.Where(r => r.Document == a).Select(r => (r.ToKey, r.Line)).Order());
            Assert.All(after.Where(r => r.Document == a), r => Assert.Equal("pending", r.Resolution));
        }

        // Without SkipIfUnchanged identical facts are rewritten (new rows, resolved again by the linker), as before.
        var kept = Assert.Single(await Rows(store, project), r => r.Document == b);
        await store.ReplaceAnalysisAsync([new AnalysisReplacement(b, Origin, [], [customers])], Ct);
        var rewritten = Assert.Single(await Rows(store, project), r => r.Document == b);
        Assert.NotEqual(kept.Id, rewritten.Id);
        Assert.Equal("pending", rewritten.Resolution);

        // Facts of another origin and documents with entities of the origin are never skipped.
        await store.ReplaceAnalysisAsync([new AnalysisReplacement(b, Origin, [Entity("concept:customer")], [customers])], Ct);
        generation = await store.GetGenerationAsync(Ct);
        await store.ReplaceAnalysisAsync([new AnalysisReplacement(b, Origin, [], [customers]) { SkipIfUnchanged = true }], Ct);
        Assert.True(await store.GetGenerationAsync(Ct) > generation);
        Assert.Empty(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], Keys = ["concept:customer"] }, Ct));

        // A document listed twice in one call ends with its last list (as when the replacements are applied one after another);
        // unknown documents are ignored.
        await store.ReplaceAnalysisAsync(
        [
            new AnalysisReplacement(a, Origin, [], [orders, invoices]) { SkipIfUnchanged = true },
            new AnalysisReplacement(long.MaxValue, Origin, [], [orders]) { SkipIfUnchanged = true },
            new AnalysisReplacement(a, Origin, [], [invoices]),
        ], Ct);
        Assert.Equal(["table:invoices"], (await Rows(store, project)).Where(r => r.Document == a).Select(r => r.ToKey));
    }

    private static async Task<List<(long Id, long Document, string ToKey, int Line, string Resolution)>> Rows(IKnowledgeStore store, string project) =>
        (await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["doc:a.md", "doc:b.md"], MaxCertainty = Certainty.Unknown }, Ct))
        .Where(r => r.Origin == Origin)
        .Select(r => (r.Id, r.DocumentId, r.ToKey, r.Line, r.Resolution)).OrderBy(r => r.Id).ToList();

    private static ExtractedRelation Mention(string from, string to, int line, string inference = "name-match") => new()
    {
        FromKey = from, ToKey = to, Kind = RelationKinds.Mentions, Certainty = Certainty.Inferred, Line = line,
        Properties = new Dictionary<string, string> { ["inference"] = inference },
    };

    private static ExtractedEntity Entity(string key) => new() { Key = key, Kind = "concept", Name = key, StartLine = 1, EndLine = 1 };

    private static DocumentWrite Document(string project, Guid source, string path) => new()
    {
        ProjectId = project, SourceId = source, SourceName = "docs", Path = path, DocumentKey = "doc:" + path, Title = path, Kind = "markdown",
        Content = "text of " + path, ContentHash = "hash-" + path, SizeBytes = 10, LineCount = 1, Scope = KnowledgeScope.Local, AnalyzerFingerprint = "fp-1",
        Chunks = [new ChunkWrite(0, 1, 1, "text of " + path, "text of " + path, "chunk-" + path + Guid.NewGuid().ToString("N"), "Heading", 4)],
    };
}
