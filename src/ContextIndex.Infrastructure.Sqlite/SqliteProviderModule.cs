using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>SQLite: default, zero-configuration local provider.</summary>
public sealed class SqliteProviderModule : IDatabaseProviderModule
{
    public DatabaseProvider Provider => DatabaseProvider.Sqlite;
    public string DisplayName => "SQLite (local file)";

    public string? DefaultConnectionString(DataPaths paths) =>
        new SqliteConnectionStringBuilder { DataSource = paths.SqliteDatabaseFile, ForeignKeys = true }.ToString();

    public void ConfigureDbContext(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseSqlite(connectionString, o => o.MigrationsAssembly(typeof(SqliteProviderModule).Assembly.GetName().Name));

    public void AddKnowledgeStore(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(_ => new SqliteKnowledgeStore(connectionString));
        services.AddSingleton(sp => new Storage.SharedKnowledgeStore(sp.GetRequiredService<SqliteKnowledgeStore>(), Provider));
    }

    public IKnowledgeStore CreateKnowledgeStore(string connectionString, string? schemaConnectionString, int? maxPoolSize) =>
        new SqliteKnowledgeStore(connectionString);

    /// <summary>SQLite is built in and managed; it has no external connector.</summary>
    public void AddProviderServices(IServiceCollection services)
    {
    }

    public async Task<(bool Success, string Message)> TestConnectionAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT sqlite_version(), (SELECT COUNT(*) FROM pragma_compile_options WHERE compile_options = 'ENABLE_FTS5')";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            var version = reader.GetString(0);
            var fts5 = reader.GetInt64(1) > 0;
            return fts5 ? (true, $"SQLite {version} with FTS5.") : (false, $"SQLite {version} lacks FTS5.");
        }
        catch (SqliteException ex)
        {
            return (false, ex.Message);
        }
        catch (ArgumentException ex)
        {
            // Malformed connection string (e.g. an unknown keyword).
            return (false, ex.Message);
        }
    }
}

/// <summary>Used by "dotnet ef migrations add" for the SQLite migrations assembly.</summary>
public sealed class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<ContextIndexDbContext>
{
    public ContextIndexDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, "Data Source=design-time.db");
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }
}
