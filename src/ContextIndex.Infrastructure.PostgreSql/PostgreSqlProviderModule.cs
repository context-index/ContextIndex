using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>PostgreSQL + pgvector: shared server database for teams and large corpora.</summary>
/// <remarks>
/// Npgsql maps <see cref="DateTimeOffset"/> to <c>timestamptz</c> and only accepts UTC values (offset 0) when writing;
/// the application writes <see cref="DateTimeOffset.UtcNow"/>. Knowledge tables store unix milliseconds like SQLite.
/// </remarks>
public sealed class PostgreSqlProviderModule : IDatabaseProviderModule
{
    /// <summary>pgvector needs PostgreSQL 13+; generated tsvector columns need 12+.</summary>
    private const int MinimumServerMajorVersion = 13;

    public DatabaseProvider Provider => DatabaseProvider.PostgreSql;
    public string DisplayName => "PostgreSQL + pgvector";

    /// <summary>A server database has no default; the connection string must be configured.</summary>
    public string? DefaultConnectionString(DataPaths paths) => null;

    public void ConfigureDbContext(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, o => o.MigrationsAssembly(typeof(PostgreSqlProviderModule).Assembly.GetName().Name));

    public void AddKnowledgeStore(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(_ => new PostgresKnowledgeStore(connectionString));
        services.AddSingleton(sp => new Storage.SharedKnowledgeStore(sp.GetRequiredService<PostgresKnowledgeStore>(), Provider));
    }

    public IKnowledgeStore CreateKnowledgeStore(string connectionString, string? schemaConnectionString, int? maxPoolSize) =>
        new PostgresKnowledgeStore(connectionString, schemaConnectionString, maxPoolSize);

    public void AddProviderServices(IServiceCollection services)
    {
        services.AddSingleton<Storage.IDatabaseServerConnector>(sp => new PostgreSqlServerConnector(
            sp.GetService<Microsoft.Extensions.Logging.ILogger<PostgreSqlServerConnector>>()));
        services.AddSingleton<Storage.IPostgresConnectionInspector, PostgresConnectionInspector>();
    }

    /// <summary>Advisory lock key of ContextIndex schema changes ("CIXSCHEM"); advisory locks are scoped to the database.</summary>
    internal const long SchemaLockKey = 0x4349_5853_4348_454D;

