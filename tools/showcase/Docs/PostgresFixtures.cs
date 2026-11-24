using Npgsql;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Temporary, reversible states of a PostgreSQL server for the first-run setup screenshots (only with <c>--postgres-admin</c>):
/// <list type="bullet">
/// <item><see cref="NoCreateDbRole"/>: a login role without CREATEDB (the CREATEDB check fails, "Test and use PostgreSQL" is refused).</item>
/// <item><see cref="NoPgvectorRole"/>: a login role with CREATEDB that sees no pgvector. Nothing on the server is uninstalled: the role's
/// search_path in the maintenance database puts a schema first whose views hide the <c>vector</c> rows of
/// <c>pg_available_extensions</c> and <c>pg_available_extension_versions</c> (unqualified names resolve there before pg_catalog).</item>
/// </list>
/// Disposing drops the roles and the schema again. The server is never stopped, restarted or reconfigured.
/// </summary>
public sealed class PostgresFixtures : IAsyncDisposable
{
    public const string NoCreateDbRole = "ctxdocs_user";
    public const string NoPgvectorRole = "ctxdocs_owner";
    private const string ShadowSchema = "ctxdocs_hide_pgvector";
    private const string Marker = "Temporary role of the ContextIndex documentation screenshots (tools/showcase); safe to drop.";

    private readonly NpgsqlConnectionStringBuilder admin;
    private readonly Action<string> log;

    private PostgresFixtures(NpgsqlConnectionStringBuilder admin, Action<string> log)
    {
        this.admin = admin;
        this.log = log;
    }

    public string Host => admin.Host ?? "127.0.0.1";
    public int Port => admin.Port;

    public static async Task<PostgresFixtures> CreateAsync(string adminConnectionString, Action<string> log)
    {
        var builder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres", Pooling = false };
        var fixtures = new PostgresFixtures(builder, log);
        await fixtures.DropAsync();
        await fixtures.ExecuteAsync($"""
            CREATE ROLE {NoCreateDbRole} LOGIN NOCREATEDB NOSUPERUSER;
            CREATE ROLE {NoPgvectorRole} LOGIN CREATEDB NOSUPERUSER;
            COMMENT ON ROLE {NoCreateDbRole} IS '{Marker}';
            COMMENT ON ROLE {NoPgvectorRole} IS '{Marker}';
            CREATE SCHEMA {ShadowSchema};
            CREATE VIEW {ShadowSchema}.pg_available_extensions AS
                SELECT * FROM pg_catalog.pg_available_extensions WHERE name <> 'vector';
            CREATE VIEW {ShadowSchema}.pg_available_extension_versions AS
                SELECT * FROM pg_catalog.pg_available_extension_versions WHERE name <> 'vector';
            GRANT USAGE ON SCHEMA {ShadowSchema} TO {NoPgvectorRole};
            GRANT SELECT ON ALL TABLES IN SCHEMA {ShadowSchema} TO {NoPgvectorRole};
            ALTER ROLE {NoPgvectorRole} IN DATABASE postgres SET search_path = {ShadowSchema}, pg_catalog, public;
            """);
        log($"  PostgreSQL {builder.Host}:{builder.Port}: temporary roles {NoCreateDbRole} and {NoPgvectorRole} created");
        return fixtures;
    }

    public async ValueTask DisposeAsync()
    {
        await DropAsync();
        log("  PostgreSQL: temporary roles and schema dropped");
    }

    /// <summary>Drops what an earlier run created; refuses to touch a role of the same name that this tool did not create.</summary>
    private async Task DropAsync()
    {
        await using (var connection = new NpgsqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync();
            foreach (var role in new[] { NoCreateDbRole, NoPgvectorRole })
            {
                await using var command = new NpgsqlCommand(
                    "SELECT shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @role", connection);
                command.Parameters.AddWithValue("role", role);
                var result = await command.ExecuteScalarAsync();
                if (result is not null && (result as string) != Marker)
                    throw new InvalidOperationException($"The role {role} exists on the server and was not created by this tool; nothing was changed.");
            }
        }
        await ExecuteAsync($"""
            DROP SCHEMA IF EXISTS {ShadowSchema} CASCADE;
            DROP ROLE IF EXISTS {NoCreateDbRole};
            DROP ROLE IF EXISTS {NoPgvectorRole};
            """);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
