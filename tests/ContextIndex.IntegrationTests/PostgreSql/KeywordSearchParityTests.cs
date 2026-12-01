// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Indexing.Pipeline;
using Dapper;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// The same 4,000 chunks (prose, code identifiers, dotted names, paths, German/French/Polish/Russian/Japanese words) in a SQLite and
/// a PostgreSQL knowledge store, written through the stores like the indexer writes them (search text from
/// <see cref="DocumentBuilder.BuildSearchText"/>).
/// </summary>
public sealed class KeywordParityCorpus : IAsyncLifetime
{
    public const int Documents = 400, ChunksPerDocument = 10;
    public const string Project = "parity";

    private readonly PostgresTestDatabase postgres = new();
    private readonly string directory = TestPaths.NewTempDirectory("ci-kw-parity-");

    public string PostgresConnectionString => postgres.ConnectionString!;
    public SqliteKnowledgeStore Sqlite { get; private set; } = null!;
    public PostgresKnowledgeStore Postgres { get; private set; } = null!;

    /// <summary>Document index by document id, per engine.</summary>
    public Dictionary<long, int> SqliteDocuments { get; } = [];
    public Dictionary<long, int> PostgresDocuments { get; } = [];

    public async ValueTask InitializeAsync()
    {
        if (!PostgresTestDatabase.IsConfigured) return;
        await postgres.InitializeAsync();
        Postgres = await postgres.CreateStoreAsync();
        Sqlite = new SqliteKnowledgeStore(new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "knowledge.db") }.ToString());
        await Sqlite.InitializeAsync(CancellationToken.None);
        var sourceId = Guid.NewGuid();
        for (var d = 0; d < Documents; d++)
        {
            var document = Document(d, sourceId);
            SqliteDocuments[await Sqlite.UpsertDocumentAsync(document, CancellationToken.None)] = d;
            PostgresDocuments[await Postgres.UpsertDocumentAsync(document, CancellationToken.None)] = d;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!PostgresTestDatabase.IsConfigured) return;
        await Sqlite.DisposeAsync();
        await Postgres.DisposeAsync();
        await postgres.DisposeAsync();
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(directory);
    }

    private static readonly string[] Common =
        ["the", "of", "and", "to", "in", "is", "for", "with", "data", "value", "order", "der", "die", "und", "le", "la"];
    private static readonly string[] Words =
    [
        "invoice", "payment", "customer", "inventory", "warehouse", "shipment", "refund", "discount", "catalog", "supplier", "account",
        "ledger", "audit", "trigger", "schema", "migration", "index", "query", "cache", "token", "session", "tenant", "billing", "report",
        "export", "import", "queue", "worker", "retry", "timeout", "deadline", "workflow", "approval", "status", "closed", "pending",
        "Bestellung", "Rechnung", "Lieferung", "Kunde", "Lager", "Zahlung", "commande", "facture", "livraison", "client", "entrepôt",
    ];
    private static readonly string[] Identifiers =
    [
        "OrderRepository", "CustomerId", "customer_id", "System.Text.Json", "JsonSerializer.Deserialize", "src/app/orders/OrderRepository.cs",
        "IOrderService", "HttpClient", "usp_CloseOrder", "TR_Orders_Audit", "order-workflow", "v2.3.1", "user@mail.com", "List<string>",
        "Dictionary<string, int>", "getHTTPResponse", "XMLParser", "__init__", "snake_case_name", "kebab-case-name", "https://example.com/api/orders",
    ];
    private static readonly string[] Multilingual =
        ["Müller", "Größe", "Straße", "Café", "élève", "naïve", "Ærø", "Łódź", "Привет", "東京都", "İstanbul", "garçon", "ÄRGER", "Ñandú"];

    private static DocumentWrite Document(int d, Guid sourceId)
    {
        var random = new Random(4711 + d);
        var path = d % 3 == 0 ? $"docs/area{d % 7}/Guide{d}.md" : $"src/area{d % 7}/Service{d}.cs";
        var title = $"Document {d}";
        var chunks = new List<ChunkWrite>();
        var content = new StringBuilder();
        for (var c = 0; c < ChunksPerDocument; c++)
        {
            var words = new List<string>();
            var length = 25 + random.Next(60);
            for (var w = 0; w < length; w++)
            {
                var roll = random.NextDouble();
                words.Add(roll < 0.45 ? Common[random.Next(Common.Length)]
                    : roll < 0.75 ? Words[(int)Math.Pow(Words.Length, random.NextDouble())]
                    : roll < 0.85 ? Identifiers[(int)Math.Pow(Identifiers.Length, random.NextDouble())]
                    : roll < 0.92 ? Multilingual[random.Next(Multilingual.Length)]
                    : "term" + ((int)Math.Pow(5000, random.NextDouble())).ToString(CultureInfo.InvariantCulture));
            }
            var text = string.Join(' ', words);
            var heading = $"{title} > Part {c}";
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(d + "/" + c + "/" + text)));
            chunks.Add(new ChunkWrite(c, c * 10 + 1, c * 10 + 10, text, DocumentBuilder.BuildSearchText(title, heading, text, c == 0 ? path : null),
                hash, heading, Math.Max(1, text.Length / 4)));
            content.AppendLine(text);
        }
        return new DocumentWrite
        {
            ProjectId = Project, SourceId = sourceId, SourceName = "src", Path = path, DocumentKey = $"doc:{Project}/{d}", Title = title,
            Kind = path.EndsWith(".md", StringComparison.Ordinal) ? "markdown" : "csharp", Content = content.ToString(), ContentHash = "c" + d,
            LineCount = ChunksPerDocument * 10, AnalyzerFingerprint = "parity", Chunks = chunks,
        };
    }
}

