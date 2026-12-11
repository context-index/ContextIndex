// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers;
using ContextIndex.Analyzers.Code;
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>Indexing of the languages handled by the generic code and configuration analyzers.</summary>
public sealed class LanguageSupportIndexingTests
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

        Write("src/orders/models.ts", "export interface Order {\n  id: string;\n}\n\nexport class OrderLine {\n  quantity = 1;\n}\n");
        Write("src/orders/service.ts", "import { Order } from './models';\nimport express from 'express';\n\n/** Places orders and computes invoice totals. */\nexport class InvoiceCalculator {\n  totalOf(order: Order): number {\n    return 42;\n  }\n}\n");
        Write("app/api.py", "from .db import session\n\nclass ShipmentTracker:\n    def track(self, parcel_id):\n        return parcel_id\n");
        Write("app/db.py", "session = None\n");
        Write("cmd/server/main.go", "package main\n\nimport \"fmt\"\n\nfunc main() {\n\tfmt.Println(\"warehouse\")\n}\n");
        Write("Dockerfile", "FROM node:20 AS build\nRUN npm ci\n");
        Write("compose.yaml", "services:\n  web:\n    image: nginx\n");
        Write("scripts/deploy", "#!/usr/bin/env bash\nrollout() {\n  echo canary\n}\n");
        Write(".env.example", "DB_HOST=localhost\n");
        // Secrets: never indexed, whatever the extension settings.
        Write(".env", "DB_PASSWORD=hunter2\n");
        Write("config/.env.production", "API_TOKEN=abc\n");
        Write("certs/server.pem", "placeholder for a private key\n");
        Write("secrets.json", "{ \"password\": \"x\" }\n");
        // Existing languages.
        Write("src/Program.cs", "namespace Shop;\npublic static class Program { public static void Main() { } }\n");
        Write("README.md", "# Shop\n");
        return root;
    }

    [Fact]
    public async Task Indexes_languages_with_kinds_symbols_resolved_imports_and_no_secrets()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var root = WriteRepository(Path.Combine(env.Root, "sources", "shop"));
        await env.CreateProjectAsync("shop", ("repo", root, SourceKind.Code));
        var run = await env.IndexAsync("shop");
        Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + " " + run.Error);

        var documents = await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexReader>()
            .ListDocumentsAsync(new DocumentListQuery { ProjectIds = ["shop"], Limit = 1000 }, Ct));
        var kinds = documents.ToDictionary(d => d.Path, d => d.Kind, StringComparer.Ordinal);
        Assert.Equal("typescript", kinds["src/orders/service.ts"]);
        Assert.Equal("python", kinds["app/api.py"]);
        Assert.Equal("go", kinds["cmd/server/main.go"]);
        Assert.Equal("dockerfile", kinds["Dockerfile"]);
        Assert.Equal("yaml", kinds["compose.yaml"]);
        Assert.Equal("shell", kinds["scripts/deploy"]);
        Assert.Equal("dotenv", kinds[".env.example"]);
        Assert.Equal("csharp", kinds["src/Program.cs"]);
        Assert.Equal("markdown", kinds["README.md"]);
        foreach (var secret in new[] { ".env", "config/.env.production", "certs/server.pem", "secrets.json" })
            Assert.DoesNotContain(secret, kinds.Keys);

        var (entities, relations) = await env.WithScopeAsync(async sp =>
        {
            var reader = sp.GetRequiredService<IKnowledgeIndexReader>();
            var found = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = ["shop"], Limit = 10_000 }, Ct);
            var keys = found.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
            var edges = await reader.GetRelationsAsync(new RelationQuery
            {
                ProjectIds = ["shop"], Keys = keys, Direction = RelationDirection.Outgoing, MaxCertainty = Certainty.Unknown, Limit = 10_000,
            }, Ct);
            return (found, edges);
        });
        Assert.Contains(entities, e => e.Key == "type:src.orders.service.invoicecalculator" && e.Kind == EntityKinds.Class && e.StartLine == 5 && e.EndLine == 9);
        Assert.Contains(entities, e => e.Key == "method:src.orders.service.invoicecalculator.totalof" && e.StartLine == 6 && e.EndLine == 8);
        Assert.Contains(entities, e => e.Key == "type:app.api.shipmenttracker");
        Assert.Contains(entities, e => e.Key == "function:cmd.server.main");
        Assert.Contains(entities, e => e.Key == "function:scripts.deploy.rollout");

        // Relative imports resolve exactly to the imported file's module; packages are external, not unresolved.
        var tsImport = Assert.Single(relations, r => r.FromKey == "library:src.orders.service" && r.ToKey == "library:src.orders.models");
        Assert.Equal("exact", tsImport.Resolution);
        Assert.Equal("external", Assert.Single(relations, r => r.ToKey == "package:npm/express" && r.Kind == RelationKinds.Imports).Resolution);
        var dbImports = relations.Where(r => r.ToKey == "library:app.db" && r.Kind == RelationKinds.Imports).ToList();
        Assert.True(dbImports.Count == 1, string.Join("; ", dbImports.Select(r => $"{r.FromKey} {r.Kind} {r.Resolution} {r.DocumentPath} {r.Line} {r.Origin}")));
        Assert.Equal("exact", dbImports[0].Resolution);
        Assert.Equal("external", Assert.Single(relations, r => r.ToKey == "package:go/fmt" && r.Kind == RelationKinds.Imports).Resolution);
        Assert.Equal("external", Assert.Single(relations, r => r.ToKey == "package:docker/node" && r.Kind == RelationKinds.Imports).Resolution);

        // Search finds the code by its words and by the declaration path.
        var search = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "invoice totals", Mode = SearchModes.Keyword }, CancellationToken.None));
        Assert.Equal("src/orders/service.ts", search.Results[0].Path);
        var tracker = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "ShipmentTracker track", Mode = SearchModes.Keyword, DocumentKinds = ["python"] }, CancellationToken.None));
        Assert.Equal("app/api.py", Assert.Single(tracker.Results).Path);

        // A second run changes nothing.
        var second = await env.IndexAsync("shop");
        Assert.Equal(0, second.FilesAdded + second.FilesChanged);
    }

    [Fact]
    public void Analyzer_fingerprints_change_only_for_the_newly_supported_files()
    {
        var all = BuiltInAnalyzers.ContentAnalyzers();
        var before = new AnalyzerRegistry(all.Where(a => a is not (GenericCodeAnalyzer or ConfigFileAnalyzer or TreeSitterCodeAnalyzer)),
            BuiltInAnalyzers.CorpusAnalyzers().Where(a => a is not TreeSitterCallGraphAnalyzer), BuiltInAnalyzers.DiagramParsers(), BuiltInAnalyzers.FragmentAnalyzers(),
            NullLogger<AnalyzerRegistry>.Instance);
        var after = new AnalyzerRegistry(all, BuiltInAnalyzers.CorpusAnalyzers(), BuiltInAnalyzers.DiagramParsers(), BuiltInAnalyzers.FragmentAnalyzers(),
            NullLogger<AnalyzerRegistry>.Instance);
        static SourceFileDescriptor File(string path) => new(path, System.IO.Path.GetExtension(path), 100, SourceKind.Mixed);
        // Dedicated formats keep their fingerprint: existing documents are not re-analyzed.
        foreach (var path in new[] { "a.cs", "a.dart", "a.sql", "a.md", "a.txt", "a.html", "a.svg", "a.mmd" })
            Assert.Equal(before.FingerprintFor(File(path)), after.FingerprintFor(File(path)));
        // Files that only had the default paragraph chunks are analyzed once more (e.g. extensions added by administrators earlier).
        foreach (var path in new[] { "a.ts", "a.py", "a.go", "a.yaml", "Dockerfile", "CMakeLists.txt" })
            Assert.NotEqual(before.FingerprintFor(File(path)), after.FingerprintFor(File(path)));
    }

    [Fact]
    public async Task Settings_saved_by_an_earlier_version_get_the_new_defaults_once()
    {
        await using var env = await TestEnvironment.CreateAsync();
        // A settings row as an earlier version stored it: no DefaultsRevision, the old extension list, an administrator's exclusion.
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>();
            db.Settings.Add(new SettingEntry
            {
                Key = "system",
                Value = "{\"codeExtensions\":[\".cs\",\".sql\",\".dart\"],\"globalExcludePatterns\":[\".git/\",\"legacy/\"],\"defaultIntervalMinutes\":45}",
            });
            await db.SaveChangesAsync(Ct);
            return 0;
        });
        var settings = await FreshStore(env).GetAsync(Ct);
        Assert.Equal(SystemSettings.CurrentDefaultsRevision, settings.DefaultsRevision);
        Assert.Contains(".ts", settings.CodeExtensions);
        Assert.Contains(".cs", settings.CodeExtensions);
        Assert.Contains("legacy/", settings.GlobalExcludePatterns);
        Assert.Contains("__pycache__/", settings.GlobalExcludePatterns);
        Assert.Equal(45, settings.DefaultIntervalMinutes);

        // What the administrator saves afterwards is kept as is: removed extensions do not come back.
        settings.CodeExtensions.Remove(".ts");
        await FreshStore(env).SaveAsync(settings, "admin", Ct);
        var reloaded = await FreshStore(env).GetAsync(Ct);
        Assert.DoesNotContain(".ts", reloaded.CodeExtensions);
        Assert.Contains(".py", reloaded.CodeExtensions);
    }

    /// <summary>A store without the in-memory cache of the shared one.</summary>
    private static ContextIndex.Infrastructure.Settings.SettingsStore FreshStore(TestEnvironment env) =>
        new(env.Services.GetRequiredService<IServiceScopeFactory>());
}
