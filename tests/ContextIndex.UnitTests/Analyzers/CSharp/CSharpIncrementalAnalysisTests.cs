// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.UnitTests.Analyzers.CSharp;

/// <summary>
/// Incremental corpus analysis must produce exactly the facts of a full analysis: after every edit, the stored facts
/// (previous results of files that were not re-analyzed, plus the incremental results) are compared with a full analysis
/// of the edited corpus.
/// </summary>
public class CSharpIncrementalAnalysisTests
{
    private static readonly (string Path, string Content)[] Corpus =
    [
        .. CSharpTestCorpus.Files,
        ("src/Data/InvoiceConfiguration.cs", """
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using MyApp.Orders;

            namespace MyApp.Data;

            public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
            {
                public void Configure(EntityTypeBuilder<Invoice> builder)
                {
                    builder.ToTable("Bills", "billing");
                }
            }
            """),
        ("src/Orders/OrderFactory.cs", """
            namespace MyApp.Orders;

            public static class OrderFactory
            {
                public static Order Draft() => new() { Number = "draft" };

                public static string Label(int id)
                {
                    var service = new OrderService(null!);
                    var order = service.Create("A-" + id);
                    return order.Number;
                }
            }
            """),
    ];

    private static (string Path, string Content)[] Edit(string path, string oldText, string newText)
    {
        var found = false;
        var result = Corpus.Select(f =>
        {
            if (f.Path != path) return f;
            Assert.Contains(oldText, f.Content, StringComparison.Ordinal);
            found = true;
            return (f.Path, f.Content.Replace(oldText, newText, StringComparison.Ordinal));
        }).ToArray();
        Assert.True(found, path);
        return result;
    }

