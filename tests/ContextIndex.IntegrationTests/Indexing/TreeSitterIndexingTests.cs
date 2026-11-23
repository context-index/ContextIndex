using ContextIndex.Analyzers;
using ContextIndex.Analyzers.Code;
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Knowledge.Graph;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// A mixed project indexed with the built-in analyzers: the Tree-sitter languages (TypeScript, Python, Go, Java) get their call graph
/// within and across files, the other languages keep their analyzers, nothing is unresolved, impact analysis follows the calls, and
/// switching the Tree-sitter analyzer off and on re-analyzes exactly its files.
/// </summary>
[Collection(TreeSitterIndexingCollection.Name)]
public sealed class TreeSitterIndexingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string WriteRepository(string root)
    {
        void Write(string path, string content)
        {
            var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content.Replace("\r\n", "\n", StringComparison.Ordinal));
        }

        Write("web/src/repo.ts", "export class OrderRepo {\n  save(order: Order): void {}\n}\n");
        Write("web/src/index.ts", "export { OrderRepo } from './repo'\n");
        Write("web/src/service.ts", """
            import { OrderRepo } from './index'
            /** Places orders. */
            export class OrderService<
              T extends Order = Order,
              E extends object = {},
            > {
              constructor(private readonly repo: OrderRepo) {}
              place(order: T) {
                this.check(order)
                this.repo.save(order)
              }
              check(order: T) {}
            }
            """);
        Write("api/models.py", "class Invoice:\n    def total(self):\n        return 42\n");
        Write("api/billing.py", "from .models import Invoice\n\n\ndef bill():\n    invoice = Invoice()\n    return invoice.total()\n");
        Write("store/store.go", "package store\n\ntype Store struct{}\n\nfunc New() *Store { return &Store{} }\n\nfunc (s *Store) Save() error { return nil }\n");
        Write("cmd/server/main.go", "package main\n\nimport \"github.com/acme/shop/store\"\n\nfunc main() {\n\ts := store.New()\n\t_ = s\n}\n");
        Write("java/com/acme/Owner.java", "package com.acme;\npublic class Owner {\n    public String getName() { return \"\"; }\n}\n");
        Write("java/com/acme/OwnerController.java",
            "package com.acme;\nclass OwnerController {\n    String show(Owner owner) {\n        return owner.getName();\n    }\n}\n");
        Write("android/Main.kt", "package com.acme\nclass Main {\n    fun run() {}\n}\n");
        Write("backend/Program.cs", "namespace Shop;\npublic static class Program { public static void Main() { } }\n");
        Write("README.md", "# Shop\n");
        return root;
    }

    [Fact]
    public async Task Calls_within_and_across_files_resolve_and_impact_follows_them()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var root = WriteRepository(Path.Combine(env.Root, "sources", "shop"));
        await env.CreateProjectAsync("shop", ("repo", root, SourceKind.Code));
        var run = await env.IndexAsync("shop");
        Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + " " + run.Error);

        var (entities, relations) = await ReadAsync(env);
        // The class with multi-line type parameters keeps its members (the line-based analysis ended it at the `{}` default).
        var service = Assert.Single(entities, e => e.Key == "type:web.src.service.orderservice");
        Assert.Equal((3, 13), (service.StartLine, service.EndLine));
        Assert.Contains(entities, e => e.Key == "method:web.src.service.orderservice.place" && e.ContainerKey == "type:web.src.service.orderservice");
        Assert.Contains(entities, e => e.Key == "type:com.acme.owner");
        Assert.Contains(entities, e => e.Key == "method:com.acme.main.run"); // Kotlin: structural analyzer
        Assert.Contains(entities, e => e.Key == "type:shop.program"); // C#: Roslyn

        string[] expected =
        [
            "file: method:web.src.service.orderservice.place -calls-> method:web.src.service.orderservice.check",
            "corpus:tree-sitter-calls: method:web.src.service.orderservice.place -calls-> method:web.src.repo.orderrepo.save",
            "corpus:tree-sitter-calls: function:api.billing.bill -uses-> type:api.models.invoice",
            "corpus:tree-sitter-calls: function:api.billing.bill -calls-> method:api.models.invoice.total",
            "corpus:tree-sitter-calls: function:cmd.server.main -calls-> function:store.new",
            "file: function:store.new -uses-> type:store.store",
            "corpus:tree-sitter-calls: method:com.acme.ownercontroller.show -calls-> method:com.acme.owner.getname",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), relations.Where(r => r.Kind is RelationKinds.Calls or RelationKinds.Uses && !r.FromKey.StartsWith("type:shop", StringComparison.Ordinal))
            .Select(r => $"{(r.Origin.StartsWith("corpus:", StringComparison.Ordinal) ? r.Origin : "file")}: {r.FromKey} -{r.Kind}-> {r.ToKey}")
            .Order(StringComparer.Ordinal));
        Assert.All(relations.Where(r => r.Kind is RelationKinds.Calls or RelationKinds.Uses && r.FromKey.Contains('.')), r => Assert.Equal("exact", r.Resolution));

        // Changing the repository's save() affects the service that calls it (and what contains it).
        var impact = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
            new ImpactRequest { Key = "method:web.src.repo.orderrepo.save", Depth = 3 }, CancellationToken.None));
        Assert.Contains(impact.Groups.SelectMany(g => g.Items), i => i.Entity.Key == "method:web.src.service.orderservice.place");

        // Nothing changed: nothing is analyzed again. One changed file: the call graph of the folder is rebuilt from stored contents.
        var second = await env.IndexAsync("shop");
        Assert.Equal(0, second.FilesAdded + second.FilesChanged);
        File.AppendAllText(Path.Combine(root, "api", "models.py"), "\n# changed\n");
        var third = await env.IndexAsync("shop");
        Assert.Equal(1, third.FilesChanged);
        var (_, after) = await ReadAsync(env);
        Assert.Contains(after, r => r.FromKey == "method:web.src.service.orderservice.place" && r.ToKey == "method:web.src.repo.orderrepo.save");
        Assert.Contains(after, r => r.FromKey == "function:api.billing.bill" && r.ToKey == "method:api.models.invoice.total");
    }

    [Fact]
    public async Task Turning_the_analyzer_off_and_on_reanalyzes_only_its_files()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var root = WriteRepository(Path.Combine(env.Root, "sources", "shop"));
        await env.CreateProjectAsync("shop", ("repo", root, SourceKind.Code));
        try
        {
            // No native library (or CONTEXTINDEX_TREE_SITTER=0): the structural analyzer, as before this analyzer existed.
            TreeSitterRuntime.EnabledOverride = false;
            TreeSitterRuntime.Reset();
            var off = await env.IndexAsync("shop");
            Assert.True(off.Status == IndexRunStatus.Succeeded, off.Summary + " " + off.Error);
            var (entities, relations) = await ReadAsync(env);
            Assert.DoesNotContain(relations, r => r.Kind == RelationKinds.Calls && r.FromKey.StartsWith("method:web.", StringComparison.Ordinal));
            Assert.Contains(entities, e => e.Key == "type:web.src.service.orderservice");
            Assert.Contains(entities, e => e.Key == "function:api.billing.bill");

            TreeSitterRuntime.EnabledOverride = null;
            TreeSitterRuntime.Reset();
            var on = await env.IndexAsync("shop");
            // The nine TypeScript, Python, Go and Java files are analyzed once more; Kotlin, C# and Markdown keep their fingerprint.
            Assert.Equal(9, on.FilesChanged);
            var (_, withCalls) = await ReadAsync(env);
            Assert.Contains(withCalls, r => r.FromKey == "method:web.src.service.orderservice.place" && r.ToKey == "method:web.src.repo.orderrepo.save");
            Assert.Equal(0, (await env.IndexAsync("shop")).FilesChanged);
        }
        finally
        {
            TreeSitterRuntime.EnabledOverride = null;
            TreeSitterRuntime.Reset();
        }
    }

    [Fact]
    public void Fingerprints_change_only_for_the_files_of_the_tree_sitter_languages()
    {
        // The previous release: the structural analyzer for every code file, no call graph.
        var previous = new AnalyzerRegistry(
            BuiltInAnalyzers.ContentAnalyzers().Where(a => a is not (TreeSitterCodeAnalyzer or GenericCodeAnalyzer)).Append(new GenericCodeAnalyzer()),
            BuiltInAnalyzers.CorpusAnalyzers().Where(a => a is not TreeSitterCallGraphAnalyzer), BuiltInAnalyzers.DiagramParsers(),
            BuiltInAnalyzers.FragmentAnalyzers(), NullLogger<AnalyzerRegistry>.Instance);
        var current = new AnalyzerRegistry(BuiltInAnalyzers.ContentAnalyzers(), BuiltInAnalyzers.CorpusAnalyzers(), BuiltInAnalyzers.DiagramParsers(),
            BuiltInAnalyzers.FragmentAnalyzers(), NullLogger<AnalyzerRegistry>.Instance);
        static SourceFileDescriptor File(string path) => new(path, Path.GetExtension(path), 100, SourceKind.Mixed);
        foreach (var path in new[] { "a.ts", "a.tsx", "a.js", "a.jsx", "a.mjs", "a.py", "a.java", "a.go" })
            Assert.NotEqual(previous.FingerprintFor(File(path)), current.FingerprintFor(File(path)));
        foreach (var path in new[] { "a.kt", "a.rs", "a.rb", "a.php", "a.vue", "a.sh", "Dockerfile", "a.yaml", "a.cs", "a.sql", "a.dart", "a.md" })
            Assert.Equal(previous.FingerprintFor(File(path)), current.FingerprintFor(File(path)));
    }

    private static Task<(IReadOnlyList<EntityRecord> Entities, IReadOnlyList<RelationRecord> Relations)> ReadAsync(TestEnvironment env) =>
        env.WithScopeAsync(async sp =>
        {
            var reader = sp.GetRequiredService<IKnowledgeIndexReader>();
            var found = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = ["shop"], Limit = 10_000 }, Ct);
            var keys = found.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
            var edges = await reader.GetRelationsAsync(new RelationQuery
            {
                ProjectIds = ["shop"], Keys = keys, Direction = RelationDirection.Outgoing, MaxCertainty = Certainty.Unknown, Limit = 10_000,
            }, Ct);
            return ((IReadOnlyList<EntityRecord>)found, edges);
        });
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TreeSitterIndexingCollection
{
    public const string Name = "Tree-sitter indexing (process-wide analyzer state, not parallel)";
}
