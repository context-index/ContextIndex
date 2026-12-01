// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// The facts of the pgvector setup guide against the PostgreSQL server of <c>CONTEXTINDEX_TEST_POSTGRES</c>: version, operating
/// system, superuser, pgvector and template1 are reported by the connection test, the management database test and their HTTP
/// endpoints, read-only and without a password.
/// </summary>
public sealed class PostgresSetupFactsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static NpgsqlConnectionStringBuilder Server => new(PostgresTestDatabase.ServerConnectionString!);

    private static ConnectorSettings Settings(string? username = null, string? password = null) => new()
    {
        Host = Server.Host!, Port = Server.Port, Username = username ?? Server.Username!, Password = password ?? Server.Password ?? "",
        SslMode = ConnectorSslModes.Prefer, CertificateValidation = ConnectorCertificateValidation.None, ConnectTimeoutSeconds = 10,
        MaintenanceDatabase = Server.Database ?? "postgres",
    };

    private static async Task<T> ScalarAsync<T>(string sql, string? database = null)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Server.ConnectionString) { Database = database ?? Server.Database, Pooling = false }.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>What the server reports itself, queried directly as the test's superuser.</summary>
    private static async Task AssertServerFactsAsync(PostgresSetupFacts facts)
    {
        Assert.Equal(await ScalarAsync<int>("SELECT current_setting('server_version_num')::int") / 10000, facts.MajorVersion);
        Assert.True(facts.MajorVersion >= 13, $"major {facts.MajorVersion}");
        Assert.Equal(await ScalarAsync<string>("SELECT current_setting('server_version')"), facts.Version);
        var versionText = await ScalarAsync<string>("SELECT version()");
        Assert.Equal(versionText, facts.VersionText);
        var (platform, os, _) = PostgresSetupFacts.ParseVersionText(versionText);
        Assert.Equal(platform, facts.Platform);
        Assert.Equal(os, facts.OperatingSystem);
        Assert.NotEqual(ServerOperatingSystems.Unknown, facts.OperatingSystem);
        // A server on this machine runs on this machine's operating system.
        if (Server.Host is "127.0.0.1" or "localhost" or "::1")
            Assert.Equal(OperatingSystem.IsWindows() ? ServerOperatingSystems.Windows : OperatingSystem.IsMacOS() ? ServerOperatingSystems.MacOs
                : OperatingSystem.IsLinux() ? ServerOperatingSystems.Linux : facts.OperatingSystem, facts.OperatingSystem);
        var available = await ScalarAsync<object>("SELECT default_version FROM pg_available_extensions WHERE name = 'vector'");
        Assert.Equal(available is DBNull ? PgvectorStatuses.Missing : PgvectorStatuses.Available, facts.PgvectorStatus);
        Assert.Equal(available as string, facts.PgvectorVersion);
        Assert.Equal(await ScalarAsync<long>("SELECT COUNT(*) FROM pg_extension WHERE extname = 'vector'", "template1") > 0, facts.PgvectorInTemplate1);
        Assert.Equal(Server.Host, facts.Host);
        Assert.Equal(Server.Port, facts.Port);
    }

    [PostgresFact]
    public async Task The_connection_test_reports_version_operating_system_superuser_and_pgvector_without_changing_the_server()
    {
        // The test server is shared with other tests and processes that create and drop databases at any time, so "unchanged" is not a
        // count of all databases: the connection test runs as a role of its own (with the configured user's superuser attribute), and a
        // database it had created would be owned by that role.
        var superuser = await ScalarAsync<bool>("SELECT rolsuper FROM pg_roles WHERE rolname = current_user");
        var role = "ci_t_facts_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var password = "Fx-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        await ExecuteAsync($"CREATE ROLE {role} LOGIN CREATEDB {(superuser ? "SUPERUSER" : "NOSUPERUSER")} PASSWORD '{password}'");
        try
        {
            var report = await new PostgreSqlServerConnector().TestAsync(Settings(role, password), new ConnectorTestOptions(), Ct);
            var facts = Assert.IsType<PostgresSetupFacts>(report.SetupFacts);
            await AssertServerFactsAsync(facts);
            Assert.Equal(role, facts.Role);
            Assert.Equal(superuser, facts.Superuser);
            Assert.Equal(0L, await ScalarAsync<long>($"SELECT COUNT(*) FROM pg_database WHERE datdba = (SELECT oid FROM pg_roles WHERE rolname = '{role}')"));

            // Stored with the report as JSON (the profile's last check and the API response) and read back.
            var json = JsonSerializer.Serialize(report, DatabaseConnectorService.Json);
            Assert.Contains("\"setupFacts\":", json, StringComparison.Ordinal);
            Assert.Equal(facts, JsonSerializer.Deserialize<ConnectorTestReport>(json, DatabaseConnectorService.Json)!.SetupFacts);
            Assert.DoesNotContain(password, json, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(Server.Password)) Assert.DoesNotContain(Server.Password, json, StringComparison.Ordinal);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await DropRoleAsync(role);
        }
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var admin = new NpgsqlConnection(Server.ConnectionString);
        await admin.OpenAsync(CancellationToken.None);
        await using var command = new NpgsqlCommand(sql, admin);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    /// <summary>Drops a test role and any database it owns (none, unless the connection test changed the server).</summary>
    private static async Task DropRoleAsync(string role)
    {
        await using var admin = new NpgsqlConnection(Server.ConnectionString);
        await admin.OpenAsync(CancellationToken.None);
        var owned = new List<string>();
        await using (var list = new NpgsqlCommand("SELECT datname FROM pg_database WHERE datdba = (SELECT oid FROM pg_roles WHERE rolname = @role)", admin))
        {
            list.Parameters.AddWithValue("role", role);
            await using var reader = await list.ExecuteReaderAsync(CancellationToken.None);
            while (await reader.ReadAsync(CancellationToken.None)) owned.Add(reader.GetString(0));
        }
        foreach (var database in owned)
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
        await using var dropRole = new NpgsqlCommand($"DROP ROLE IF EXISTS {role}", admin);
        await dropRole.ExecuteNonQueryAsync(CancellationToken.None);
    }

    [PostgresFact]
    public async Task A_role_without_superuser_is_reported_as_such()
    {
        var role = "ci_t_facts_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var password = "Fx-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        await using (var admin = new NpgsqlConnection(Server.ConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var create = new NpgsqlCommand($"CREATE ROLE {role} LOGIN CREATEDB PASSWORD '{password}'", admin);
            await create.ExecuteNonQueryAsync(Ct);
        }
        try
        {
            var report = await new PostgreSqlServerConnector().TestAsync(Settings(role, password), new ConnectorTestOptions(), Ct);
            Assert.Equal(CheckStatus.Verified, report.Status(ConnectorCheckIds.Authentication));
            var facts = Assert.IsType<PostgresSetupFacts>(report.SetupFacts);
            await AssertServerFactsAsync(facts);
            Assert.Equal(role, facts.Role);
            Assert.False(facts.Superuser);
            Assert.DoesNotContain(password, JsonSerializer.Serialize(report, DatabaseConnectorService.Json), StringComparison.Ordinal);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(Server.ConnectionString);
            await admin.OpenAsync(CancellationToken.None);
            await using var drop = new NpgsqlCommand($"DROP ROLE IF EXISTS {role}", admin);
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    [PostgresFact]
    public async Task The_management_database_test_and_both_test_endpoints_return_the_facts()
    {
        // The provider module (Administration → Database), also for a management database that does not exist yet.
        var missing = new NpgsqlConnectionStringBuilder(Server.ConnectionString) { Database = "ci_t_absent_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)) };
        var moduleFacts = Assert.IsType<PostgresSetupFacts>(await new PostgreSqlProviderModule().GetSetupFactsAsync(missing.ConnectionString, Ct));
        await AssertServerFactsAsync(moduleFacts);

        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);

        var management = await admin.PostAsJsonAsync("/api/v1/admin/database/test", new { provider = "postgresql", connectionString = Server.ConnectionString }, Ct);
        Assert.Equal(HttpStatusCode.OK, management.StatusCode);
        var managementJson = await management.Content.ReadAsStringAsync(Ct);
        var result = JsonDocument.Parse(managementJson).RootElement;
        var facts = result.GetProperty("setupFacts");
        Assert.Equal(moduleFacts.MajorVersion, facts.GetProperty("majorVersion").GetInt32());
        Assert.Equal(moduleFacts.OperatingSystem, facts.GetProperty("operatingSystem").GetString());
        Assert.Equal(moduleFacts.Superuser, facts.GetProperty("superuser").GetBoolean());
        Assert.Equal(moduleFacts.PgvectorStatus, facts.GetProperty("pgvectorStatus").GetString());
        // pgvector works on the test server, so nothing blocks it.
        Assert.True(!result.TryGetProperty("pgvectorIssue", out var issue) || issue.ValueKind == JsonValueKind.Null, managementJson);

        var connector = await admin.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql/test", new
        {
            draft = new
            {
                // A server with trust authentication ignores the password (the API requires one for an unsaved profile).
                host = Server.Host, port = Server.Port, username = Server.Username, password = string.IsNullOrEmpty(Server.Password) ? "unused-with-trust" : Server.Password,
                sslMode = "prefer",
                certificateValidation = "none", connectTimeoutSeconds = 10, maintenanceDatabase = Server.Database ?? "postgres",
            },
        }, Ct);
        var connectorJson = await connector.Content.ReadAsStringAsync(Ct);
        Assert.True(connector.StatusCode == HttpStatusCode.OK, connectorJson);
        var reportFacts = JsonDocument.Parse(connectorJson).RootElement.GetProperty("setupFacts");
        Assert.Equal(moduleFacts.MajorVersion, reportFacts.GetProperty("majorVersion").GetInt32());
        Assert.Equal(moduleFacts.Version, reportFacts.GetProperty("version").GetString());
        Assert.Equal(moduleFacts.OperatingSystem, reportFacts.GetProperty("operatingSystem").GetString());
        Assert.Equal(moduleFacts.Superuser, reportFacts.GetProperty("superuser").GetBoolean());
        Assert.Equal(moduleFacts.PgvectorInTemplate1, reportFacts.GetProperty("pgvectorInTemplate1").GetBoolean());
        foreach (var element in new[] { facts, reportFacts })
            Assert.DoesNotContain(element.EnumerateObject(), p => p.Name.Contains("password", StringComparison.OrdinalIgnoreCase));
        foreach (var json in new[] { managementJson, connectorJson })
            if (!string.IsNullOrEmpty(Server.Password)) Assert.DoesNotContain(Server.Password, json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pgvector_issue_of_the_management_database_needs_facts()
    {
        var facts = new PostgresSetupFacts { MajorVersion = 18, PgvectorStatus = PgvectorStatuses.Missing };
        Assert.Null(ContextIndex.Infrastructure.Persistence.ManagementDatabaseService.PgvectorIssueOf(false, null));
        Assert.Equal(PgvectorIssues.Missing, ContextIndex.Infrastructure.Persistence.ManagementDatabaseService.PgvectorIssueOf(false, facts));
        var available = facts with { PgvectorStatus = PgvectorStatuses.Available };
        Assert.Equal(PgvectorIssues.NotInstallable, ContextIndex.Infrastructure.Persistence.ManagementDatabaseService.PgvectorIssueOf(false, available));
        Assert.Null(ContextIndex.Infrastructure.Persistence.ManagementDatabaseService.PgvectorIssueOf(true, available));
        Assert.Null(ContextIndex.Infrastructure.Persistence.ManagementDatabaseService.PgvectorIssueOf(false, available with { Superuser = true }));
    }
}