/// <summary>
/// PostgreSQL keyword search ranks like SQLite's FTS5 (same tokens, same BM25): identical top results and scores on the same chunks,
/// in keyword and hybrid mode through the search service, and latency on a few thousand chunks.
/// </summary>
public sealed class KeywordSearchParityTests(KeywordParityCorpus corpus) : IClassFixture<KeywordParityCorpus>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static KnowledgeFilter Filter => new() { ProjectIds = [KeywordParityCorpus.Project] };

    public static TheoryData<string> Queries =>
    [
        "OrderRepository", "customer_id", "CustomerId", "System.Text.Json", "json", "Deserialize", "orders audit trigger", "usp_CloseOrder",
        "Müller", "muller", "MÜLLER strasse", "Straße", "cafe", "élève eleve", "Привет", "東京都", "istanbul", "v2.3.1", "user mail",
        "List<string>", "XMLParser", "getHTTPResponse", "http response", "init", "the order of data", "invoice payment refund", "Rechnung Zahlung",
        "facture entrepot", "term17 term230", "approval workflow pending", "kebab case", "guide area3", "service43", "guide42",
    ];

    [PostgresTheory]
    [MemberData(nameof(Queries))]
    public async Task Keyword_rankings_and_scores_equal_sqlite_on_the_same_chunks(string query)
    {
        foreach (var limit in new[] { 10, 60 })
        {
            var expected = await RankingAsync(corpus.Sqlite, corpus.SqliteDocuments, query, limit);
            var actual = await RankingAsync(corpus.Postgres, corpus.PostgresDocuments, query, limit);
            Assert.True(expected.Count > 0, $"'{query}' finds nothing on SQLite");
            Assert.Equal(expected.Select(e => e.Chunk), actual.Select(a => a.Chunk));
            for (var i = 0; i < expected.Count; i++)
                Assert.True(Math.Abs(expected[i].Score - actual[i].Score) <= 1e-6 * Math.Max(1, Math.Abs(expected[i].Score)),
                    $"'{query}' #{i + 1} {expected[i].Chunk}: SQLite {expected[i].Score:R}, PostgreSQL {actual[i].Score:R}");
        }
    }

    [PostgresFact]
    public async Task Corpus_statistics_for_cross_database_rescoring_equal_sqlite()
    {
        var request = new KeywordSearchRequest("Müller OrderRepository order", Filter, 20);
        var sqlite = await corpus.Sqlite.KeywordSearchWithCorpusStatisticsAsync(request, Ct);
        var postgres = await corpus.Postgres.KeywordSearchWithCorpusStatisticsAsync(request, Ct);
        Assert.Equal(sqlite.Rows, postgres.Rows);
        Assert.Equal(sqlite.TermRows, postgres.TermRows);
        Assert.Equal(KeywordLengthNormalization.Bm25, postgres.Normalization);
        Assert.Equal(sqlite.TotalLength, postgres.TotalLength, 6);
        for (var i = 0; i < sqlite.Hits.Count; i++)
        {
            Assert.Equal(sqlite.Hits[i].Length, postgres.Hits[i].Length);
            for (var t = 0; t < sqlite.Hits[i].TermWeights.Count; t++)
                Assert.Equal(sqlite.Hits[i].TermWeights[t], postgres.Hits[i].TermWeights[t], 9);
        }
    }

    [PostgresFact]
    public async Task Keyword_search_latency_on_a_few_thousand_chunks()
    {
        var queries = Queries.Select(q => (string)q.Data).ToList();
        var lines = new List<string>();
        // Steady state after indexing: autovacuum merges the GIN indexes' pending entries (otherwise every search scans the fresh
        // insertions linearly) and refreshes the statistics.
        await using (var connection = new NpgsqlConnection(corpus.PostgresConnectionString))
            await connection.ExecuteAsync("VACUUM (ANALYZE) kn_chunks");
        foreach (var (name, store) in new (string, IKnowledgeStore)[] { ("SQLite", corpus.Sqlite), ("PostgreSQL", corpus.Postgres) })
        {
            foreach (var query in queries) await store.KeywordSearchAsync(new KeywordSearchRequest(query, Filter, 60), Ct); // warm-up
            var timings = new List<double>();
            for (var round = 0; round < 5; round++)
            {
                foreach (var query in queries)
                {
                    var watch = Stopwatch.StartNew();
                    await store.KeywordSearchAsync(new KeywordSearchRequest(query, Filter, 60), Ct);
                    timings.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
            timings.Sort();
            var p50 = timings[timings.Count / 2];
            var p95 = timings[(int)Math.Ceiling(timings.Count * 0.95) - 1];
            lines.Add(FormattableString.Invariant($"{name}: {KeywordParityCorpus.Documents * KeywordParityCorpus.ChunksPerDocument} chunks, {timings.Count} keyword searches (limit 60): p50 {p50:0.0} ms, p95 {p95:0.0} ms, max {timings[^1]:0.0} ms"));
            Assert.True(p95 < 1_000, lines[^1]);
        }
        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
            await File.WriteAllLinesAsync(Path.Combine(reports, "keyword-latency.txt"), lines, Ct);
    }

    private static async Task<List<(string Chunk, double Score)>> RankingAsync(IKnowledgeStore store, Dictionary<long, int> documents, string query, int limit)
    {
        var hits = await store.KeywordSearchAsync(new KeywordSearchRequest(query, Filter, limit), Ct);
        var chunks = (await store.GetChunksAsync(hits.Select(h => h.ChunkId).ToList(), Ct)).ToDictionary(c => c.Id);
        return hits.Select(h => ($"doc{documents[h.DocumentId]}#{chunks[h.ChunkId].Ordinal}", h.Score)).ToList();
    }
}

/// <summary>A theory that is skipped unless <c>CONTEXTINDEX_TEST_POSTGRES</c> is set.</summary>
public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute([System.Runtime.CompilerServices.CallerFilePath] string? sourceFilePath = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = PostgresTestDatabase.SkipReason;
        SkipUnless = nameof(PostgresTestDatabase.IsConfigured);
        SkipType = typeof(PostgresTestDatabase);
    }
}
