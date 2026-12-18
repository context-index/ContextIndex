// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Web;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// Connection test results are service messages (the UI translates them): Administration → Database (management database test) and the
/// PostgreSQL connection checks. No server texts in English, no exception type names, and "not reachable" only when it was not reached.
/// </summary>
public sealed class ConnectionTestMessageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ConnectorSettings Settings(string host = "db.example.test", int port = 5432) =>
        new() { Host = host, Port = port, Username = "contextindex", Password = "x" };

    private static void AssertServiceMessage(string message, string expectedCode)
    {
        var match = ServiceMessageLocalizer.Match(message);
        Assert.True(match is not null, $"not a service message: {message}");
        Assert.Equal(expectedCode, match.Value.Code);
    }

    [Fact]
    public void A_full_server_fails_the_sign_in_with_an_explanation_instead_of_the_server_text()
    {
        var full = new PostgresException("sorry, too many clients already", "FATAL", "FATAL", PostgresErrorCodes.TooManyConnections);
        var (connectivity, authentication, tls, message) = PostgreSqlServerConnector.Classify(full, Settings());
        Assert.Equal(CheckStatus.Verified, connectivity);
        // Failed (not "not tested"): the check blocks provisioning and names the reason in the notification of the recurring check.
        Assert.Equal(CheckStatus.Failed, authentication);
        Assert.Null(tls);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgTooManyClients, "db.example.test:5432"), message);
        Assert.DoesNotContain("sorry", message, StringComparison.Ordinal);

        var starting = new PostgresException("the database system is starting up", "FATAL", "FATAL", PostgresErrorCodes.CannotConnectNow);
        var result = PostgreSqlServerConnector.Classify(starting, Settings());
        Assert.Equal(CheckStatus.Failed, result.Authentication);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgNotAcceptingConnections, "db.example.test:5432"), result.Message);
    }

    [Fact]
    public void An_unclassified_failure_does_not_name_the_exception_type()
    {
        var (connectivity, _, _, message) = PostgreSqlServerConnector.Classify(new NpgsqlException("Exception while reading from stream"), Settings());
        Assert.Equal(CheckStatus.Failed, connectivity);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgCannotConnect, "db.example.test:5432"), message);
        Assert.DoesNotContain("Exception", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_is_reported_as_unreachable_and_a_reached_one_is_not()
    {
        // Nothing listens on port 1 of the loopback address: refused, on every operating system.
        var connector = new PostgreSqlServerConnector();
        var unreachable = await connector.TestAsync(Settings("127.0.0.1", 1) with { ConnectTimeoutSeconds = 5 }, new ConnectorTestOptions(), Ct);
        Assert.Equal(CheckStatus.Failed, unreachable.Status(ConnectorCheckIds.Connectivity));
        Assert.Equal(ServiceMessages.PgNotTestedUnreachable, unreachable.Checks.Single(c => c.Id == ConnectorCheckIds.Authentication).Message);
        AssertServiceMessage(unreachable.Checks.Single(c => c.Id == ConnectorCheckIds.Connectivity).Message, nameof(ServiceMessages.PgRefused));
        Assert.NotEmpty(unreachable.BlockingProblems());
    }

    [Fact]
    public async Task The_management_database_test_reports_service_messages()
    {
        var module = new PostgreSqlProviderModule();
        var (refusedOk, refused) = await module.TestConnectionAsync("Host=127.0.0.1;Port=1;Username=contextindex;Password=x;Timeout=5", Ct);
        Assert.False(refusedOk);
        AssertServiceMessage(refused, nameof(ServiceMessages.PgRefused));

        var (invalidOk, invalid) = await module.TestConnectionAsync("Host=127.0.0.1;NoSuchKeyword=1", Ct);
        Assert.False(invalidOk);
        AssertServiceMessage(invalid, nameof(ServiceMessages.DbConnectionStringInvalid));

        // SQLite opens only a file directly in the data directory.
        var data = Path.Combine(Path.GetTempPath(), "ci-conn-test-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var paths = new Infrastructure.Configuration.DataPaths(data);
            var (sqliteOk, sqliteMessage) = await new SqliteProviderModule().TestConnectionAsync("Data Source=management.db;Pooling=False", paths, Ct);
            Assert.True(sqliteOk, sqliteMessage);
            AssertServiceMessage(sqliteMessage, nameof(ServiceMessages.DbSqliteReady));
            var outside = Path.Combine(Path.GetTempPath(), "ci-conn-test-outside-" + Guid.NewGuid().ToString("N")[..8] + ".db");
            var (outsideOk, outsideMessage) = await new SqliteProviderModule().TestConnectionAsync($"Data Source={outside}", paths, Ct);
            Assert.False(outsideOk);
            Assert.Equal(ServiceMessages.DbSqliteFileRefused, outsideMessage);
            Assert.False(File.Exists(outside));
        }
        finally
        {
            Directory.Delete(data, recursive: true);
        }

        // With a server: a database that does not exist yet (created on start), and the server itself.
        if (PostgresTestDatabase.ServerConnectionString is not { } server) return;
        var missing = new NpgsqlConnectionStringBuilder(server) { Database = "ci_missing_" + Guid.NewGuid().ToString("N")[..8] }.ConnectionString;
        var (missingOk, missingMessage) = await module.TestConnectionAsync(missing, Ct);
        Assert.True(missingOk, missingMessage);
        AssertServiceMessage(missingMessage, nameof(ServiceMessages.DbDatabaseCreatedOnStart));
        // The nested result is a service message too (translated as an argument).
        var nested = ServiceMessageLocalizer.Match(missingMessage)!.Value.Arguments[1];
        Assert.NotNull(ServiceMessageLocalizer.Match(nested));
    }

    [Fact]
    public async Task A_role_at_its_connection_limit_is_explained_on_the_sign_in_check_and_in_the_management_test()
    {
        Assert.SkipWhen(!PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        var server = PostgresTestDatabase.ServerConnectionString!;
        var role = "ci_t_limit_" + Guid.NewGuid().ToString("N")[..8];
        var password = "Lim-" + Guid.NewGuid().ToString("N")[..12];
        await using (var admin = new NpgsqlConnection(server))
        {
            await admin.OpenAsync(Ct);
            await using var create = new NpgsqlCommand($"CREATE ROLE {role} LOGIN CONNECTION LIMIT 0 PASSWORD '{password}'", admin);
            await create.ExecuteNonQueryAsync(Ct);
        }
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(server) { Username = role, Password = password, Database = "postgres", Pooling = false };
            var (ok, message) = await new PostgreSqlProviderModule().TestConnectionAsync(builder.ConnectionString, Ct);
            Assert.False(ok);
            Assert.Equal(ServiceMessages.Format(ServiceMessages.PgTooManyClients, $"{builder.Host}:{builder.Port}"), message);

            var report = await new PostgreSqlServerConnector().TestAsync(new ConnectorSettings
            {
                Host = builder.Host!, Port = builder.Port, Username = role, Password = password, SslMode = ConnectorSslModes.Prefer,
                CertificateValidation = ConnectorCertificateValidation.None,
            }, new ConnectorTestOptions(), Ct);
            Assert.Equal(CheckStatus.Verified, report.Status(ConnectorCheckIds.Connectivity));
            Assert.Equal(CheckStatus.Failed, report.Status(ConnectorCheckIds.Authentication));
            Assert.Contains(ServiceMessages.Format(ServiceMessages.PgTooManyClients, $"{builder.Host}:{builder.Port}"), report.BlockingProblems());
            Assert.DoesNotContain(report.Checks, c => c.Message == ServiceMessages.PgNotTestedUnreachable);
        }
        finally
        {
            await using var admin = new NpgsqlConnection(server);
            await admin.OpenAsync(Ct);
            await using var drop = new NpgsqlCommand($"DROP ROLE IF EXISTS {role}", admin);
            await drop.ExecuteNonQueryAsync(Ct);
        }
    }
}
