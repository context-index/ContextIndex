// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// Multi-project workload benchmark (indexing throughput, single- and cross-project search latency, impact analysis,
/// memory). Not part of the regular test run: it only executes when <c>CONTEXTINDEX_BENCHMARK</c> lists the project
/// counts to measure (for example <c>1,10,30,50</c>). Optional variables: <c>CONTEXTINDEX_BENCHMARK_OUT</c> (a file the
/// Markdown table is appended to), <c>CONTEXTINDEX_BENCHMARK_LAYOUT</c> (a label plus configuration overrides
/// <c>label;Key=Value;Key=Value</c>) and <c>CONTEXTINDEX_BENCHMARK_DATABASE</c> (<c>PostgreSql</c> for a PostgreSQL management database).
/// Embeddings use the deterministic hash provider: the benchmark measures storage and retrieval, not model inference.
/// </summary>
public sealed class MultiProjectBenchmark(ITestOutputHelper output)
{
    private const int DocsPerProject = 24;
    private const int CodeFilesPerProject = 10;
    private const int Queries = 25;

    private static readonly string[] Words =
    [
        "order", "invoice", "customer", "shipment", "payment", "warehouse", "catalog", "pricing", "discount", "tax", "refund", "ledger",
        "audit", "report", "account", "session", "token", "cache", "queue", "retry", "timeout", "schema", "migration", "index",
    ];

