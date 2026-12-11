// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ContextIndex.TestSupport;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// The PostgreSQL init script of the Docker Compose overlays (<c>docker/postgres/initdb/10-contextindex.sh</c>), run as the superuser
/// of the server of <c>CONTEXTINDEX_TEST_POSTGRES</c>: the application role it creates is no superuser, has CREATEDB, owns the
/// management database, can create project databases that have pgvector, and passes every check of the application's PostgreSQL
/// connection test, including the provisioning test. The SQL blocks between the script's markers are executed with the psql
/// features they use (<c>\getenv</c>, <c>\connect</c>, <c>:"identifier"</c> and <c>:'literal'</c> variables).
/// </summary>
public sealed partial class DockerInitScriptTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static NpgsqlConnectionStringBuilder Server => new(PostgresTestDatabase.ServerConnectionString!);

    [GeneratedRegex(@":(?<quote>[""'])(?<name>[A-Za-z_][A-Za-z0-9_]*)\k<quote>", RegexOptions.CultureInvariant)]
    private static partial Regex PsqlVariable();

    private static string ScriptPath()
    {
        var root = PluginLoaderTests.FindRepositoryRoot() ?? throw new InvalidOperationException("Repository root not found.");
        return Path.Combine(root, "docker", "postgres", "initdb", "10-contextindex.sh");
    }

    /// <summary>The SQL between <c>-- {marker}:begin</c> and <c>-- {marker}:end</c> of the script.</summary>
    private static string Block(string script, string marker)
    {
        var begin = script.IndexOf($"-- {marker}:begin", StringComparison.Ordinal);
        var end = script.IndexOf($"-- {marker}:end", StringComparison.Ordinal);
        Assert.True(begin >= 0 && end > begin, $"marker {marker} not found in the init script");
        return script[begin..end];
    }

    /// <summary>
    /// Runs a psql block as the server's superuser: <c>\getenv</c> reads <paramref name="environment"/>, <c>\connect</c> switches the
    /// database, <c>\set</c> and <c>\if :{?name}</c>/<c>\endif</c> work as in psql; every other line belongs to an SQL statement that ends
    /// with <c>;</c> outside of dollar quotes.
    /// </summary>
    private static async Task RunPsqlAsync(string sql, Dictionary<string, string> variables, IReadOnlyDictionary<string, string> environment,
        string database = "postgres")
    {
        var statement = new StringBuilder();
        var inDollarQuote = false;
        var skipping = false;
        NpgsqlConnection? connection = null;
        try
        {
            foreach (var raw in sql.Split('\n'))
            {
                var line = raw.TrimEnd('\r').Trim();
                if (!inDollarQuote && (line.Length == 0 || line.StartsWith("--", StringComparison.Ordinal))) continue;
                if (!inDollarQuote && line.StartsWith('\\'))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    switch (parts[0])
                    {
                        case "\\if":
                            // Only the form ":{?name}" (is the variable set) is used.
                            skipping = !variables.ContainsKey(parts[1].TrimStart(':', '{', '?').TrimEnd('}'));
                            break;
                        case "\\endif":
                            skipping = false;
                            break;
                        case "\\set" when !skipping:
                            if (parts[1] != "ON_ERROR_STOP") variables[parts[1]] = parts[2];
                            break;
                        case "\\getenv" when !skipping:
                            variables[parts[1]] = environment[parts[2]];
                            break;
                        case "\\connect" when !skipping:
                            database = Substitute(parts[1], variables).Trim('"');
                            if (connection is not null) await connection.DisposeAsync();
                            connection = null;
                            break;
                        case "\\set" or "\\getenv" or "\\connect":
                            break;
                        default:
                            Assert.Fail($"psql command {parts[0]} is not emulated by the test");
                            break;
                    }
                    continue;
                }
                if (skipping) continue;
                statement.AppendLine(line);
                // psql does not interpolate variables inside dollar quotes, and a statement ends at ';' outside of them.
                if (line.Split("$$").Length % 2 == 0) inDollarQuote = !inDollarQuote;
                if (inDollarQuote || !line.EndsWith(';')) continue;
                connection ??= await OpenAsync(database);
                await using var command = new NpgsqlCommand(Substitute(statement.ToString(), variables), connection);
                await command.ExecuteNonQueryAsync(Ct);
                statement.Clear();
            }
            Assert.True(statement.ToString().Trim().Length == 0, "unterminated SQL statement: " + statement);
        }
        finally
        {
            if (connection is not null) await connection.DisposeAsync();
        }
    }

    /// <summary>psql interpolation: <c>:"name"</c> as a quoted identifier, <c>:'name'</c> as a quoted literal (not inside <c>$$</c>).</summary>
    private static string Substitute(string sql, IReadOnlyDictionary<string, string> variables) =>
        string.Join("$$", sql.Split("$$").Select((part, index) => index % 2 == 1 ? part : SubstituteOutsideQuotes(part, variables)));

    private static string SubstituteOutsideQuotes(string sql, IReadOnlyDictionary<string, string> variables) =>
        PsqlVariable().Replace(sql, match =>
        {
            var value = variables[match.Groups["name"].Value];
            return match.Groups["quote"].Value == "\""
                ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
                : "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
        });

    private static async Task<NpgsqlConnection> OpenAsync(string database, string? username = null, string? password = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(Server.ConnectionString) { Database = database, Pooling = false };
        if (username is not null)
        {
            builder.Username = username;
            builder.Password = password;
        }
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static async Task<T> ScalarAsync<T>(string sql, string database = "postgres", string? username = null, string? password = null)
    {
        await using var connection = await OpenAsync(database, username, password);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task ExecuteAsync(string sql, string database = "postgres", string? username = null, string? password = null)
    {
        await using var connection = await OpenAsync(database, username, password);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    [PostgresFact]
    public async Task The_init_script_creates_an_application_role_without_superuser_that_passes_every_connection_check()
    {
        var script = await File.ReadAllTextAsync(ScriptPath(), Ct);
        var suffix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var appUser = "ci_t_dkapp_" + suffix;
        var runtimeUser = "ci_t_dkrt_" + suffix;
        var management = TestPostgresDatabases.NewName("dkmgmt");
        var projectDatabase = TestPostgresDatabases.NewName("dkproj");
        // Quotes and a dollar sign: the password is passed as a psql literal, never spliced into SQL text.
        var appPassword = "Dk-'\"$" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var runtimePassword = "Rt-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var hadTemplateVector = await ScalarAsync<long>("SELECT COUNT(*) FROM pg_extension WHERE extname = 'vector'", "template1") > 0;
        try
        {
            await RunPsqlAsync(Block(script, "contextindex-init"),
                new Dictionary<string, string>(StringComparer.Ordinal) { ["app_user"] = appUser, ["app_database"] = management },
                new Dictionary<string, string>(StringComparer.Ordinal) { ["CONTEXTINDEX_INIT_PASSWORD"] = appPassword });
            await RunPsqlAsync(Block(script, "contextindex-init-runtime"),
                new Dictionary<string, string>(StringComparer.Ordinal) { ["runtime_user"] = runtimeUser },
                new Dictionary<string, string>(StringComparer.Ordinal) { ["CONTEXTINDEX_INIT_RUNTIME_PASSWORD"] = runtimePassword });

            // The role: CREATEDB, nothing else.
            Assert.Equal("f,t,f,f,f", await ScalarAsync<string>(
                $"SELECT concat_ws(',', rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls) FROM pg_roles WHERE rolname = '{appUser}'"));
            Assert.Equal("f,f,f", await ScalarAsync<string>(
                $"SELECT concat_ws(',', rolsuper, rolcreatedb, rolcreaterole) FROM pg_roles WHERE rolname = '{runtimeUser}'"));
            Assert.Equal(appUser, await ScalarAsync<string>($"SELECT pg_get_userbyid(datdba)::text FROM pg_database WHERE datname = '{management}'"));
            Assert.Equal(1L, await ScalarAsync<long>("SELECT COUNT(*) FROM pg_extension WHERE extname = 'vector'", "template1"));
            Assert.Equal(1L, await ScalarAsync<long>("SELECT COUNT(*) FROM pg_extension WHERE extname = 'vector'", management));

            // As the application role: not a superuser, and a new database (a project database) has pgvector from template1.
            Assert.False(await ScalarAsync<bool>("SELECT rolsuper FROM pg_roles WHERE rolname = current_user", management, appUser, appPassword));
            await ExecuteAsync($"CREATE DATABASE \"{projectDatabase}\"", management, appUser, appPassword);
            Assert.Equal(1L, await ScalarAsync<long>("SELECT COUNT(*) FROM pg_extension WHERE extname = 'vector'", projectDatabase, appUser, appPassword));
            await ExecuteAsync("CREATE TABLE probe (id int PRIMARY KEY, embedding vector(3)); INSERT INTO probe VALUES (1, '[1,2,3]');" +
                               "CREATE INDEX ON probe USING hnsw (embedding vector_cosine_ops);", projectDatabase, appUser, appPassword);
            Assert.Equal(1L, await ScalarAsync<long>("SELECT COUNT(*) FROM probe WHERE embedding <=> '[1,2,3]' < 0.01", projectDatabase, appUser, appPassword));

            // The management database: the provider module accepts the role, and the migrations create the schema as it.
            var managementConnection = new NpgsqlConnectionStringBuilder(Server.ConnectionString)
            {
                Database = management, Username = appUser, Password = appPassword,
            }.ConnectionString;
            var module = new PostgreSqlProviderModule();
            var (tested, testMessage) = await module.TestConnectionAsync(managementConnection, Ct);
            Assert.True(tested, testMessage);
            var privileges = Assert.IsType<DatabaseRolePrivileges>(await module.GetRolePrivilegesAsync(managementConnection, Ct));
            Assert.True(privileges.CanCreateDatabases);
            Assert.False(privileges.Superuser);
            var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
            module.ConfigureDbContext(options, managementConnection);
            options.UseOpenIddict();
            options.ReplaceService<IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
            await using (var db = new ContextIndexDbContext(options.Options))
            {
                await db.Database.MigrateAsync(Ct);
                Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
            }

            // The saved PostgreSQL connection as Docker users enter it (no TLS inside the Compose network), with the runtime role and
            // the provisioning test: every check passes.
            var settings = new ConnectorSettings
            {
                Host = Server.Host!, Port = Server.Port, Username = appUser, Password = appPassword,
                RuntimeUsername = runtimeUser, RuntimePassword = runtimePassword,
                SslMode = ConnectorSslModes.Disable, CertificateValidation = ConnectorCertificateValidation.None, ConnectTimeoutSeconds = 10,
                MaintenanceDatabase = "postgres",
            };
            var report = await new PostgreSqlServerConnector().TestAsync(settings, new ConnectorTestOptions { AllowProvisioningProbe = true }, Ct);
            var problems = report.Checks.Where(c => c.Status is CheckStatus.Failed or CheckStatus.NotPermitted).Select(c => $"{c.Id}: {c.Message}").ToList();
            Assert.True(problems.Count == 0, string.Join("; ", problems));
            Assert.True(report.CanProvision);
            foreach (var id in new[]
                     {
                         ConnectorCheckIds.Connectivity, ConnectorCheckIds.Authentication, ConnectorCheckIds.ServerVersion, ConnectorCheckIds.CreateDatabase,
                         ConnectorCheckIds.PgvectorAvailable, ConnectorCheckIds.PgvectorInstallable, ConnectorCheckIds.SchemaPrivileges,
                         ConnectorCheckIds.RuntimeRole, ConnectorCheckIds.ProvisioningProbe,
                     })
                Assert.True(report.Status(id) == CheckStatus.Verified, $"{id}: {report.Status(id)} {report.Checks.FirstOrDefault(c => c.Id == id)?.Message}");
            // TLS is switched off in this profile (no certificate inside the Compose network), so it is not tested.
            Assert.Equal(CheckStatus.Unknown, report.Status(ConnectorCheckIds.Tls));
            Assert.False(Assert.IsType<PostgresSetupFacts>(report.SetupFacts).Superuser);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = await OpenAsync("postgres");
            foreach (var sql in new[]
                     {
                         $"DROP DATABASE IF EXISTS \"{projectDatabase}\" WITH (FORCE)", $"DROP DATABASE IF EXISTS \"{management}\" WITH (FORCE)",
                         $"DROP ROLE IF EXISTS \"{runtimeUser}\"", $"DROP ROLE IF EXISTS \"{appUser}\"",
                     })
            {
                await using var command = new NpgsqlCommand(sql, admin);
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
            if (!hadTemplateVector)
            {
                await using var template = await OpenAsync("template1");
                await using var drop = new NpgsqlCommand("DROP EXTENSION IF EXISTS vector", template);
                await drop.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// An installation created before the init script existed (everything owned by the superuser the app connected as) is moved to a
    /// new application role with <c>docker/postgres/transfer-ownership.sql</c> (docs/UPGRADING.md): afterwards the role migrates and
    /// changes the management database and opens and changes the project database's knowledge schema, and nothing the app created is
    /// still owned by the superuser.
    /// </summary>
    [PostgresFact]
    public async Task The_ownership_transfer_moves_an_existing_superuser_installation_to_the_application_role()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var transfer = await File.ReadAllTextAsync(Path.Combine(root, "docker", "postgres", "transfer-ownership.sql"), Ct);
        var suffix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var oldOwner = "ci_t_dkold_" + suffix;
        var appUser = "ci_t_dknew_" + suffix;
        var runtimeUser = "ci_t_dknrt_" + suffix;
        var management = TestPostgresDatabases.NewName("dkomgmt");
        var project = TestPostgresDatabases.NewName("dkoproj");
        var password = "Tr-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        try
        {
            // The old layout: the app's role is a superuser and owns the management database and a project database.
            await ExecuteAsync($"CREATE ROLE \"{oldOwner}\" LOGIN SUPERUSER PASSWORD '{password}'; CREATE ROLE \"{appUser}\" LOGIN CREATEDB PASSWORD '{password}'; " +
                               $"CREATE ROLE \"{runtimeUser}\" LOGIN PASSWORD '{password}';");
            await ExecuteAsync($"CREATE DATABASE \"{management}\" OWNER \"{oldOwner}\"");
            await ExecuteAsync($"CREATE DATABASE \"{project}\" OWNER \"{oldOwner}\"");
            await using (var db = ManagementContext(management, oldOwner, password))
                await db.Database.MigrateAsync(Ct);
            using (var store = new PostgresKnowledgeStore(ConnectionString(project, oldOwner, password)))
                await store.InitializeAsync(Ct);

            foreach (var database in new[] { management, project })
                await RunPsqlAsync(transfer,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["new_owner"] = appUser, ["runtime_user"] = runtimeUser },
                    new Dictionary<string, string>(StringComparer.Ordinal), database);

            foreach (var database in new[] { management, project })
            {
                Assert.Equal(appUser, await ScalarAsync<string>($"SELECT pg_get_userbyid(datdba)::text FROM pg_database WHERE datname = '{database}'"));
                // Nothing the app created is left with the old owner (pgvector's own objects belong to the extension).
                Assert.Equal(0L, await ScalarAsync<long>($"""
                    SELECT COUNT(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE c.relowner = '{oldOwner}'::regrole AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_toast%'
                      AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid AND d.deptype = 'e')
                    """, database));
                Assert.True(await ScalarAsync<long>($"SELECT COUNT(*) FROM pg_class WHERE relowner = '{appUser}'::regrole AND relkind = 'r'", database) > 5);
                Assert.Equal(2L, await ScalarAsync<long>(
                    $"SELECT COUNT(*) FROM pg_default_acl WHERE defaclrole = '{appUser}'::regrole AND array_to_string(defaclacl, ',') LIKE '%{runtimeUser}=%'", database));
            }

            // The application role (no superuser) now runs the app's schema work in both databases.
            await using (var db = ManagementContext(management, appUser, password))
            {
                await db.Database.MigrateAsync(Ct);
                Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"__EFMigrationsHistory\" ADD COLUMN ownership_probe int; ALTER TABLE \"__EFMigrationsHistory\" DROP COLUMN ownership_probe;", Ct);
            }
            using (var store = new PostgresKnowledgeStore(ConnectionString(project, appUser, password)))
                await store.InitializeAsync(Ct);
            await ExecuteAsync("CREATE TABLE ownership_probe (id int); DROP TABLE ownership_probe;", project, appUser, password);
            // The role still cannot do what only a superuser may (read the server's files).
            var denied = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync<string>("SELECT pg_read_file('postgresql.conf')", project, appUser, password));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = await OpenAsync("postgres");
            foreach (var sql in new[]
                     {
                         $"DROP DATABASE IF EXISTS \"{project}\" WITH (FORCE)", $"DROP DATABASE IF EXISTS \"{management}\" WITH (FORCE)",
                         $"DROP ROLE IF EXISTS \"{runtimeUser}\"", $"DROP ROLE IF EXISTS \"{appUser}\"", $"DROP ROLE IF EXISTS \"{oldOwner}\"",
                     })
            {
                await using var command = new NpgsqlCommand(sql, admin);
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
    }

    private static string ConnectionString(string database, string username, string password) =>
        new NpgsqlConnectionStringBuilder(Server.ConnectionString) { Database = database, Username = username, Password = password }.ConnectionString;

    private static ContextIndexDbContext ManagementContext(string database, string username, string password)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new PostgreSqlProviderModule().ConfigureDbContext(options, ConnectionString(database, username, password));
        options.UseOpenIddict();
        options.ReplaceService<IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    [Fact]
    public void The_init_script_reads_passwords_from_the_environment_and_refuses_to_run_without_one()
    {
        var script = File.ReadAllText(ScriptPath());
        // No password on a command line (visible in the process list) and no default password.
        Assert.DoesNotContain("app_password=", script, StringComparison.Ordinal);
        Assert.Contains(@"\getenv app_password CONTEXTINDEX_INIT_PASSWORD", script, StringComparison.Ordinal);
        Assert.Contains("CONTEXTINDEX_DB_PASSWORD is not set", script, StringComparison.Ordinal);
        Assert.Contains("CREATE ROLE :\"app_user\" LOGIN CREATEDB NOSUPERUSER", script, StringComparison.Ordinal);
        // Shell scripts run in Linux containers: LF line endings only (.gitattributes).
        Assert.DoesNotContain('\r', script);
    }
}
