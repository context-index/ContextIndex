// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.IntegrationTests.Upgrades;

/// <summary>
/// Knowledge schema versions (<c>kn_meta.schema_version</c>) of project databases and the shared tables: newer and invalid versions
/// are refused without touching the database, and upgrades (exercised with a test step on version-1 databases, and with the real
/// version-2 step) run only where allowed, after a verified SQLite backup, once under concurrency, and atomically.
/// </summary>
public sealed class KnowledgeSchemaUpgradeTests : IDisposable
{
    private readonly string root = TestPaths.NewTempDirectory("ci-kschema-");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(root);
    }

    private static readonly KnowledgeSchemaStep TestStep = new(1,
        "CREATE TABLE kn_upgrade_probe (value INTEGER NOT NULL); INSERT INTO kn_upgrade_probe (value) SELECT COUNT(*) FROM kn_documents;");

    private static readonly KnowledgeSchemaPolicy Upgrade = new(AllowUpgrade: true, AllowUpgradeWithoutBackup: false);

    /// <summary>The knowledge schema version of this build, as stored in <c>kn_meta</c>.</summary>
    private static readonly string Current = KnowledgeSchemaVersion.Current.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A build that only knows version 1 (creates version-1 databases, refuses newer ones).</summary>
    private static SqliteKnowledgeSchemaManager SqliteVersion1 => new([]);
    private static PostgresKnowledgeSchemaManager PostgresVersion1 => new([]);

    private async Task<(string File, string ConnectionString)> PopulatedVersion1Async(string name = "project.db")
    {
        var file = Path.Combine(root, "projects", name);
        var connectionString = ProjectDatabaseLocator.SqliteConnectionString(file);
        await using (var store = new SqliteKnowledgeStore(connectionString) { SchemaManager = SqliteVersion1 }) await store.InitializeAsync(CancellationToken.None);
        await using var connection = new SqliteConnection(connectionString);
        await connection.ExecuteAsync("""
            INSERT INTO kn_documents (project_id, source_id, source_name, path, document_key, title, kind, content, content_hash, size_bytes,
                line_count, uncommitted, scope, analyzer_fingerprint, analysis_status, indexed_at)
            VALUES ('p', '00000000-0000-0000-0000-000000000001', 'docs', 'a.md', 'p/docs/a.md', 'A', 'markdown', 'alpha', 'h', 5, 1, 0, 'Local', 'f', 'ok', 1);
            """);
        return (file, connectionString);
    }

    private static async Task<string?> VersionAsync(string connectionString)
    {
        await using var connection = new SqliteConnection(connectionString);
        return await connection.ExecuteScalarAsync<string?>("SELECT value FROM kn_meta WHERE key = 'schema_version'");
    }

    private static async Task<long> ProbeTablesAsync(string connectionString)
    {
        await using var connection = new SqliteConnection(connectionString);
        return await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'kn_upgrade_probe'");
    }

    [Fact]
    public async Task New_databases_get_the_current_version_and_existing_ones_are_repaired_not_upgraded()
    {
        var (_, cs) = await PopulatedVersion1Async();
        Assert.Equal("1", await VersionAsync(cs));
        // Interrupted creation: the version row is missing; checking repairs the version-1 schema in place.
        await using (var connection = new SqliteConnection(cs)) await connection.ExecuteAsync("DELETE FROM kn_meta WHERE key = 'schema_version'; DROP INDEX ix_kn_chunks_hash;");
        await using (var store = new SqliteKnowledgeStore(cs) { SchemaManager = SqliteVersion1 }) await store.InitializeAsync(CancellationToken.None);
        Assert.Equal("1", await VersionAsync(cs));
        await using (var connection = new SqliteConnection(cs))
            Assert.Equal(1L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'ix_kn_chunks_hash'"));
    }

    [Theory]
    [InlineData("99", "newer ContextIndex version")]
    [InlineData("abc", "invalid schema version metadata")]
    [InlineData("0", "invalid schema version metadata")]
    public async Task Newer_or_invalid_versions_are_refused_and_the_database_is_not_modified(string version, string expected)
    {
        var (file, cs) = await PopulatedVersion1Async();
        await using (var connection = new SqliteConnection(cs)) await connection.ExecuteAsync("UPDATE kn_meta SET value = @version WHERE key = 'schema_version'", new { version });
        await using var store = new SqliteKnowledgeStore(cs);
        var error = await Assert.ThrowsAsync<KnowledgeSchemaException>(() => store.EnsureSchemaAsync(Upgrade, CancellationToken.None));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.Equal(version, await VersionAsync(cs));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!, "backups")));
    }

    [Fact]
    public async Task An_older_database_is_upgraded_once_with_a_verified_backup_where_upgrades_are_allowed()
    {
        var (file, cs) = await PopulatedVersion1Async();
        var manager = new SqliteKnowledgeSchemaManager([TestStep]);
        await using var store = new SqliteKnowledgeStore(cs) { SchemaManager = manager };

        // CLI commands and the stdio MCP server only check versions.
        var refused = await Assert.ThrowsAsync<KnowledgeSchemaException>(() => store.EnsureSchemaAsync(KnowledgeSchemaPolicy.NoUpgrades, CancellationToken.None));
        Assert.Contains("needs an upgrade to version 2", refused.Message, StringComparison.Ordinal);
        Assert.Equal("1", await VersionAsync(cs));

        await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
        Assert.Equal("2", await VersionAsync(cs));
        await using (var connection = new SqliteConnection(cs))
            Assert.Equal(1L, await connection.ExecuteScalarAsync<long>("SELECT value FROM kn_upgrade_probe"));
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(file)!, "backups")));
        Assert.Contains(".v1.", Path.GetFileName(backup), StringComparison.Ordinal);
        await using (var copy = new SqliteConnection($"Data Source={backup};Mode=ReadOnly;Pooling=False"))
        {
            Assert.Equal("ok", await copy.ExecuteScalarAsync<string>("PRAGMA integrity_check"));
            Assert.Equal("1", await copy.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
            Assert.Equal(1L, await copy.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_documents"));
        }

        // Idempotent: nothing happens the second time.
        await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
        Assert.Single(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(file)!, "backups")));
        // A build that only knows version 1 refuses the upgraded database (downgrade protection).
        await using var older = new SqliteKnowledgeStore(cs) { SchemaManager = SqliteVersion1 };
        await Assert.ThrowsAsync<KnowledgeSchemaException>(() => older.EnsureSchemaAsync(Upgrade, CancellationToken.None));
    }

    [Fact]
    public async Task Concurrent_upgrades_apply_the_step_exactly_once()
    {
        var (_, cs) = await PopulatedVersion1Async();
        var stores = Enumerable.Range(0, 4).Select(_ => new SqliteKnowledgeStore(cs) { SchemaManager = new SqliteKnowledgeSchemaManager([TestStep]) }).ToList();
        await Task.WhenAll(stores.Select(s => Task.Run(() => s.EnsureSchemaAsync(Upgrade, CancellationToken.None))));
        foreach (var store in stores) await store.DisposeAsync();
        Assert.Equal("2", await VersionAsync(cs));
        await using var connection = new SqliteConnection(cs);
        Assert.Equal(1L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_upgrade_probe"));
    }

    [Fact]
    public async Task An_interrupted_upgrade_leaves_the_previous_version_intact()
    {
        var (_, cs) = await PopulatedVersion1Async();
        var manager = new SqliteKnowledgeSchemaManager([TestStep]) { BeforeCommitForTesting = () => throw new IOException("simulated crash") };
        await using var store = new SqliteKnowledgeStore(cs) { SchemaManager = manager };
        var error = await Assert.ThrowsAsync<KnowledgeSchemaException>(() => store.EnsureSchemaAsync(Upgrade, CancellationToken.None));
        Assert.Contains("left at its previous schema version", error.Message, StringComparison.Ordinal);
        Assert.Equal("1", await VersionAsync(cs));
        Assert.Equal(0L, await ProbeTablesAsync(cs));
        manager.BeforeCommitForTesting = null;
        await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
        Assert.Equal("2", await VersionAsync(cs));
    }

    [Fact]
    public async Task A_project_database_from_a_newer_version_makes_only_that_project_unavailable()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var docs = Path.Combine(env.Root, "sources", "docs");
        Directory.CreateDirectory(docs);
        await File.WriteAllTextAsync(Path.Combine(docs, "guide.md"), "# Guide\n\nVersion checks protect knowledge databases.\n");
        await env.CreateProjectAsync("guarded", ("docs", docs, Core.Projects.SourceKind.Documentation));
        await env.IndexAsync("guarded");
        var file = Assert.Single(Directory.GetFiles(Path.Combine(env.DataDirectory, "projects"), "*.db"));
        await using (var connection = new SqliteConnection($"Data Source={file};Pooling=False"))
            await connection.ExecuteAsync("UPDATE kn_meta SET value = '7' WHERE key = 'schema_version'");

        // Another process (a fresh composition) opens the project database for the first time.
        await using var other = UpgradeTestHost.Create(env.DataDirectory);
        using var scope = other.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "knowledge", Mode = SearchModes.Keyword, Projects = ["guarded"] }, CancellationToken.None);
        var failed = Assert.Single(result.FailedProjects);
        Assert.Equal("guarded", failed.ProjectId);
        await using (var connection = new SqliteConnection($"Data Source={file};Pooling=False"))
            Assert.Equal("7", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
    }

    // ---------------------------------------------------------------- PostgreSQL

    private static async Task<(string Database, string ConnectionString)> PostgresDatabaseAsync()
    {
        var server = PostgresTestDatabase.ServerConnectionString!;
        var name = "ci_kschema_" + Guid.NewGuid().ToString("N")[..10];
        await using (var admin = new NpgsqlConnection(server))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        return (name, new NpgsqlConnectionStringBuilder(server) { Database = name }.ToString());
    }

    private static async Task DropAsync(string name)
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(PostgresTestDatabase.ServerConnectionString!);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task Postgres_knowledge_databases_are_checked_and_upgraded_only_with_a_confirmed_backup()
    {
        var (name, cs) = await PostgresDatabaseAsync();
        try
        {
            await using (var store = new PostgresKnowledgeStore(cs) { SchemaManager = PostgresVersion1 }) await store.InitializeAsync(CancellationToken.None);
            await using (var connection = new NpgsqlConnection(cs))
                await connection.ExecuteAsync("""
                    INSERT INTO kn_documents (project_id, source_id, source_name, path, document_key, title, kind, content, content_hash, size_bytes,
                        line_count, uncommitted, scope, analyzer_fingerprint, analysis_status, indexed_at)
                    VALUES ('p', 's', 'docs', 'a.md', 'p/docs/a.md', 'A', 'markdown', 'alpha', 'h', 5, 1, false, 'Local', 'f', 'ok', 1);
                    """);
            var step = new KnowledgeSchemaStep(1, TestStep.Sql);

            await using (var store = new PostgresKnowledgeStore(cs) { SchemaManager = new PostgresKnowledgeSchemaManager([step]) })
            {
                var needsBackup = await Assert.ThrowsAsync<KnowledgeSchemaException>(() => store.EnsureSchemaAsync(Upgrade, CancellationToken.None));
                Assert.Contains("pg_dump", needsBackup.Message, StringComparison.Ordinal);
                await Assert.ThrowsAsync<KnowledgeSchemaException>(() => store.EnsureSchemaAsync(KnowledgeSchemaPolicy.NoUpgrades, CancellationToken.None));
            }
            // Concurrent upgrades serialize on the advisory lock; the step runs once.
            var confirmed = new KnowledgeSchemaPolicy(true, true);
            var stores = Enumerable.Range(0, 3).Select(_ => new PostgresKnowledgeStore(cs) { SchemaManager = new PostgresKnowledgeSchemaManager([step]) }).ToList();
            await Task.WhenAll(stores.Select(s => Task.Run(() => s.EnsureSchemaAsync(confirmed, CancellationToken.None))));
            foreach (var store in stores) await store.DisposeAsync();
            await using (var connection = new NpgsqlConnection(cs))
            {
                Assert.Equal("2", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
                Assert.Equal(1L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_upgrade_probe"));
            }
            // The version-1 build refuses the upgraded database.
            await using (var older = new PostgresKnowledgeStore(cs) { SchemaManager = PostgresVersion1 })
            {
                var newer = await Assert.ThrowsAsync<KnowledgeSchemaException>(() => older.EnsureSchemaAsync(confirmed, CancellationToken.None));
                Assert.Contains("newer ContextIndex version", newer.Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            await DropAsync(name);
        }
    }

    [PostgresFact]
    public async Task A_failing_postgres_upgrade_step_rolls_back_completely()
    {
        var (name, cs) = await PostgresDatabaseAsync();
        try
        {
            await using (var store = new PostgresKnowledgeStore(cs) { SchemaManager = PostgresVersion1 }) await store.InitializeAsync(CancellationToken.None);
            var broken = new KnowledgeSchemaStep(1, "CREATE TABLE kn_upgrade_probe (value integer); SELECT 1 / 0;");
            await using (var store = new PostgresKnowledgeStore(cs) { SchemaManager = new PostgresKnowledgeSchemaManager([broken]) })
            {
                var error = await Assert.ThrowsAsync<KnowledgeSchemaException>(() => store.EnsureSchemaAsync(new KnowledgeSchemaPolicy(true, true), CancellationToken.None));
                Assert.Contains("left at its previous schema version", error.Message, StringComparison.Ordinal);
            }
            await using var connection = new NpgsqlConnection(cs);
            Assert.Equal("1", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
            Assert.False(await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('kn_upgrade_probe') IS NOT NULL"));
        }
        finally
        {
            await DropAsync(name);
        }
    }

    [Fact]
    public async Task The_version_2_3_and_4_steps_upgrade_sqlite_databases_without_a_backup_copy()
    {
        var (file, cs) = await PopulatedVersion1Async();
        await using (var store = new SqliteKnowledgeStore(cs)) await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
        Assert.Equal(Current, await VersionAsync(cs));
        // Version 2 changes only PostgreSQL, versions 3 and 4 only add indexes: nothing to protect, so no copy of the database is made.
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!, "backups")));
        await using var connection = new SqliteConnection(cs);
        Assert.Equal(1L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_documents"));
        Assert.Equal(4L, await connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('ix_kn_documents_project_kind_stats', 'ix_kn_relations_project_kind_certainty', " +
            "'ix_kn_entities_name_rank', 'ix_kn_chunks_document_hash')"));
    }

    [Fact]
    public async Task A_version_3_sqlite_database_is_upgraded_to_version_4_on_open_and_searched_before_and_after()
    {
        var (file, cs) = await PopulatedVersion1Async();
        SqliteKnowledgeSchemaManager version3 = new([SqliteKnowledgeSchema.Steps[0], SqliteKnowledgeSchema.Steps[1]]);
        await using (var store = new SqliteKnowledgeStore(cs) { SchemaManager = version3 }) await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
        Assert.Equal("3", await VersionAsync(cs));
        await using (var connection = new SqliteConnection(cs))
        {
            await connection.ExecuteAsync("""
                INSERT INTO kn_entities (document_id, project_id, key, kind, name, name_lower, start_line, end_line, certainty, origin)
                SELECT id, 'p', 'type:shop.orderbook', 'class', 'OrderBook', 'orderbook', 1, 1, 0, 'file' FROM kn_documents;
                INSERT INTO kn_entities (document_id, project_id, key, kind, name, name_lower, start_line, end_line, certainty, origin)
                SELECT id, 'p', 'method:shop.orderbook.add', 'method', 'Add', 'add', 1, 1, 0, 'file' FROM kn_documents;
                """);
        }
        // A reader that never upgrades (the stdio MCP server) ranks names with the version-1 name index.
        EntityQuery Query(bool keys) => new() { ProjectIds = ["p"], NameContains = "orderbook", RankByName = true, NameContainsMatchesKeys = keys };
        await using (var store = new SqliteKnowledgeStore(cs) { SchemaManager = version3 })
        {
            Assert.Equal(["OrderBook"], (await store.FindEntitiesAsync(Query(keys: false), CancellationToken.None)).Select(e => e.Name));
            Assert.Equal(["OrderBook", "Add"], (await store.FindEntitiesAsync(Query(keys: true), CancellationToken.None)).Select(e => e.Name));
        }
        await using (var store = new SqliteKnowledgeStore(cs))
        {
            await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
            Assert.Equal(Current, await VersionAsync(cs));
            Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!, "backups")));
            Assert.Equal(["OrderBook"], (await store.FindEntitiesAsync(Query(keys: false), CancellationToken.None)).Select(e => e.Name));
            Assert.Equal(["OrderBook", "Add"], (await store.FindEntitiesAsync(Query(keys: true), CancellationToken.None)).Select(e => e.Name));
        }
    }

    [PostgresFact]
    public async Task The_index_only_version_3_step_upgrades_postgres_databases_without_a_confirmed_backup()
    {
        var (name, cs) = await PostgresDatabaseAsync();
        try
        {
            // A version-2 database (the previous release): the version-3 step adds indexes only, so the web host's default policy upgrades it.
            await using (var store = new PostgresKnowledgeStore(cs) { SchemaManager = new PostgresKnowledgeSchemaManager([PostgresKnowledgeSchema.Steps[0]]),
                             BackfillInBackground = false })
                await store.InitializeAsync(CancellationToken.None);
            await using (var store = new PostgresKnowledgeStore(cs) { BackfillInBackground = false }) await store.EnsureSchemaAsync(Upgrade, CancellationToken.None);
            await using var connection = new NpgsqlConnection(cs);
            Assert.Equal(Current, await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
            Assert.True(await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('ix_kn_documents_project_kind_stats') IS NOT NULL"));
            Assert.True(await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('ix_kn_relations_project_kind_certainty') IS NOT NULL"));
            // Version 4: the ranked name index, and the trigram index where pg_trgm can be created (the test server has the contrib modules).
            Assert.True(await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('ix_kn_entities_name_rank') IS NOT NULL"));
            Assert.True(await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('ix_kn_entities_name_trgm') IS NOT NULL"));
        }
        finally
        {
            await DropAsync(name);
        }
    }

    [PostgresFact]
    public async Task An_upgraded_postgres_database_keeps_keyword_search_working_while_its_chunks_are_filled_in_batches()
    {
        var (name, cs) = await PostgresDatabaseAsync();
        try
        {
            await using (var store = new PostgresKnowledgeStore(cs) { SchemaManager = PostgresVersion1 }) await store.InitializeAsync(CancellationToken.None);
            // Chunks as the previous release wrote them (version-1 columns only).
            await using (var connection = new NpgsqlConnection(cs))
                await connection.ExecuteAsync("""
                    INSERT INTO kn_documents (project_id, source_id, source_name, path, document_key, title, kind, content, content_hash, size_bytes,
                        line_count, uncommitted, scope, analyzer_fingerprint, analysis_status, indexed_at)
                    VALUES ('p', 's', 'docs', 'a.md', 'p/docs/a.md', 'A', 'markdown', 'alpha', 'h', 5, 1, false, 'Local', 'f', 'ok', 1);
                    INSERT INTO kn_chunks (document_id, project_id, ordinal, start_line, end_line, text, search_text, text_hash, token_estimate)
                    SELECT d.id, 'p', g, g, g, 'Orders use System.Text.Json for Müller ' || g, 'Orders use System.Text.Json for Müller ' || g, 'h' || g, 10
                    FROM kn_documents d, generate_series(1, 25) AS g;
                    """);
            var filter = new KnowledgeFilter { ProjectIds = ["p"] };
            var confirmed = new KnowledgeSchemaPolicy(true, true);
            await using (var store = new PostgresKnowledgeStore(cs) { BackfillInBackground = false, SearchVectorBatchSize = 7 })
            {
                await store.EnsureSchemaAsync(confirmed, CancellationToken.None);
                await using (var connection = new NpgsqlConnection(cs))
                {
                    Assert.Equal(Current, await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
                    // The step changed only the catalog: the chunks are filled later, the index is built after them.
                    Assert.Equal("pending", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'search_vector_backfill'"));
                    Assert.Equal(25L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_chunks WHERE search_vector IS NULL"));
                    Assert.False(await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('ix_kn_chunks_search_vector') IS NOT NULL"));
                }
                // Meanwhile keyword search uses the version-1 column (PostgreSQL's parser keeps "System.Text.Json" as one word).
                Assert.Equal(25, (await store.KeywordSearchAsync(new KeywordSearchRequest("orders", filter, 50), CancellationToken.None)).Count);
                Assert.Empty(await store.KeywordSearchAsync(new KeywordSearchRequest("json", filter, 50), CancellationToken.None));

                await store.BackfillSearchVectorsAsync(CancellationToken.None);
                await using (var connection = new NpgsqlConnection(cs))
                {
                    Assert.Equal("done", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'search_vector_backfill'"));
                    Assert.Equal(0L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_chunks WHERE search_vector IS NULL OR search_tokens IS NULL"));
                    Assert.Equal(8L, await connection.ExecuteScalarAsync<long>("SELECT min(search_tokens) FROM kn_chunks")); // orders use system text json for muller N
                    Assert.True(await connection.ExecuteScalarAsync<bool>(
                        "SELECT indisvalid FROM pg_index WHERE indexrelid = to_regclass('ix_kn_chunks_search_vector')"));
                }
                // Now with the SQLite store's tokens: dotted names are split and diacritics removed.
                Assert.Equal(25, (await store.KeywordSearchAsync(new KeywordSearchRequest("json", filter, 50), CancellationToken.None)).Count);
                Assert.Equal(25, (await store.KeywordSearchAsync(new KeywordSearchRequest("muller", filter, 50), CancellationToken.None)).Count);
            }

            // Interrupted backfill (chunks still empty, an index left invalid by a failed concurrent build): the next store resumes in the
            // background, rebuilds the index and switches over.
            await using (var connection = new NpgsqlConnection(cs))
                await connection.ExecuteAsync("""
                    UPDATE kn_chunks SET search_vector = NULL, search_tokens = NULL WHERE ordinal > 20;
                    UPDATE pg_index SET indisvalid = false WHERE indexrelid = 'ix_kn_chunks_search_vector'::regclass;
                    UPDATE kn_meta SET value = 'pending' WHERE key = 'search_vector_backfill';
                    """);
            await using (var store = new PostgresKnowledgeStore(cs) { SearchVectorBatchSize = 2 })
            {
                await store.EnsureSchemaAsync(confirmed, CancellationToken.None);
                Assert.NotNull(store.SearchVectorBackfill);
                await store.SearchVectorBackfill!;
                await using (var connection = new NpgsqlConnection(cs))
                {
                    Assert.Equal("done", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'search_vector_backfill'"));
                    Assert.Equal(0L, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM kn_chunks WHERE search_vector IS NULL"));
                    Assert.True(await connection.ExecuteScalarAsync<bool>(
                        "SELECT indisvalid FROM pg_index WHERE indexrelid = to_regclass('ix_kn_chunks_search_vector')"));
                }
                Assert.Equal(25, (await store.KeywordSearchAsync(new KeywordSearchRequest("json", filter, 50), CancellationToken.None)).Count);
            }
        }
        finally
        {
            await DropAsync(name);
        }
    }

    [PostgresFact]
    public async Task New_postgres_databases_are_created_at_the_current_version_with_the_keyword_index_ready()
    {
        var (name, cs) = await PostgresDatabaseAsync();
        try
        {
            await using (var store = new PostgresKnowledgeStore(cs) { BackfillInBackground = false }) await store.InitializeAsync(CancellationToken.None);
            await using var connection = new NpgsqlConnection(cs);
            Assert.Equal(Current, await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'schema_version'"));
            Assert.Equal("done", await connection.ExecuteScalarAsync<string>("SELECT value FROM kn_meta WHERE key = 'search_vector_backfill'"));
            Assert.True(await connection.ExecuteScalarAsync<bool>("SELECT indisvalid FROM pg_index WHERE indexrelid = to_regclass('ix_kn_chunks_search_vector')"));
            // The DDL of a provisioned project database (version 1 plus every step) ends at the same state.
            Assert.Contains(PostgresKnowledgeSchema.V2, PostgresKnowledgeSchema.CreateCurrent, StringComparison.Ordinal);
            Assert.Contains(PostgresKnowledgeSchema.V3, PostgresKnowledgeSchema.CreateCurrent, StringComparison.Ordinal);
            Assert.Contains(PostgresKnowledgeSchema.V4, PostgresKnowledgeSchema.CreateCurrent, StringComparison.Ordinal);
            Assert.EndsWith($"UPDATE kn_meta SET value = '{Current}' WHERE key = 'schema_version';", PostgresKnowledgeSchema.CreateCurrent, StringComparison.Ordinal);
        }
        finally
        {
            await DropAsync(name);
        }
    }
}