    [Fact]
    public async Task Body_only_and_comment_edits_reanalyze_only_the_edited_file()
    {
        var edited = Edit("src/Orders/OrderService.cs", "var order = await repository.FindAsync(id, cancellationToken);",
            "// look up the order first\n        var order = await repository.FindAsync(id + 0, cancellationToken);");
        var run = await RunAsync(Corpus, edited);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Equal(["src/Orders/OrderService.cs"], run.Result.Results.Keys.Order());
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Renamed_method_reanalyzes_its_callers_whose_call_relation_disappears()
    {
        // The caller (Program.cs) is not edited: its call can no longer be resolved.
        var edited = Edit("src/Web/CustomerEndpoints.cs", "public static string Describe(int id)", "public static string DescribeCustomer(int id)");
        var run = await RunAsync(Corpus, edited);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Contains("src/Web/Program.cs", run.Result.Results.Keys);
        Assert.DoesNotContain("src/Orders/Order.cs", run.Result.Results.Keys);
        run.AssertEquivalentToFullAnalysis();
        Assert.DoesNotContain(run.Merged["src/Web/Program.cs"].Relations, r => r.Kind == RelationKinds.Calls && r.ToKey.Contains("describe(", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Renamed_method_with_updated_callers_moves_the_call_relations()
    {
        var corpus = Edit("src/Orders/IOrderService.cs", "Task<Order?> GetAsync(", "Task<Order?> FetchAsync(");
        var edited = corpus.Select(f => f.Path is "src/Orders/OrderService.cs" or "src/Web/OrdersController.cs"
            ? (f.Path, f.Content.Replace("GetAsync(", "FetchAsync(", StringComparison.Ordinal)) : f).ToArray();
        var run = await RunAsync(Corpus, edited);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        run.AssertEquivalentToFullAnalysis();
        Assert.Contains(run.Merged["src/Web/OrdersController.cs"].Relations, r => r.Kind == RelationKinds.Calls && r.ToKey.Contains("fetchasync", StringComparison.Ordinal));
        Assert.DoesNotContain(run.Merged["src/Web/OrdersController.cs"].Relations, r => r.Kind == RelationKinds.Calls && r.ToKey.Contains("getasync", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Member_of_a_partial_class_changed_in_one_part()
    {
        var edited = Edit("src/Orders/OrderValidator.Rules.cs", "private static bool HasNumber(Order order)", "private static bool HasNumber(Order order, int minimum = 1)");
        var run = await RunAsync(Corpus, edited);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Contains("src/Orders/OrderValidator.cs", run.Result.Results.Keys);
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Changed_constructor_reaches_target_typed_new_and_var_users()
    {
        var edited = Edit("src/Orders/OrderService.cs", "public Order Create(string number) => new Order { Number = number };",
            "public Order Create(string number) => new Order { Number = number.Trim() };\n    public OrderService() : this(null!) { }");
        var run = await RunAsync(Corpus, edited);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Contains("src/Orders/OrderFactory.cs", run.Result.Results.Keys);
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Added_and_removed_files()
    {
        var added = Corpus.Append(("src/Orders/Discount.cs", """
            namespace MyApp.Orders;

            public sealed class Discount
            {
                public decimal Apply(Order order, decimal amount) => order.Id > 0 ? amount * 0.9m : amount;
            }
            """)).ToArray();
        var run = await RunAsync(Corpus, added);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Equal(["src/Orders/Discount.cs"], run.Result.Results.Keys.Order());
        run.AssertEquivalentToFullAnalysis();

        // Payment is used by the DbContext (DbSet<Payment>), which must lose its facts about it.
        var removed = Corpus.Where(f => f.Path != "src/Billing/Payment.cs").ToArray();
        run = await RunAsync(Corpus, removed);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Contains("src/Data/ShopDbContext.cs", run.Result.Results.Keys);
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Renamed_file_reanalyzes_only_the_new_path()
    {
        var renamed = Corpus.Select(f => f.Path == "src/Orders/OrderFactory.cs" ? ("src/Orders/Factories/OrderFactory.cs", f.Content) : f).ToArray();
        var run = await RunAsync(Corpus, renamed);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Equal(["src/Orders/Factories/OrderFactory.cs"], run.Result.Results.Keys.Order());
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Ef_core_mapping_changed_in_a_method_body_reanalyzes_the_db_context()
    {
        // Body-only edit, but the corpus-wide table mapping of Invoice changes (DbSet<Invoice> in another file).
        var edited = Edit("src/Data/InvoiceConfiguration.cs", "builder.ToTable(\"Bills\", \"billing\");", "builder.ToTable(\"Invoices\", \"billing\");");
        var run = await RunAsync(Corpus, edited);
        Assert.False(run.Result.IsFullAnalysis, run.Result.Explanation);
        Assert.Contains("src/Data/ShopDbContext.cs", run.Result.Results.Keys);
        run.AssertEquivalentToFullAnalysis();
        Assert.Contains(run.Merged["src/Data/ShopDbContext.cs"].Relations, r => r.Kind == RelationKinds.MapsTo && r.ToKey.Contains("billing.invoices", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Changed_base_types_and_global_usings_fall_back_to_a_full_analysis()
    {
        var run = await RunAsync(Corpus, Edit("src/Orders/OrderRepository.cs", "public class OrderRepository : IOrderRepository", "public class OrderRepository : IOrderRepository, IDisposable"));
        Assert.True(run.Result.IsFullAnalysis);
        Assert.Contains("base types", run.Result.Explanation, StringComparison.Ordinal);
        run.AssertEquivalentToFullAnalysis();

        run = await RunAsync(Corpus, Edit("src/Orders/Order.cs", "namespace MyApp.Orders;", "global using MyApp.Orders;\nnamespace MyApp.Orders;"));
        Assert.True(run.Result.IsFullAnalysis);
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Header_change_of_a_type_other_types_derive_from_is_a_full_analysis()
    {
        var run = await RunAsync(Corpus, Edit("src/Orders/OrderValidator.cs", "public interface IValidator", "[System.Obsolete] public interface IValidator"));
        Assert.True(run.Result.IsFullAnalysis);
        run.AssertEquivalentToFullAnalysis();
    }

    [Fact]
    public async Task Without_previous_state_or_change_set_everything_is_analyzed()
    {
        var analyzer = new CSharpCorpusAnalyzer();
        var files = CSharpTestCorpus.SourceFiles(Corpus);
        var noState = await analyzer.AnalyzeIncrementalAsync(CSharpTestCorpus.Context(),
            new IncrementalCorpusRequest { Files = files, ChangedPaths = [], PreviousState = null }, TestContext.Current.CancellationToken);
        Assert.True(noState.IsFullAnalysis);
        Assert.Equal(files.Count, noState.Results.Count);
        Assert.NotNull(noState.State);

        var corrupt = await analyzer.AnalyzeIncrementalAsync(CSharpTestCorpus.Context(),
            new IncrementalCorpusRequest { Files = files, ChangedPaths = [], PreviousState = "{not json" }, TestContext.Current.CancellationToken);
        Assert.True(corrupt.IsFullAnalysis);

        var unchanged = await analyzer.AnalyzeIncrementalAsync(CSharpTestCorpus.Context(),
            new IncrementalCorpusRequest { Files = files, ChangedPaths = [], PreviousState = noState.State }, TestContext.Current.CancellationToken);
        Assert.False(unchanged.IsFullAnalysis);
        Assert.Empty(unchanged.Results);
    }

    /// <summary>Differential check over the whole test corpus: every member renamed, retyped or removed, one at a time.</summary>
    [Fact]
    public async Task Every_member_edit_of_the_corpus_matches_a_full_analysis()
    {
        var ct = TestContext.Current.CancellationToken;
        var edits = new List<(string Description, (string Path, string Content)[] Files)>();
        foreach (var (path, content) in Corpus)
        {
            var root = CSharpSyntaxTree.ParseText(content, CSharpCorpusAnalyzer.ParseOptions, cancellationToken: ct).GetCompilationUnitRoot(ct);
            foreach (var member in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
            {
                var identifier = member switch
                {
                    MethodDeclarationSyntax m => m.Identifier,
                    PropertyDeclarationSyntax p => p.Identifier,
                    BaseTypeDeclarationSyntax t => t.Identifier,
                    _ => default,
                };
                if (identifier.Span.IsEmpty) continue;
                string Replace(int start, int length, string text) => content[..start] + text + content[(start + length)..];
                (string, string)[] With(string newContent) => Corpus.Select(f => f.Path == path ? (f.Path, newContent) : f).ToArray();
                edits.Add(($"rename {identifier.ValueText} in {path}", With(Replace(identifier.SpanStart, identifier.Span.Length, identifier.ValueText + "Renamed"))));
                if (member is MethodDeclarationSyntax { ParameterList.Parameters.Count: > 0 } method)
                {
                    var parameter = method.ParameterList.Parameters[0];
                    if (parameter.Type is { } type)
                        edits.Add(($"retype {parameter.Identifier.ValueText} of {identifier.ValueText} in {path}", With(Replace(type.SpanStart, type.Span.Length, "long"))));
                }
                if (member is not BaseTypeDeclarationSyntax)
                    edits.Add(($"remove {identifier.ValueText} in {path}", With(Replace(member.SpanStart, member.Span.Length, ""))));
            }
            edits.Add(($"delete {path}", Corpus.Where(f => f.Path != path).ToArray()));
        }
        Assert.True(edits.Count > 100, $"only {edits.Count} edits");
        var incremental = 0;
        foreach (var (description, files) in edits)
        {
            var run = await RunAsync(Corpus, files);
            try
            {
                run.AssertEquivalentToFullAnalysis();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new InvalidOperationException($"{description}: {ex.Message}", ex);
            }
            if (!run.Result.IsFullAnalysis) incremental++;
        }
        // Most single edits must stay incremental; base types and pattern members are the exceptions.
        Assert.True(incremental * 2 > edits.Count, $"{incremental} of {edits.Count} edits were incremental");
    }

    [Fact]
    public void Declaration_surface_ignores_bodies_comments_and_formatting()
    {
        static string Surface(string code) => string.Join("\n", CSharpChangeImpact.Collect(
            CSharpSyntaxTree.ParseText(code, CSharpCorpusAnalyzer.ParseOptions, cancellationToken: TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken).Select(d => d.Key));
        const string original = "namespace N; public class C : B { public int M(int a) { return a; } public int P => 1; int f = 2; }";
        Assert.Equal(Surface(original), Surface("namespace N;\n// comment\npublic class C : B\n{\n  public int M(int a)\n  {\n    return a * 2; // changed body\n  }\n  public int P => 42;\n  int f = 2;\n}"));
        Assert.NotEqual(Surface(original), Surface(original.Replace("int M(int a)", "int M(long a)", StringComparison.Ordinal)));
        Assert.NotEqual(Surface(original), Surface(original.Replace("int f = 2;", "int f = 3;", StringComparison.Ordinal)));
        Assert.NotEqual(Surface(original), Surface(original.Replace(": B", ": B, I", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ helpers

    private sealed record Run(IncrementalCorpusResult Result, IReadOnlyDictionary<string, DocumentAnalysis> Merged,
        IReadOnlyDictionary<string, DocumentAnalysis> Reference)
    {
        public void AssertEquivalentToFullAnalysis()
        {
            Assert.Equal(Reference.Keys.Order(), Merged.Keys.Order());
            foreach (var (path, expected) in Reference)
                Assert.True(Canonical(expected) == Canonical(Merged[path]), $"Facts of {path} differ from a full analysis ({Result.Explanation}).\nexpected:\n{Canonical(expected)}\nactual:\n{Canonical(Merged[path])}");
        }
    }

    /// <summary>Full analysis of <paramref name="before"/>, then an incremental analysis of the change to <paramref name="after"/>.</summary>
    private static async Task<Run> RunAsync((string Path, string Content)[] before, (string Path, string Content)[] after)
    {
        var analyzer = new CSharpCorpusAnalyzer();
        var context = CSharpTestCorpus.Context();
        var ct = TestContext.Current.CancellationToken;
        var initial = await analyzer.AnalyzeIncrementalAsync(context, new IncrementalCorpusRequest { Files = CSharpTestCorpus.SourceFiles(before) }, ct);
        Assert.True(initial.IsFullAnalysis);

        var old = before.ToDictionary(f => f.Path, f => f.Content, StringComparer.Ordinal);
        var now = after.ToDictionary(f => f.Path, f => f.Content, StringComparer.Ordinal);
        var changed = after.Where(f => !old.TryGetValue(f.Path, out var c) || c != f.Content).Select(f => f.Path).ToList();
        var previous = before.Where(f => !now.TryGetValue(f.Path, out var c) || c != f.Content).ToArray();
        var result = await analyzer.AnalyzeIncrementalAsync(context, new IncrementalCorpusRequest
        {
            Files = CSharpTestCorpus.SourceFiles(after),
            ChangedPaths = changed,
            PreviousVersions = CSharpTestCorpus.SourceFiles(previous),
            PreviousState = initial.State,
        }, ct);

        // What the index holds afterwards: new results replace stored facts, files without results keep theirs.
        var merged = new Dictionary<string, DocumentAnalysis>(StringComparer.Ordinal);
        foreach (var path in now.Keys)
        {
            if (result.Results.TryGetValue(path, out var fresh)) merged[path] = fresh;
            else if (!result.IsFullAnalysis && initial.Results.TryGetValue(path, out var stored)) merged[path] = stored;
            else merged[path] = new DocumentAnalysis();
        }
        var reference = await analyzer.AnalyzeAsync(context, CSharpTestCorpus.SourceFiles(after), ct);
        return new Run(result, merged, reference);
    }

    private static string Canonical(DocumentAnalysis analysis)
    {
        static string Props(IReadOnlyDictionary<string, string>? properties) =>
            properties is null ? "" : string.Join(";", properties.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
        var sb = new StringBuilder();
        foreach (var e in analysis.Entities.Select(e => $"E {e.Key} {e.Kind} {e.Name} {e.QualifiedName} {e.ContainerKey} {e.StartLine}-{e.EndLine} {e.Certainty} {e.Signature} {e.Description} {Props(e.Properties)}").Order(StringComparer.Ordinal))
            sb.AppendLine(e);
        foreach (var r in analysis.Relations.Select(r => $"R {r.FromKey} -{r.Kind}-> {r.ToKey} {r.Certainty} @{r.Line} {r.Description} {Props(r.Properties)}").Order(StringComparer.Ordinal))
            sb.AppendLine(r);
        return sb.ToString();
    }
}
