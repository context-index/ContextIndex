// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace ContextIndex.IntegrationTests.Upgrades;

/// <summary>
/// Released schema history must never change: existing databases were created by exactly this SQL. The knowledge schema version 1
/// DDL is compared with the hash of the released text, and the SQL script of every EF Core migration (both providers) with the
/// hashes recorded in <c>TestData/migration-history.json</c>. A new migration adds an entry (run with
/// <c>CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1</c> once and commit the file); an existing entry must never change.
/// </summary>
public sealed partial class MigrationHistoryTests
{
    // SHA-256 of the version-1 knowledge DDL as released in commit f75f9a4 (line endings normalized to \n).
    private const string SqliteV1Hash = "aae8fff53bb842063c5be714883120b5db06dbdc878e3749b870a80fbb6ba2d4";
    private const string PostgresV1Hash = "4b7441f70a3d6df56632f7e4bf1a7dfae2948898678f90288b72f6b293a30a65";
    private const string PostgresDropV1Hash = "8c13bb21d3d7eed97c306a6967aa05812e1c815421e6518642003764aecbc051";
    // SHA-256 of the version-2 knowledge steps (line endings normalized to \n).
    private const string SqliteV2Hash = "17db4fd369edb9244b9f91d9aeed145c3d04ad8ba6e95d06247f07a63527d11a";
    private const string PostgresV2Hash = "9c7704b89390de797fca36bf7af7d8dca601b8b31e90a21a64cf65d48a41fc36";
    // SHA-256 of the version-3 knowledge steps (covering indexes of the project statistics).
    private const string SqliteV3Hash = "2312a818e013657a9be871ce8e6bdb6f7542bd406dcfa4f4278ca55af946ad45";
    private const string PostgresV3Hash = "84be94cf0d0a065a1c12158e1a4e1639e69f0e7bebd24defdbe85bb9c4b80901";
    // SHA-256 of the version-4 knowledge steps (indexes for searches on large projects).
    private const string SqliteV4Hash = "46ac85a1d8142f37d4762854e47fd249c6eef06d3d4420340fc0607b8505ab00";
    private const string PostgresV4Hash = "2d8a420593acb39f14986b69490af828724fbbb67e28685fa3ee5860053bd424";
    private const string RecordVariable = "CONTEXTINDEX_RECORD_MIGRATION_HISTORY";

    /// <summary>
    /// The EF Core version in the migration history row (<c>VALUES ('&lt;id&gt;', '&lt;ProductVersion&gt;');</c>, the line after the
    /// history <c>INSERT</c>) is not part of the schema: it is normalized to the version the recorded hashes were taken with, so that an
    /// EF Core update does not invalidate them. Every other line of the script, including the migration id, is compared as generated.
    /// </summary>
    private const string RecordedProductVersion = "10.0.15";

