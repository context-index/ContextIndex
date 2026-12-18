// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net.Sockets;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Failure = ContextIndex.Infrastructure.PostgreSql.PostgreSqlServerConnector.ConnectionFailure;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// What Database connection checks and the plugin catalog write to the application log (CodeQL cs/cleartext-storage-of-sensitive-information,
/// alerts 79 to 83): a server and a role only rebuilt from the characters of server and role names, a failed connection test as the kind of
/// failure (decided from the exception alone), a failed recurring check as the ids of the failed checks, and a refused catalog signature as a
/// fixed description. The messages with roles, servers and server answers stay in the check report and the notification.
/// </summary>
public sealed class ConnectorLogTextTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Server_and_role_names_for_logs_are_rebuilt_from_name_characters()
    {
        Assert.Equal("db.example.test:5432", ConnectorSettings.LogServer("db.example.test", 5432));
        Assert.Equal("[::1]:1", ConnectorSettings.LogServer("[::1]", 1));
        Assert.Equal("bad?host?x?1?:70000", ConnectorSettings.LogServer("bad host;x=1\n", 70000));
        Assert.Equal(":5432", ConnectorSettings.LogServer(null, 5432));
        Assert.Equal("ci_owner", ConnectorSettings.LogName("ci_owner"));
        Assert.Equal("a??b?", ConnectorSettings.LogName("a\r\nb'"));
        Assert.Equal("", ConnectorSettings.LogName(null));
        Assert.Equal(253, ConnectorSettings.LogName(new string('r', 400)).Length);
    }

    [Fact]
    public void The_kind_of_a_connection_failure_comes_from_the_exception_alone()
    {
        Assert.Equal(Failure.SignInRejected, Kind(new PostgresException("rejected", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword)));
        Assert.Equal(Failure.SignInRejected, Kind(new PostgresException("rejected", "FATAL", "FATAL", PostgresErrorCodes.InvalidAuthorizationSpecification)));
        Assert.Equal(Failure.MaintenanceDatabaseMissing, Kind(new PostgresException("no db", "FATAL", "FATAL", PostgresErrorCodes.InvalidCatalogName)));
        Assert.Equal(Failure.TooManyClients, Kind(new PostgresException("full", "FATAL", "FATAL", PostgresErrorCodes.TooManyConnections)));
        Assert.Equal(Failure.NotAcceptingConnections, Kind(new PostgresException("starting", "FATAL", "FATAL", PostgresErrorCodes.CannotConnectNow)));
        Assert.Equal(Failure.ServerRejected, Kind(new PostgresException("denied", "FATAL", "FATAL", PostgresErrorCodes.InsufficientPrivilege)));
        Assert.Equal(Failure.ListenTimeout, Kind(new TimeoutException()));
        Assert.Equal(Failure.Refused, Kind(new NpgsqlException("failed", new SocketException((int)SocketError.ConnectionRefused))));
        Assert.Equal(Failure.HostUnknown, Kind(new NpgsqlException("failed", new SocketException((int)SocketError.HostNotFound))));
        Assert.Equal(Failure.TimedOut, Kind(new NpgsqlException("failed", new SocketException((int)SocketError.TimedOut))));
        Assert.Equal(Failure.ConnectTimeout, Kind(new NpgsqlException("failed", new TimeoutException())));
        Assert.Equal(Failure.TlsHandshake, Kind(new NpgsqlException("failed", new System.Security.Authentication.AuthenticationException("tls"))));
        Assert.Equal(Failure.TlsNotNegotiated, Kind(new NpgsqlException("SSL connection is required")));
        Assert.Equal(Failure.CannotConnect, Kind(new NpgsqlException("Exception while reading from stream")));

        static Failure Kind(Exception ex) => PostgreSqlServerConnector.Failure(ex).Kind;
    }

    [Fact]
    public void The_check_messages_still_name_the_role_the_server_and_the_server_answer()
    {
        var settings = new ConnectorSettings { Host = "db.example.test", Port = 5432, Username = "ci_owner", Password = "x" };
        var signIn = PostgreSqlServerConnector.Classify(new PostgresException("rejected", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword), settings);
        Assert.Equal((CheckStatus.Verified, CheckStatus.Failed), (signIn.Connectivity, signIn.Authentication));
        Assert.Null(signIn.Tls);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgAuthFailed, "ci_owner"), signIn.Message);

        var denied = PostgreSqlServerConnector.Classify(new PostgresException("permission denied", "FATAL", "FATAL", PostgresErrorCodes.InsufficientPrivilege), settings);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgRejected, "permission denied"), denied.Message);

        var tls = PostgreSqlServerConnector.Classify(new NpgsqlException("outer", new NpgsqlException("SSL connection is required")), settings);
        Assert.Equal(CheckStatus.Failed, tls.Tls);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgTlsNotNegotiated, "db.example.test:5432", "SSL connection is required"), tls.Message);

        var refused = PostgreSqlServerConnector.Classify(new NpgsqlException("failed", new SocketException((int)SocketError.ConnectionRefused)), settings);
        Assert.Equal((CheckStatus.Failed, CheckStatus.Unknown), (refused.Connectivity, refused.Authentication));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgRefused, "db.example.test:5432"), refused.Message);
    }

    [Fact]
    public async Task A_failed_connection_test_logs_the_kind_of_failure_and_not_the_message()
    {
        using var logs = new LogCapture();
        using var factory = new LoggerFactory([logs]);
        // Nothing listens on port 1 of the loopback address: refused, on every operating system.
        var settings = new ConnectorSettings
        {
            Host = "127.0.0.1", Port = 1, Username = "ci_log_owner", Password = "Log-Test-Secret-1", ConnectTimeoutSeconds = 5,
            SslMode = ConnectorSslModes.Prefer, CertificateValidation = ConnectorCertificateValidation.None,
        };
        var report = await new PostgreSqlServerConnector(factory.CreateLogger<PostgreSqlServerConnector>()).TestAsync(settings, new ConnectorTestOptions(), Ct);

        var message = report.Checks.Single(c => c.Id == ConnectorCheckIds.Connectivity).Message;
        Assert.Equal(ServiceMessages.Format(ServiceMessages.PgRefused, "127.0.0.1:1"), message);
        var entry = Assert.Single(logs.Entries, e => e.Contains("connector test failed", StringComparison.Ordinal));
        Assert.Contains("ci_log_owner@127.0.0.1:1 (ssl=prefer, validation=none): Refused", entry, StringComparison.Ordinal);
        Assert.DoesNotContain(message, entry, StringComparison.Ordinal);
        Assert.DoesNotContain("Log-Test-Secret-1", logs.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_check_is_logged_by_the_ids_of_the_blocking_checks_in_catalog_order()
    {
        var report = new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.CreateDatabase, CheckStatus.NotPermitted, "role ci_owner cannot create databases"),
                new ConnectorCheck(ConnectorCheckIds.Connectivity, CheckStatus.Verified, "reached"),
                new ConnectorCheck(ConnectorCheckIds.Tls, CheckStatus.Failed, "tls failed"),
                new ConnectorCheck(ConnectorCheckIds.ProjectDatabases, CheckStatus.Failed, "a project database is missing"),
                new ConnectorCheck(ConnectorCheckIds.ProvisioningProbe, CheckStatus.Failed, "probe failed"),
            ],
        };
        Assert.Equal(new[] { ConnectorCheckIds.Tls, ConnectorCheckIds.CreateDatabase }, report.BlockingCheckIds());
        Assert.Equal(new[] { "role ci_owner cannot create databases", "tls failed" }, report.BlockingProblems());
        Assert.Empty(new ConnectorTestReport { Checks = [new ConnectorCheck("unknown-check", CheckStatus.Failed, "x")] }.BlockingCheckIds());
    }

    [Fact]
    public void A_refused_catalog_signature_is_logged_as_a_fixed_description()
    {
        Assert.Equal("no signature", PluginCatalogService.SignatureProblem(PackageSignatureState.Unsigned));
        Assert.Equal("the signature does not verify", PluginCatalogService.SignatureProblem(PackageSignatureState.Invalid));
        Assert.Equal("signed with a key that is not in the trust store", PluginCatalogService.SignatureProblem(PackageSignatureState.Untrusted));
        Assert.Equal("signature accepted", PluginCatalogService.SignatureProblem(PackageSignatureState.Trusted));
    }
}