    [Fact]
    public async Task Multi_project_workload()
    {
        var counts = Environment.GetEnvironmentVariable("CONTEXTINDEX_BENCHMARK");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(counts), "Set CONTEXTINDEX_BENCHMARK=1,10,30 to run the multi-project benchmark.");
        var layout = ParseLayout(Environment.GetEnvironmentVariable("CONTEXTINDEX_BENCHMARK_LAYOUT"));
        var database = string.Equals(Environment.GetEnvironmentVariable("CONTEXTINDEX_BENCHMARK_DATABASE"), "PostgreSql", StringComparison.OrdinalIgnoreCase)
            ? TestDatabase.PostgreSql : TestDatabase.Sqlite;
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"### {layout.Label} (management: {database}, {DateTimeOffset.Now:yyyy-MM-dd HH:mm})");
        report.AppendLine();
        report.AppendLine("| Projects | Index total s | Files/s | Chunks/s | Embed chunks/s | Search p50 ms | Search p95 ms | Cross p50 ms | Cross p95 ms | Impact p50 ms | Impact (one project) p50 ms | Managed MB | Working set MB |");
        report.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var n in counts!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse))
        {
            var row = await RunAsync(n, layout.Settings, database);
            report.AppendLine(row);
            output.WriteLine(row);
        }
        var text = report.ToString();
        output.WriteLine(text);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_BENCHMARK_OUT") is { Length: > 0 } file) await File.AppendAllTextAsync(file, text + Environment.NewLine);
    }

    private static (string Label, Dictionary<string, string?> Settings) ParseLayout(string? value)
    {
        var settings = new Dictionary<string, string?>();
        if (string.IsNullOrWhiteSpace(value)) return ("default", settings);
        var parts = value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts.Skip(1))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0) settings[part[..eq]] = part[(eq + 1)..];
        }
        return (parts[0], settings);
    }

    private static async Task<string> RunAsync(int projectCount, Dictionary<string, string?> settings, TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database, settingsOverrides: settings);
        await ConfigureStorageAsync(env);
        try
        {
            return await MeasureAsync(env, projectCount);
        }
        finally
        {
            await DropPostgresProjectDatabasesAsync(env);
        }
    }

    /// <summary>Removes the PostgreSQL project databases the run provisioned.</summary>
    internal static async Task DropPostgresProjectDatabasesAsync(TestEnvironment env)
    {
        using var scope = env.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var databases = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().ProjectDatabases
                .Where(d => d.Provider == ContextIndex.Core.Storage.StorageProviderKind.PostgreSql));
        if (databases.Count == 0) return;
        var connectors = sp.GetRequiredService<ContextIndex.Infrastructure.Storage.DatabaseConnectorService>();
        var settings = await connectors.GetSettingsAsync(ContextIndex.Infrastructure.Storage.ConnectorTypes.PostgreSql, CancellationToken.None);
        if (settings is null) return;
        var pool = env.Services.GetRequiredService<ContextIndex.Infrastructure.Storage.KnowledgeStorePool>();
        foreach (var database in databases)
        {
            await pool.CloseAsync(database.Id);
            await connectors.Driver(ContextIndex.Infrastructure.Storage.ConnectorTypes.PostgreSql).DropDatabaseAsync(settings, database.Location, CancellationToken.None);
        }
    }

    private static async Task<string> MeasureAsync(TestEnvironment env, int projectCount)
    {
        var ids = Enumerable.Range(0, projectCount).Select(i => $"bench-{i:D2}").ToList();
        for (var i = 0; i < ids.Count; i++)
        {
            var folder = Path.Combine(env.Root, "sources", ids[i]);
            WriteCorpus(folder, i);
            using var scope = env.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
            {
                Id = ids[i], Name = ids[i], IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "src", Path = folder, Kind = SourceKind.Mixed, GitMode = GitMode.None }],
                Links = i > 0 ? [new ProjectLink { LinkedProjectId = ids[i - 1], Kind = ProjectLinkKind.DependsOn }] : [],
            });
        }

        long files = 0, chunks = 0, embedded = 0, embedMs = 0;
        var indexing = Stopwatch.StartNew();
        foreach (var id in ids)
        {
            var run = await env.IndexAsync(id);
            files += run.FilesAdded + run.FilesChanged;
            chunks += run.ChunksWritten;
            embedded += run.ChunksEmbedded;
            embedMs += run.EmbedMs;
        }
        indexing.Stop();

        var single = new List<double>();
        var cross = new List<double>();
        var impact = new List<double>();
        var localImpact = new List<double>();
        for (var q = 0; q < Queries; q++)
        {
            var query = $"{Words[q % Words.Length]} {Words[(q * 7 + 3) % Words.Length]} service";
            single.Add(await TimeAsync(env, sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = query, Projects = [ids[q % ids.Count]] }, CancellationToken.None)));
            cross.Add(await TimeAsync(env, sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = query, Projects = ids }, CancellationToken.None)));
            if (q < 10)
                impact.Add(await TimeAsync(env, sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
                    new ImpactRequest { Key = "table:bench.orders", Depth = 3, MaxNodes = 300 }, CancellationToken.None)));
            // A class that only its own project contains (the usual case): databases without the key are skipped.
            if (q < 10)
                localImpact.Add(await TimeAsync(env, sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
                    new ImpactRequest { Key = $"type:bench.p{q % projectCount}.service{q % projectCount}x3", Depth = 3, MaxNodes = 300 }, CancellationToken.None)));
        }

        var managed = GC.GetTotalMemory(forceFullCollection: true) / 1024.0 / 1024.0;
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingSet = process.WorkingSet64 / 1024.0 / 1024.0;
        var seconds = indexing.Elapsed.TotalSeconds;
        return string.Create(CultureInfo.InvariantCulture,
            $"| {projectCount} | {seconds:F1} | {files / seconds:F1} | {chunks / seconds:F0} | {(embedMs > 0 ? embedded * 1000.0 / embedMs : 0):F0} | " +
            $"{Percentile(single, 50):F1} | {Percentile(single, 95):F1} | {Percentile(cross, 50):F1} | {Percentile(cross, 95):F1} | " +
            $"{Percentile(impact, 50):F1} | {Percentile(localImpact, 50):F1} | {managed:F0} | {workingSet:F0} |");
    }

    /// <summary>
    /// CONTEXTINDEX_BENCHMARK_STORAGE: sqlite (default), shared (compatibility mode, needs AllowSharedStorage) or postgresql (with
    /// CONTEXTINDEX_BENCHMARK_CONNECTOR, a PostgreSQL connection string used as the connector profile).
    /// </summary>
    private static async Task ConfigureStorageAsync(TestEnvironment env)
    {
        var storage = Environment.GetEnvironmentVariable("CONTEXTINDEX_BENCHMARK_STORAGE") ?? "sqlite";
        using var scope = env.Services.CreateScope();
        var sp = scope.ServiceProvider;
        if (storage == "postgresql")
        {
            var builder = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CONTEXTINDEX_BENCHMARK_CONNECTOR"));
            await sp.GetRequiredService<ContextIndex.Infrastructure.Storage.DatabaseConnectorService>().CreateAsync(TestEnvironment.Admin, ContextIndex.Infrastructure.Storage.ConnectorTypes.PostgreSql,
                new ContextIndex.Infrastructure.Storage.DatabaseConnectorRequest
                {
                    Host = builder.Host, Port = builder.Port, Username = builder.Username, Password = builder.Password ?? "trust",
                    SslMode = ContextIndex.Infrastructure.Storage.ConnectorSslModes.Prefer,
                }, CancellationToken.None);
        }
        await sp.GetRequiredService<ContextIndex.Infrastructure.Storage.ProjectStorageSettings>().SaveDefaultsAsync(
            new ContextIndex.Infrastructure.Storage.ProjectStorageDefaults { DefaultProvider = storage }, "benchmark", CancellationToken.None);
    }

    /// <summary>New projects of <paramref name="env"/> get PostgreSQL project databases on the server of <paramref name="connectionString"/>.</summary>
    internal static async Task UsePostgresProjectStorageAsync(TestEnvironment env, string connectionString)
    {
        using var scope = env.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        await sp.GetRequiredService<ContextIndex.Infrastructure.Storage.DatabaseConnectorService>().CreateAsync(TestEnvironment.Admin, ContextIndex.Infrastructure.Storage.ConnectorTypes.PostgreSql,
            new ContextIndex.Infrastructure.Storage.DatabaseConnectorRequest
            {
                Host = builder.Host, Port = builder.Port, Username = builder.Username, Password = builder.Password ?? "trust",
                SslMode = ContextIndex.Infrastructure.Storage.ConnectorSslModes.Prefer,
            }, CancellationToken.None);
        await sp.GetRequiredService<ContextIndex.Infrastructure.Storage.ProjectStorageSettings>().SaveDefaultsAsync(
            new ContextIndex.Infrastructure.Storage.ProjectStorageDefaults { DefaultProvider = "postgresql" }, "test", CancellationToken.None);
    }

    private static async Task<double> TimeAsync<T>(TestEnvironment env, Func<IServiceProvider, Task<T>> action)
    {
        using var scope = env.Services.CreateScope();
        var stopwatch = Stopwatch.StartNew();
        await action(scope.ServiceProvider);
        return stopwatch.Elapsed.TotalMilliseconds;
    }

    private static double Percentile(List<double> values, int percentile)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToList();
        var index = (int)Math.Ceiling(percentile / 100.0 * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    /// <summary>Markdown documentation, C# services and one SQL schema per project; every project references the shared orders table.</summary>
    internal static void WriteCorpus(string folder, int seed)
    {
        var random = new Random(seed * 7919 + 17);
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        Directory.CreateDirectory(Path.Combine(folder, "code"));
        for (var d = 0; d < DocsPerProject; d++)
        {
            var text = new StringBuilder();
            text.AppendLine(CultureInfo.InvariantCulture, $"# {d + 1} {Title(random)} guide");
            for (var s = 0; s < 4; s++)
            {
                text.AppendLine();
                text.AppendLine(CultureInfo.InvariantCulture, $"## {d + 1}.{s + 1} {Title(random)}");
                text.AppendLine();
                for (var p = 0; p < 3; p++) text.AppendLine(Sentence(random, 30));
                if (s == 1) text.AppendLine(CultureInfo.InvariantCulture, $"The `Service{seed}x{d % CodeFilesPerProject}` reads the `bench.orders` table.");
            }
            File.WriteAllText(Path.Combine(folder, "docs", $"guide-{d:D2}.md"), text.ToString());
        }
        for (var c = 0; c < CodeFilesPerProject; c++)
        {
            var next = (c + 1) % CodeFilesPerProject;
            File.WriteAllText(Path.Combine(folder, "code", $"Service{seed}x{c}.cs"), $$"""
                namespace Bench.P{{seed}};

                /// <summary>{{Sentence(random, 12)}}</summary>
                public sealed class Service{{seed}}x{{c}}
                {
                    private readonly Service{{seed}}x{{next}} next = null!;

                    public int Process(int value) => next.Process(value + {{c}});

                    public string Query() => "SELECT id, total FROM bench.orders WHERE id = @id";
                }
                """);
        }
        File.WriteAllText(Path.Combine(folder, "code", "schema.sql"), $"""
            CREATE TABLE bench.orders (id int PRIMARY KEY, total decimal(10,2));
            CREATE TABLE bench.order_lines_{seed} (id int PRIMARY KEY, order_id int REFERENCES bench.orders(id));
            CREATE VIEW bench.open_orders_{seed} AS SELECT id FROM bench.orders WHERE total > 0;
            """);
    }

    private static string Title(Random random) => string.Join(' ', Enumerable.Range(0, 3).Select(_ => Words[random.Next(Words.Length)]));

    private static string Sentence(Random random, int words) =>
        string.Join(' ', Enumerable.Range(0, words).Select(_ => random.NextDouble() < 0.6 ? Words[random.Next(Words.Length)] : "term" + random.Next(4000))) + ".";
}
