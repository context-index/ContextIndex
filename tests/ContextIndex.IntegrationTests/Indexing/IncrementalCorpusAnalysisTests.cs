// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// After a change, the C# corpus analyzer re-analyzes only the affected files; the stored facts must nevertheless equal
/// the facts of a full rebuild (changed files, their dependents and all untouched files).
/// </summary>
public sealed class IncrementalCorpusAnalysisTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly (string Path, string Content)[] Corpus =
    [
        ("Orders/Order.cs", """
            namespace Shop.Orders;

            public class Order
            {
                public int Id { get; set; }
                public string Number { get; set; } = "";
            }
            """),
        ("Orders/OrderService.cs", """
            namespace Shop.Orders;

            public sealed class OrderService
            {
                public Order Create(string number) => new Order { Number = number };

                public string Describe(Order order) => "order " + order.Number;
            }
            """),
        ("Web/OrderEndpoints.cs", """
            using Shop.Orders;

            namespace Shop.Web;

            public static class OrderEndpoints
            {
                public static string Show(string number)
                {
                    var service = new OrderService();
                    return service.Describe(service.Create(number));
                }
            }
            """),
        ("Web/Reports.cs", """
            using Shop.Orders;

            namespace Shop.Web;

            public static class Reports
            {
                public static int Total(Order order) => order.Id * 2;
            }
            """),
        ("Billing/Invoice.cs", """
            namespace Shop.Billing;

            public class Invoice
            {
                public decimal Amount { get; set; }
            }
            """),
    ];

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Incremental_csharp_analysis_stores_the_same_facts_as_a_full_rebuild(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var folder = Path.Combine(env.Root, "sources", "shop");
        // Unrelated files: an incremental analysis is only chosen when the change affects a minority of the corpus.
        var catalog = Enumerable.Range(1, 8).Select(i => ($"Catalog/Product{i}.cs",
            $"namespace Shop.Catalog;\n\npublic class Product{i}\n{{\n    public string Sku{i}() => \"P{i}\";\n}}\n"));
        foreach (var (path, content) in Corpus.Concat(catalog))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, path))!);
            await File.WriteAllTextAsync(Path.Combine(folder, path), content, Ct);
        }
        await env.CreateProjectAsync("shop", ("src", folder, SourceKind.Code));
        var first = await env.IndexAsync("shop");
        Assert.True(first.Status == IndexRunStatus.Succeeded, first.Summary + " " + first.Error);
        var before = await SnapshotAsync(env);
        Assert.Contains(before, f => f.Contains("Web/OrderEndpoints.cs|", StringComparison.Ordinal) && f.Contains("-calls->", StringComparison.Ordinal)
            && f.Contains(".describe(", StringComparison.Ordinal));

        // A method renamed without updating its caller, a body-only edit, a deleted and an added file.
        await File.WriteAllTextAsync(Path.Combine(folder, "Orders/OrderService.cs"),
            Corpus[1].Content.Replace("public string Describe(Order order)", "public string Summarize(Order order)", StringComparison.Ordinal), Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "Web/Reports.cs"),
            Corpus[3].Content.Replace("order.Id * 2", "order.Id * 3 + 1", StringComparison.Ordinal), Ct);
        File.Delete(Path.Combine(folder, "Billing/Invoice.cs"));
        await File.WriteAllTextAsync(Path.Combine(folder, "Billing/Payment.cs"),
            "namespace Shop.Billing;\n\npublic class Payment\n{\n    public Shop.Orders.Order? Order { get; set; }\n}\n", Ct);
        var second = await env.IndexAsync("shop");
        Assert.True(second.Status == IndexRunStatus.Succeeded, second.Summary + " " + second.Error);
        Assert.Equal((1, 2, 1), (second.FilesAdded, second.FilesChanged, second.FilesDeleted));
        var incremental = await SnapshotAsync(env);
        // The unchanged caller lost its call to the renamed method.
        Assert.DoesNotContain(incremental, f => f.Contains("Web/OrderEndpoints.cs|", StringComparison.Ordinal) && f.Contains("-calls->", StringComparison.Ordinal)
            && f.Contains(".describe(", StringComparison.Ordinal));
        // Only part of the corpus was analyzed again.
        Assert.True(second.RelationsExtracted < first.RelationsExtracted, $"{second.RelationsExtracted} >= {first.RelationsExtracted}");
        var state = await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexWriter>().GetMetaAsync(
            "shop", "corpus-state:csharp-roslyn:" + FolderId(env), Ct));
        Assert.False(string.IsNullOrEmpty(state));

        var rebuild = await env.IndexAsync("shop", full: true);
        Assert.True(rebuild.Status == IndexRunStatus.Succeeded, rebuild.Summary + " " + rebuild.Error);
        Assert.Equal(await SnapshotAsync(env), incremental);
    }

    private static string FolderId(TestEnvironment env)
    {
        using var scope = env.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Projects.IProjectsDb>();
        return db.SourceFolders.Single().Id.ToString("N");
    }

    /// <summary>All stored entities and relations of the project (without database ids).</summary>
    private static Task<List<string>> SnapshotAsync(TestEnvironment env) => env.WithScopeAsync(async sp =>
    {
        var reader = sp.GetRequiredService<IKnowledgeIndexReader>();
        string[] projects = ["shop"];
        var documents = await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = projects, Limit = 1000 }, Ct);
        var facts = new List<string>();
        var keys = new HashSet<string>(documents.Select(d => d.DocumentKey), StringComparer.Ordinal);
        foreach (var document in documents)
        {
            foreach (var e in await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, DocumentId = document.Id, Limit = 10_000 }, Ct))
            {
                keys.Add(e.Key);
                facts.Add($"E {e.DocumentPath}|{e.Key}|{e.Kind}|{e.Name}|{e.QualifiedName}|{e.ContainerKey}|{e.StartLine}-{e.EndLine}|{e.Certainty}|{e.Signature}|{e.Origin}|{e.PropertiesJson}");
            }
        }
        foreach (var r in await reader.GetRelationsAsync(new RelationQuery
        {
            ProjectIds = projects, Keys = keys, Direction = RelationDirection.Outgoing, MaxCertainty = Certainty.Unknown, Limit = 100_000,
        }, Ct))
        {
            facts.Add($"R {r.DocumentPath}|{r.FromKey} -{r.Kind}-> {r.ToKey}|{r.ResolvedKey}|{r.Resolution}|{r.Certainty}|{r.Line}|{r.Origin}|{r.PropertiesJson}");
        }
        facts.Sort(StringComparer.Ordinal);
        return facts;
    });
}
