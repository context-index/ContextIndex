using System.Text.Json;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>Implemented by each database provider assembly (SQLite, PostgreSQL).</summary>
public interface IDatabaseProviderModule
{
    DatabaseProvider Provider { get; }
    string DisplayName { get; }
    /// <summary>Default connection string when none is configured (SQLite: file in the data directory).</summary>
    string? DefaultConnectionString(DataPaths paths);
    void ConfigureDbContext(DbContextOptionsBuilder builder, string connectionString);
    /// <summary>Registers the knowledge store of the management database's shared knowledge tables (<see cref="Storage.SharedKnowledgeStore"/>).</summary>
    void AddKnowledgeStore(IServiceCollection services, string connectionString);
    /// <summary>Opens a project knowledge database (dedicated per project).</summary>
    Core.Storage.IKnowledgeStore CreateKnowledgeStore(string connectionString, string? schemaConnectionString, int? maxPoolSize);
    /// <summary>Provider services such as the external database connector (PostgreSQL).</summary>
    void AddProviderServices(IServiceCollection services);
    /// <summary>Validates that the server is reachable and has the required extensions.</summary>
    Task<(bool Success, string Message)> TestConnectionAsync(string connectionString, CancellationToken cancellationToken);
}

public sealed record EffectiveDatabase(DatabaseProvider Provider, string ConnectionString, string Source, bool LockedByConfiguration);

public sealed record DatabaseSelection(DatabaseProvider Provider, string? ProtectedConnectionString, DateTimeOffset SavedAt, string? SavedBy);

/// <summary>
/// Determines which database to use before the service container is built. Precedence: explicit configuration
/// (appsettings/environment) → the administrator's selection in <c>data/database.json</c> → SQLite default.
/// Switching providers takes effect after a restart and does NOT migrate indexed data (re-index instead).
/// </summary>
public static class DatabaseBootstrap
{
    private const string Purpose = "ContextIndex.DatabaseSelection.v1";

    /// <summary>The installation's key ring (same location and key encryption at rest as the hosts).</summary>
    public static IDataProtectionProvider CreateProtectionProvider(DataPaths paths, Configuration.DataProtectionOptions? protection = null) =>
        DataProtectionProvider.Create(new DirectoryInfo(paths.KeysDirectory), b => b.UseContextIndexKeyRing(paths.KeysDirectory, protection));

    public static EffectiveDatabase Resolve(ContextIndexOptions options, bool providerConfigured, DataPaths paths, IReadOnlyList<IDatabaseProviderModule> modules)
    {
        if (providerConfigured || !string.IsNullOrWhiteSpace(options.Database.ConnectionString))
        {
            var module = Module(modules, options.Database.Provider);
            var cs = options.Database.ConnectionString ?? module.DefaultConnectionString(paths)
                ?? throw new InvalidOperationException($"A connection string is required for {module.DisplayName} (ContextIndex__Database__ConnectionString).");
            return new EffectiveDatabase(options.Database.Provider, cs, "configuration", true);
        }
        var selection = ReadSelection(paths);
        if (selection is not null)
        {
            var module = Module(modules, selection.Provider);
            var cs = selection.ProtectedConnectionString is null ? module.DefaultConnectionString(paths)
                : CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose).Unprotect(selection.ProtectedConnectionString);
            if (cs is not null) return new EffectiveDatabase(selection.Provider, cs, "database.json", false);
        }
        var sqlite = Module(modules, DatabaseProvider.Sqlite);
        return new EffectiveDatabase(DatabaseProvider.Sqlite, sqlite.DefaultConnectionString(paths)!, "default", false);
    }

    public static DatabaseSelection? ReadSelection(DataPaths paths)
    {
        if (!File.Exists(paths.DatabaseBootstrapFile)) return null;
        return JsonSerializer.Deserialize<DatabaseSelection>(File.ReadAllText(paths.DatabaseBootstrapFile));
    }

    /// <summary>Persists the administrator's provider choice (connection string encrypted at rest). Requires a restart.</summary>
    public static void SaveSelection(DataPaths paths, DatabaseProvider provider, string? connectionString, string? savedBy,
        Configuration.DataProtectionOptions? protection = null)
    {
        var protectedCs = string.IsNullOrWhiteSpace(connectionString) ? null
            : CreateProtectionProvider(paths, protection).CreateProtector(Purpose).Protect(connectionString);
        var json = JsonSerializer.Serialize(new DatabaseSelection(provider, protectedCs, DateTimeOffset.UtcNow, savedBy), new JsonSerializerOptions { WriteIndented = true });
        var temp = paths.DatabaseBootstrapFile + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, paths.DatabaseBootstrapFile, overwrite: true);
    }

    public static IDatabaseProviderModule Module(IReadOnlyList<IDatabaseProviderModule> modules, DatabaseProvider provider) =>
        modules.FirstOrDefault(m => m.Provider == provider)
        ?? throw new InvalidOperationException($"The database provider '{provider}' is not available in this build.");

    /// <summary>Removes the password from a connection string for display.</summary>
    public static string Redact(string connectionString)
    {
        var parts = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(';', parts.Select(p =>
        {
            var idx = p.IndexOf('=');
            if (idx < 0) return p;
            var key = p[..idx].Trim();
            return key.Equals("password", StringComparison.OrdinalIgnoreCase) || key.Equals("pwd", StringComparison.OrdinalIgnoreCase)
                ? key + "=*****" : p;
        }));
    }
}