    /// <summary>
    /// The script that creates the history table belongs to EF Core's migrations infrastructure (<see cref="IHistoryRepository"/>), not to
    /// a migration, and is written into the first migration's script. It is replaced with the text the hashes were recorded with
    /// (EF Core / Npgsql 10): Npgsql 11 guards the statement with a <c>DO</c> block; the SQL of the migrations themselves is unchanged.
    /// </summary>
    private static readonly Dictionary<string, string> RecordedHistoryTableScripts = new(StringComparer.Ordinal)
    {
        ["sqlite"] = """
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                "ProductVersion" TEXT NOT NULL
            );
            """,
        ["postgresql"] = """
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" character varying(150) NOT NULL,
                "ProductVersion" character varying(32) NOT NULL,
                CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
            );
            """,
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"^(VALUES \('[^']+', ')[^']+('\);)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex HistoryRowVersion();

    private static string Normalize(string sql) => sql.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The script without the history table statements' own lines and with the history row's EF Core version normalized.</summary>
    private static IEnumerable<string> SchemaLines(string script)
    {
        var afterHistoryInsert = false;
        foreach (var raw in Normalize(script).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Contains("__EFMigrationsHistory", StringComparison.Ordinal))
            {
                afterHistoryInsert = line.StartsWith("INSERT INTO ", StringComparison.Ordinal);
                continue;
            }
            if (afterHistoryInsert)
            {
                Assert.Matches(HistoryRowVersion(), line);
                line = HistoryRowVersion().Replace(line, "${1}" + RecordedProductVersion + "${2}");
                afterHistoryInsert = false;
            }
            yield return line;
        }
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(text))));

    private static ContextIndexDbContext Context(string provider) => provider == "sqlite"
        ? new SqliteDesignTimeFactory().CreateDbContext([])
        : new PostgreSqlDesignTimeFactory().CreateDbContext([]);

    private static IReadOnlyList<MigrationOperation> UpOperations(string provider, string idSuffix, bool down = false)
    {
        using var db = Context(provider);
        var assembly = db.GetService<IMigrationsAssembly>();
        var (_, type) = assembly.Migrations.Single(m => m.Key.EndsWith(idSuffix, StringComparison.Ordinal));
        var migration = assembly.CreateMigration(type, db.Database.ProviderName!);
        return down ? migration.DownOperations : migration.UpOperations;
    }

    [Fact]
    public void Version_1_knowledge_ddl_is_byte_identical_to_the_released_schema()
    {
        Assert.Equal(SqliteV1Hash, Hash(SqliteKnowledgeSchema.V1));
        Assert.Equal(PostgresV1Hash, Hash(PostgresKnowledgeSchema.V1));
        Assert.Equal(PostgresDropV1Hash, Hash(PostgresKnowledgeSchema.DropV1));
        // The migrations carry their own frozen copies (they no longer reference the mutable schema classes).
        Assert.Equal(SqliteV1Hash, Hash(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("sqlite", "_KnowledgeSchemaV1"))).Sql));
        Assert.Equal(PostgresV1Hash, Hash(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("postgresql", "_KnowledgeSchemaV1"))).Sql));
        Assert.Equal(PostgresDropV1Hash, Hash(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("postgresql", "_KnowledgeSchemaV1", down: true))).Sql));
    }

    [Fact]
    public void Version_2_knowledge_steps_are_frozen_and_the_management_migrations_run_the_same_sql()
    {
        Assert.Equal(SqliteV2Hash, Hash(SqliteKnowledgeSchema.V2));
        Assert.Equal(PostgresV2Hash, Hash(PostgresKnowledgeSchema.V2));
        Assert.Equal(PostgresKnowledgeSchema.V2, PostgresKnowledgeSchema.Steps[0].Sql);
        Assert.Equal(SqliteKnowledgeSchema.V2, SqliteKnowledgeSchema.Steps[0].Sql);
        // The shared knowledge tables of the management database get the step from an EF Core migration (frozen copy plus the version).
        const string version = "UPDATE kn_meta SET value = '2' WHERE key = 'schema_version' AND value = '1';";
        Assert.Equal(Normalize(PostgresKnowledgeSchema.V2) + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("postgresql", "_KnowledgeSchemaV2"))).Sql));
        Assert.Equal(version, Assert.IsType<SqlOperation>(Assert.Single(UpOperations("sqlite", "_KnowledgeSchemaV2"))).Sql);
    }

    [Fact]
    public void Version_3_knowledge_steps_are_frozen_index_only_and_the_management_migrations_run_the_same_sql()
    {
        Assert.Equal(SqliteV3Hash, Hash(SqliteKnowledgeSchema.V3));
        Assert.Equal(PostgresV3Hash, Hash(PostgresKnowledgeSchema.V3));
        Assert.Equal(SqliteKnowledgeSchema.V3, SqliteKnowledgeSchema.Steps[1].Sql);
        Assert.Equal(PostgresKnowledgeSchema.V3, PostgresKnowledgeSchema.Steps[1].Sql);
        // Indexes only: no backup copy (SQLite) and no operator-confirmed backup (PostgreSQL) is needed.
        Assert.False(SqliteKnowledgeSchema.Steps[1].RequiresBackup);
        Assert.False(PostgresKnowledgeSchema.Steps[1].RequiresBackup);
        const string version = "UPDATE kn_meta SET value = '3' WHERE key = 'schema_version' AND value = '2';";
        Assert.Equal(Normalize(SqliteKnowledgeSchema.V3) + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("sqlite", "_KnowledgeSchemaV3"))).Sql));
        Assert.Equal(Normalize(PostgresKnowledgeSchema.V3) + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("postgresql", "_KnowledgeSchemaV3"))).Sql));
    }

    [Fact]
    public void Version_4_knowledge_steps_are_frozen_index_only_and_the_management_migrations_run_the_same_sql()
    {
        Assert.Equal(SqliteV4Hash, Hash(SqliteKnowledgeSchema.V4));
        Assert.Equal(PostgresV4Hash, Hash(PostgresKnowledgeSchema.V4));
        Assert.Equal(SqliteKnowledgeSchema.V4, SqliteKnowledgeSchema.Steps[2].Sql);
        Assert.Equal(PostgresKnowledgeSchema.V4, PostgresKnowledgeSchema.Steps[2].Sql);
        // Indexes only: no backup copy (SQLite) and no operator-confirmed backup (PostgreSQL) is needed.
        Assert.False(SqliteKnowledgeSchema.Steps[2].RequiresBackup);
        Assert.False(PostgresKnowledgeSchema.Steps[2].RequiresBackup);
        const string version = "UPDATE kn_meta SET value = '4' WHERE key = 'schema_version' AND value = '3';";
        Assert.Equal(Normalize(SqliteKnowledgeSchema.V4) + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("sqlite", "_KnowledgeSchemaV4"))).Sql));
        Assert.Equal(Normalize(PostgresKnowledgeSchema.V4) + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations("postgresql", "_KnowledgeSchemaV4"))).Sql));
    }

    [Theory]
    [InlineData("sqlite", SqliteKnowledgeSchema.V5)]
    [InlineData("postgresql", PostgresKnowledgeSchema.V5)]
    public void Version_5_knowledge_migrations_run_the_same_sql_as_project_database_upgrades(string provider, string sql)
    {
        const string version = "UPDATE kn_meta SET value = '5' WHERE key = 'schema_version' AND value = '4';";
        Assert.Equal(sql + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations(provider, "_KnowledgeSchemaV5"))).Sql));
    }

    [Theory]
    [InlineData("sqlite", SqliteKnowledgeSchema.V6)]
    [InlineData("postgresql", PostgresKnowledgeSchema.V6)]
    public void Version_6_knowledge_migrations_run_the_same_sql_as_project_database_upgrades(string provider, string sql)
    {
        const string version = "UPDATE kn_meta SET value = '6' WHERE key = 'schema_version' AND value = '5';";
        Assert.Equal(Normalize(sql) + "\n" + version,
            Normalize(Assert.IsType<SqlOperation>(Assert.Single(UpOperations(provider, "_KnowledgeSchemaV6"))).Sql));
    }

    [Fact]
    public void Knowledge_schema_versions_agree_between_providers()
    {
        Assert.Equal(KnowledgeSchemaVersion.Current, SqliteKnowledgeSchemaManager.Default.CurrentVersion);
        Assert.Equal(KnowledgeSchemaVersion.Current, PostgresKnowledgeSchemaManager.Default.CurrentVersion);
        Assert.Equal(SqliteKnowledgeSchema.Steps.Count, PostgresKnowledgeSchema.Steps.Count);
    }

    [Fact]
    public void Every_released_migration_still_generates_the_recorded_sql()
    {
        var recorded = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var provider in new[] { "sqlite", "postgresql" })
        {
            using var db = Context(provider);
            var migrator = db.GetService<IMigrator>();
            var historyTable = Normalize(db.GetService<IHistoryRepository>().GetCreateIfNotExistsScript()).TrimEnd('\n');
            var previous = Migration.InitialDatabase;
            foreach (var id in db.Database.GetMigrations())
            {
                var script = Normalize(migrator.GenerateScript(previous, id, MigrationsSqlGenerationOptions.Default));
                if (previous == Migration.InitialDatabase)
                {
                    var at = script.IndexOf(historyTable, StringComparison.Ordinal);
                    Assert.True(at >= 0, $"The first migration's script of {provider} does not contain the history table script.");
                    script = string.Concat(script.AsSpan(0, at), Normalize(RecordedHistoryTableScripts[provider]), script.AsSpan(at + historyTable.Length));
                }
                // The history row carries the EF Core version that applied it: not part of the schema (SchemaLines).
                recorded[$"{provider}/{id}"] = Hash(string.Join('\n', SchemaLines(script)));
                previous = id;
            }
        }

        var file = Path.Combine(AppContext.BaseDirectory, "TestData", "migration-history.json");
        if (Environment.GetEnvironmentVariable(RecordVariable) == "1")
        {
            var source = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "tests", "ContextIndex.IntegrationTests", "TestData", "migration-history.json");
            File.WriteAllText(source, JsonSerializer.Serialize(recorded, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Assert.Skip($"Recorded {recorded.Count} migration hashes in {source}.");
        }
        var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
        foreach (var (key, hash) in expected)
        {
            Assert.True(recorded.TryGetValue(key, out var actual), $"The released migration {key} no longer exists. Released migrations must never be removed.");
            Assert.True(hash == actual, $"The SQL of the released migration {key} changed. Released migrations must never change; add a new migration instead " +
                                        "(an EF Core update that changes SQL generation needs a review, then re-record with " + RecordVariable + "=1).");
        }
        var unrecorded = recorded.Keys.Except(expected.Keys).ToList();
        Assert.True(unrecorded.Count == 0, "New migrations must be recorded (run the test once with " + RecordVariable + "=1 and commit TestData/migration-history.json): " +
                                           string.Join(", ", unrecorded));
    }
}
