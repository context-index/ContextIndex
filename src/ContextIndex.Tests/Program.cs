using ContextIndex.Application;
using ContextIndex.Domain;
using ContextIndex.Infrastructure;
var checks=0;
void Assert(bool ok,string message) {if(!ok)throw new Exception(message);checks++;}
var heading=MarkdownAnalyzer.ReadHeading("# 1.2.3 Customer Orders\nBody","fallback");
Assert(heading.Title=="Customer Orders"&&heading.Numbering=="1.2.3","hierarchical heading");
Assert(MarkdownAnalyzer.ReadHeading("# Independent Page","fallback").Numbering is null,"independent heading");
var content="""
    # 1.2.3 Orders
    CREATE TABLE dbo.Orders
    FOREIGN KEY (CustomerId) REFERENCES dbo.Customers(Id)
    CREATE TRIGGER tr_Orders_Updated
    CREATE INDEX ix_orders_customer
    """;
var doc=new SourceDocument("p:orders.md","p","orders.md","Orders","1.2.3",content,"hash",DateTimeOffset.UtcNow);
var entities=MarkdownAnalyzer.ExtractEntities(doc);
Assert(entities.Any(e=>e.Kind=="table"&&e.Name=="dbo.Orders"),"table extraction");
Assert(entities.Any(e=>e.Kind=="trigger"&&e.Name=="tr_Orders_Updated"),"trigger extraction");
Assert(entities.Any(e=>e.Kind=="index"&&e.Name=="ix_orders_customer"),"index extraction");
var rel=MarkdownAnalyzer.ExtractRelations(doc,entities);
Assert(rel.Any(x=>x.ToEntityId=="p:table:dbo.customers"&&!x.Confirmed),"candidate reference provenance");
var chunks=MarkdownAnalyzer.Chunk(doc,5);
Assert(chunks.Count>0&&chunks[0].StartLine==1,"chunk provenance");
// Registry persistence and account setup regression checks.
var scratch=Path.Combine(Path.GetTempPath(),"contextindex-tests-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
try
{
    var registry=new ProjectRegistry(Path.Combine(scratch,"projects.json"));
    Assert((await registry.ReadAsync()).Projects.Count==0,"empty project registry");
    var source=ProjectRegistry.ValidateFolder(new SourceFolder("docs",scratch));
    Assert(source.Path==Path.GetFullPath(scratch),"canonical source directory");
    await registry.UpdateAsync(state => { state.Projects.Add(new ManagedProject("legacy","Legacy",[source])); return state; });
    Assert((await registry.ReadAsync()).Projects.Single().Folders.Single().Id=="docs","project configuration persisted");
    Assert(ProjectRegistry.ValidateSettings(new RegistrySettings("interval",5)).IntervalMinutes==5,"indexing settings validation");
    var accounts=new LocalAccounts(Path.Combine(scratch,"admin.json"));
    Assert(!accounts.Exists,"fresh local account");
    Assert(await accounts.CreateFirstAsync("OnlyForTests123!"),"first administrator setup");
    Assert(!await accounts.CreateFirstAsync("OnlyForTests123!"),"setup not repeatable");
    Assert(await accounts.VerifyAsync("OnlyForTests123!"),"administrator correct password");
    Assert(!await accounts.VerifyAsync("Incorrect123456"),"administrator wrong password rejected");
}
finally { Directory.Delete(scratch,true); }

// Virtual wiki tree: no false edges between identical numbering in different projects.
var hierarchy=DocumentationHierarchy.Build([
    new HierarchyDocument("p:root","p","root.md","Root","1"),
    new HierarchyDocument("p:child","p","child.md","Child","1.2"),
    new HierarchyDocument("p:orphan","p","orphan.md","Orphan","3.1"),
    new HierarchyDocument("q:root","q","root.md","Other root","1")
]);
Assert(hierarchy.Single(n=>n.Id=="p:child").ParentDocumentIds.SequenceEqual(["p:root"]),"Wiki hierarchy parent is project scoped");
Assert(hierarchy.Single(n=>n.Id=="p:orphan").MissingParent,"Missing Wiki parent explicitly signaled");
Assert(hierarchy.Single(n=>n.Id=="q:root").ParentDocumentIds.Count==0,"Independent project hierarchy");

// Relationship exploration must exclude candidates unless explicitly requested.
var graph = new GraphFixture();
var root = "p:table:orders";
graph.Relations.Add(new KnowledgeRelation("r1", "p", root, "p:table:customers", "fk", "doc1", 2, true));
graph.Relations.Add(new KnowledgeRelation("r2", "p", "p:table:customers", "p:table:addresses", "fk", "doc2", 4, true));
graph.Relations.Add(new KnowledgeRelation("r3", "p", root, "p:table:inventory", "references_candidate", "doc3", 7, false));
var explorer = new RelationExplorer(graph);
var confirmed = await explorer.TraceAsync(root, 2);
Assert(confirmed.Relations.Count == 2 && !confirmed.IncludesCandidates, "confirmed multi-hop impact");
Assert(confirmed.Relations.All(x => x.Relation.Confirmed), "candidate exclusion by default");
Assert(RelationDiagramFormatter.ToMermaid(confirmed).Contains("flowchart LR",StringComparison.Ordinal),"Mermaid impact export");
var withCandidates = await explorer.TraceAsync(root, 2, true);
Assert(withCandidates.Relations.Count == 3 && withCandidates.IncludesCandidates, "explicit candidate inclusion");
Assert((await explorer.TraceAsync(root, 2, true, 1)).Truncated, "bounded trace identifies truncation");
try { await explorer.TraceAsync(root, 6); throw new Exception("Must reject excess depth"); }
catch (ArgumentOutOfRangeException) { checks++; }

// SQLite integration: persist documents, reindex changes, query hybrid via a deterministic test embedding.
var databasePath = Path.Combine(Path.GetTempPath(), "contextindex-store-" + Guid.NewGuid().ToString("N") + ".db");
try
{
    var sqlite = new SqliteKnowledgeStore($"Data Source={databasePath}", new TestEmbeddings());
    await sqlite.InitializeAsync();
    await sqlite.UpsertDocumentAsync(doc, chunks, entities, rel);
    Assert(await sqlite.DocumentCountAsync() == 1, "sqlite document persistence");
    Assert((await sqlite.FindDocumentAsync(doc.Id))?.Title == "Orders", "sqlite document lookup");
    Assert((await sqlite.SearchAsync("Orders", "p", 10)).Count > 0, "hybrid sqlite search");
    Assert((await sqlite.SearchWithModeAsync("Orders","p",10,"keyword")).Count>0,"explicit lexical SQLite search");
    Assert((await sqlite.SearchWithModeAsync("Orders","p",10,"semantic")).Count>0,"explicit semantic SQLite search");
    try { await sqlite.SearchWithModeAsync("Orders","p",10,"invalid"); throw new Exception("Should reject search mode"); }
    catch (ArgumentException) { checks++; }
    Assert((await sqlite.ListHierarchyAsync("p")).Count == 1,"Project-scoped persistent Wiki headings");
    Assert((await sqlite.FindEntitiesAsync("Orders", "p")).Count > 0, "sqlite entity search");
    Assert((await sqlite.FindRelationsAsync("p:table:dbo.orders")).Count > 0, "sqlite relationship search");
    Assert(await sqlite.BackfillAsync(doc.Id) == 0, "existing vectors not duplicated");
    var transient = doc with { Id="p:docs/temporary.md", Path="docs/temporary.md", Title="Temporary" };
    await sqlite.UpsertDocumentAsync(transient, MarkdownAnalyzer.Chunk(transient), [], []);
    Assert((await sqlite.ListDocumentIdsAsync("p","docs")).Contains(transient.Id), "per-source index listing");
    await sqlite.DeleteDocumentsAsync([transient.Id]);
    Assert(await sqlite.FindDocumentAsync(transient.Id) is null, "deleted-source index pruning");
    var diagrams = DiagramAnalyzer.Extract(new SourceDocument("p:diagram","p","flow.md","Flow",null,
        "```mermaid\nflowchart LR\nA --> B\nB --> C\n```", "hash",DateTimeOffset.UtcNow));
    Assert(diagrams.Entities.Count == 3 && diagrams.Relations.Count == 2, "Mermaid graph extraction");
    var mdStructure = new StructuredMarkdownAnalyzer();
    var structured = doc with { Content = "# Table: dbo.Orders\n| Column | Type | Foreign Key |\n| --- | --- | --- |\n| Id | int | - |\n| CustomerId | int | dbo.Customers.Id |" };
    var structuredEntities=mdStructure.ExtractEntities(structured);
    Assert(structuredEntities.Count(x=>x.Kind=="column")==2,"structured Markdown columns");
    Assert(mdStructure.ExtractRelations(structured,structuredEntities).Any(x=>x.Kind=="has-column" && x.Confirmed),"column ownership");
    Assert(mdStructure.ExtractRelations(structured,structuredEntities).Any(x=>x.Kind=="foreign-key-candidate" && !x.Confirmed),"Markdown FK candidate");
    var source = new SourceCodeAnalyzer();
    Assert(source.Supports(".cs") && source.Supports(".dart"), "source analyzer extensions");
    var code = doc with {Id="p:class.cs",Path="class.cs",Content="public class OrderProcessor { public void Process() {} }"};
    Assert(source.ExtractEntities(code).Any(x=>x.Kind=="type" && x.Name=="OrderProcessor"), "C# type extraction");
}
finally
{
    foreach (var file in new[] {databasePath, databasePath + "-wal", databasePath + "-shm"})
        if (File.Exists(file)) File.Delete(file);
}

Console.WriteLine($"PASS: {checks} assertions");

sealed class GraphFixture : IKnowledgeStore
{
    public List<KnowledgeRelation> Relations { get; } = [];
    public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task UpsertDocumentAsync(SourceDocument d, IReadOnlyList<DocumentChunk> c, IReadOnlyList<KnowledgeEntity> e, IReadOnlyList<KnowledgeRelation> r, CancellationToken ct = default) => Task.CompletedTask;
    public Task<SourceDocument?> FindDocumentAsync(string id, CancellationToken ct = default) => Task.FromResult<SourceDocument?>(null);
    public Task<IReadOnlyList<SearchHit>> SearchAsync(string q, string? p, int n, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SearchHit>>([]);
    public Task<IReadOnlyList<KnowledgeEntity>> FindEntitiesAsync(string n, string? p, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<KnowledgeEntity>>([]);
    public Task<IReadOnlyList<KnowledgeRelation>> FindRelationsAsync(string id, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<KnowledgeRelation>>(Relations.Where(x => x.FromEntityId == id || x.ToEntityId == id).ToArray());
    public Task<int> DocumentCountAsync(CancellationToken ct = default) => Task.FromResult(0);
}

sealed class TestEmbeddings : IEmbeddingProvider
{
    public string ModelId => "local-test-embedding";
    public int Dimensions => 32;
    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var vector = new float[32];
        foreach (var c in text.ToLowerInvariant()) vector[c % 32] += 1;
        return Task.FromResult(vector);
    }
}
