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
public sealed class MigrationHistoryTests
{
    // SHA-256 of the version-1 knowledge DDL as released in commit f75f9a4 (line endings normalized to \n).
    private const string SqliteV1Hash = "aae8fff53bb842063c5be714883120b5db06dbdc878e3749b870a80fbb6ba2d4";
    private const string PostgresV1Hash = "4b7441f70a3d6df56632f7e4bf1a7dfae2948898678f90288b72f6b293a30a65";
    private const string PostgresDropV1Hash = "8c13bb21d3d7eed97c306a6967aa05812e1c815421e6518642003764aecbc051";
    private const string RecordVariable = "CONTEXTINDEX_RECORD_MIGRATION_HISTORY";

    private static string Normalize(string sql) => sql.Replace("\r\n", "\n", StringComparison.Ordinal);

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
            var previous = Migration.InitialDatabase;
            foreach (var id in db.Database.GetMigrations())
            {
                var script = migrator.GenerateScript(previous, id, MigrationsSqlGenerationOptions.Default);
                // The history row carries the EF Core version that applied it: not part of the schema.
                var lines = Normalize(script).Split('\n').Where(l => !l.Contains("__EFMigrationsHistory", StringComparison.Ordinal)).Select(l => l.TrimEnd());
                recorded[$"{provider}/{id}"] = Hash(string.Join('\n', lines));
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