    public async Task<IAsyncDisposable> AcquireSchemaLockAsync(string connectionString, TimeSpan timeout, CancellationToken cancellationToken)
    {
        // A dedicated, unpooled session: a session-level advisory lock is released when the session ends (also when the process dies).
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            try
            {
                await connection.OpenAsync(cancellationToken);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
            {
                // First start against a server without the database: create it (as the migration would) so the lock has a home.
                await CreateDatabaseAsync(builder, cancellationToken);
                await connection.OpenAsync(cancellationToken);
            }
            var deadline = DateTime.UtcNow + timeout;
            var delay = TimeSpan.FromMilliseconds(100);
            while (!await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT pg_try_advisory_lock(@key)", new { key = SchemaLockKey },
                       cancellationToken: cancellationToken)))
            {
                if (DateTime.UtcNow >= deadline)
                    throw new TimeoutException($"Another ContextIndex process is changing the schema of database '{builder.Database}' " +
                                               $"(advisory lock held); gave up after {timeout.TotalSeconds:0} s.");
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 2000));
            }
            return new AdvisoryLock(connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task CreateDatabaseAsync(NpgsqlConnectionStringBuilder target, CancellationToken cancellationToken)
    {
        var maintenance = new NpgsqlConnectionStringBuilder(target.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        try
        {
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{target.Database!.Replace("\"", "\"\"", StringComparison.Ordinal)}\"", connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase
                                           || ex is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "pg_database_datname_index" })
        {
            // Created concurrently by another process (a simultaneous CREATE DATABASE fails with a unique violation instead).
        }
    }

    private sealed class AdvisoryLock(NpgsqlConnection connection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
                command.Parameters.AddWithValue("key", SchemaLockKey);
                await command.ExecuteScalarAsync();
            }
            catch (NpgsqlException)
            {
                // Closing the session releases the lock anyway.
            }
            await connection.DisposeAsync();
        }
    }

    public async Task<DatabaseRolePrivileges?> GetRolePrivilegesAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
            NpgsqlConnection connection;
            try
            {
                connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName && !string.Equals(builder.Database, "postgres", StringComparison.Ordinal))
            {
                // The management database is created on first start: read the role through the maintenance database.
                builder.Database = "postgres";
                connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);
            }
            await using (connection)
            {
                var role = await connection.QuerySingleAsync<(string Name, bool CreateDb, bool Super)>(new CommandDefinition(
                    "SELECT rolname, rolcreatedb, rolsuper FROM pg_roles WHERE rolname = current_user", cancellationToken: cancellationToken));
                return new DatabaseRolePrivileges(role.Name, role.CreateDb, role.Super);
            }
        }
        catch (Exception ex) when (ex is NpgsqlException or ArgumentException or TimeoutException or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task<Storage.PostgresSetupFacts?> GetSetupFactsAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
            NpgsqlConnection connection;
            try
            {
                connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName && !string.Equals(builder.Database, "postgres", StringComparison.Ordinal))
            {
                // The management database is created on first start: read the server through the maintenance database.
                builder.Database = "postgres";
                connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);
            }
            await using (connection)
            {
                return await PostgresSetupFactsReader.ReadAsync(connection, builder.Host, builder.Port,
                    ct => PostgresSetupFactsReader.VectorInTemplate1Async(builder, ct), cancellationToken);
            }
        }
        catch (Exception ex) when (ex is NpgsqlException or ArgumentException or TimeoutException or InvalidOperationException or System.Data.DataException)
        {
            return null;
        }
    }

    public async Task<(bool Success, string Message)> TestConnectionAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            var server = $"PostgreSQL {connection.ServerVersion}";
            if (connection.PostgreSqlVersion.Major < MinimumServerMajorVersion)
                return (false, $"{server} is not supported; PostgreSQL {MinimumServerMajorVersion} or later is required.");

            var installed = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT extversion FROM pg_extension WHERE extname = 'vector'", cancellationToken: cancellationToken));
            if (installed is not null) return (true, $"{server} with pgvector {installed}.");

            var available = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT default_version FROM pg_available_extensions WHERE name = 'vector'", cancellationToken: cancellationToken));
            if (available is null)
                return (false, $"{server} is reachable, but the pgvector extension is not installed on the server.");

            // The migration runs CREATE EXTENSION; verify that this user may do so without changing the database.
            await using var tx = await connection.BeginTransactionAsync(cancellationToken);
            try
            {
                await connection.ExecuteAsync(new CommandDefinition("CREATE EXTENSION IF NOT EXISTS vector", transaction: tx, cancellationToken: cancellationToken));
            }
            catch (PostgresException ex)
            {
                return (false, $"{server} has pgvector {available} available, but this user cannot enable it ({ex.MessageText}). " +
                               "Ask a database administrator to run: CREATE EXTENSION vector;");
            }
            finally
            {
                await tx.RollbackAsync(cancellationToken);
            }
            return (true, $"{server}; pgvector {available} is available and will be enabled when the database is initialized.");
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            // The database is created on first start (migrations), so a missing database is fine as long as the server
            // is reachable with these credentials: check the server through its maintenance database instead.
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            var name = builder.Database;
            if (string.Equals(name, "postgres", StringComparison.Ordinal)) return (false, ex.MessageText);
            builder.Database = "postgres";
            var (success, message) = await TestConnectionAsync(builder.ConnectionString, cancellationToken);
            return success ? (true, $"Database '{name}' does not exist yet and will be created when ContextIndex starts. {message}") : (false, ex.MessageText);
        }
        catch (NpgsqlException ex)
        {
            return (false, ex.Message);
        }
        catch (ArgumentException ex)
        {
            // Malformed connection string.
            return (false, ex.Message);
        }
    }
}

/// <summary>Used by "dotnet ef migrations add" for the PostgreSQL migrations assembly (no server connection is needed).</summary>
public sealed class PostgreSqlDesignTimeFactory : IDesignTimeDbContextFactory<ContextIndexDbContext>
{
    public ContextIndexDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new PostgreSqlProviderModule().ConfigureDbContext(options, "Host=localhost;Database=contextindex_design;Username=contextindex");
        options.UseOpenIddict();
        options.ReplaceService<IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }
}
