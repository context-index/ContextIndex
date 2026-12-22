// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// A PostgreSQL connection string an administrator enters for the management database (Administration → Database, its API and CLI)
/// may name one host and set the documented keywords only; it is rebuilt from the checked values before it is tested or saved.
/// Everything else is refused with a translated service message, never opened, and audited without the string. No test connects to
/// a server (an unreachable port 1 at most).
/// </summary>
public sealed class PostgreSqlEnteredConnectionStringTests : IDisposable
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string Invalid = "The connection string is invalid";
    private readonly string dataDirectory = Path.GetFullPath(Path.Join(Path.GetTempPath(), "ci-pg-entered-" + Guid.NewGuid().ToString("N")[..8], "data"));
    private readonly DataPaths paths;

    public PostgreSqlEnteredConnectionStringTests()
    {
        paths = new DataPaths(dataDirectory);
        Directory.CreateDirectory(paths.CertificatesDirectory);
        File.WriteAllText(Path.Join(paths.CertificatesDirectory, "cloud-ca.pem"), "-----BEGIN CERTIFICATE-----\n");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(dataDirectory)!, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the temporary folder is left behind.
            System.Diagnostics.Trace.TraceWarning($"Could not delete the test folder: {ex.Message}");
        }
    }

    private EnteredConnectionString Check(string connectionString) => new PostgreSqlProviderModule().CheckEnteredConnectionString(connectionString, paths);

    private NpgsqlConnectionStringBuilder Accepted(string connectionString)
    {
        var result = Check(connectionString);
        Assert.True(result.Refusal is null, result.Refusal);
        return new NpgsqlConnectionStringBuilder(result.ConnectionString);
    }

    /// <summary>Refused with <paramref name="expected"/>, or as malformed when Npgsql itself rejects the value.</summary>
    private void AssertRefused(string connectionString, string expected, bool orInvalid = false)
    {
        var result = Check(connectionString);
        Assert.Null(result.ConnectionString);
        Assert.NotNull(result.Refusal);
        if (orInvalid && result.Refusal.StartsWith(Invalid, StringComparison.Ordinal)) return;
        Assert.Equal(expected, result.Refusal);
    }

    [Fact]
    public void The_docker_compose_service_is_accepted_and_rebuilt()
    {
        var entered = "Host=postgres;Database=contextindex;Username=contextindex;Password=secret";
        var result = Check(entered);
        Assert.Equal(entered, result.ConnectionString);
        var rebuilt = Accepted(entered);
        Assert.Equal(("postgres", "contextindex", "contextindex", "secret"), (rebuilt.Host, rebuilt.Database, rebuilt.Username, rebuilt.Password));
    }

    [Fact]
    public void Localhost_with_another_port_and_the_documented_settings_are_kept()
    {
        var rebuilt = Accepted("Server=localhost;Port=5433;DB=contextindex_dev;User ID=ci_admin;PWD=x;Timeout=15;Command Timeout=120;Maximum Pool Size=20");
        Assert.Equal("localhost", rebuilt.Host);
        Assert.Equal(5433, rebuilt.Port);
        Assert.Equal("contextindex_dev", rebuilt.Database);
        Assert.Equal("ci_admin", rebuilt.Username);
        Assert.Equal("x", rebuilt.Password);
        Assert.Equal(15, rebuilt.Timeout);
        Assert.Equal(120, rebuilt.CommandTimeout);
        Assert.Equal(20, rebuilt.MaxPoolSize);
    }

    [Fact]
    public void A_cloud_host_with_tls_and_a_root_certificate_from_the_certificates_folder_is_accepted()
    {
        var rebuilt = Accepted("Host=ci-prod.postgres.database.azure.com;Port=5432;Database=contextindex;Username=ci_admin@ci-prod;Password=p;" +
                               "SSL Mode=VerifyFull;Root Certificate=cloud-ca.pem");
        Assert.Equal("ci-prod.postgres.database.azure.com", rebuilt.Host);
        Assert.Equal("ci_admin@ci-prod", rebuilt.Username);
        Assert.Equal(SslMode.VerifyFull, rebuilt.SslMode);
        Assert.Equal(Path.Join(paths.CertificatesDirectory, "cloud-ca.pem"), rebuilt.RootCertificate);

        Assert.Equal(SslMode.Require, Accepted("Host=db.example.org;SslMode=Require;Trust Server Certificate=true").SslMode);
        Assert.Equal(SslMode.Disable, Accepted("Host=db.example.org;SSL Mode=Disable").SslMode);
    }

    [Theory]
    [InlineData("Host=10.0.0.5", "10.0.0.5")]
    [InlineData("Host=127.0.0.1", "127.0.0.1")]
    [InlineData("Host=host.docker.internal", "host.docker.internal")]
    [InlineData("Host=::1", "::1")]
    [InlineData("Host=[::1]", "::1")]
    [InlineData("Host=2001:DB8::10", "2001:db8::10")]
    [InlineData("Host=::ffff:10.0.0.5", "::ffff:10.0.0.5")]
    public void One_host_name_or_ip_address_is_accepted(string entered, string host) => Assert.Equal(host, Accepted(entered).Host);

    [Fact]
    public void A_password_with_separators_cannot_add_a_keyword()
    {
        var result = Check("Host=db;Password=\"a;Passfile=C:\\x;b='c'\"");
        var rebuilt = new NpgsqlConnectionStringBuilder(result.ConnectionString);
        Assert.Equal("a;Passfile=C:\\x;b='c'", rebuilt.Password);
        Assert.Null(rebuilt.Passfile);
        var keys = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = result.ConnectionString }.Keys.Cast<string>();
        Assert.Equal(new[] { "host", "password" }, keys.Select(k => k.ToLowerInvariant()).Order());
    }

    public static TheoryData<string> RefusedHosts() => new()
    {
        "Database=contextindex",
        "Host=",
        "Host=db1,db2",
        "Host=db1:5432,db2:5432",
        "Host=db:5433",
        "Host=10.0.0.5:5433",
        "Host=[::1]:5433",
        "Host=fe80::1%3",
        "Host=/var/run/postgresql",
        "Host=/tmp",
        "Host=@abstract-socket",
        "Host=C:\\sockets",
        "Host=-oProxyCommand",
        "Host=.hidden",
        "Host=d\u00e9j\u00e0.example",
        "Host=\"db example\"",
    };

    [Theory]
    [MemberData(nameof(RefusedHosts))]
    public void Several_hosts_ports_in_the_host_and_unix_sockets_are_refused(string entered) => AssertRefused(entered, ServiceMessages.DbPgHostRefused, orInvalid: true);

    [Theory]
    [InlineData("Host=db;Passfile=C:\\Users\\x\\pgpass.conf")]
    [InlineData("Host=db;SSL Certificate=/etc/ssl/client.crt")]
    [InlineData("Host=db;SSL Key=/etc/ssl/client.key")]
    [InlineData("Host=db;SSL Password=x")]
    [InlineData("Host=db;Options=-c log_statement=all")]
    [InlineData("Host=db;Search Path=attacker")]
    [InlineData("Host=db;Kerberos Service Name=postgres")]
    [InlineData("Host=db;Include Realm=true")]
    [InlineData("Host=db;Load Balance Hosts=true")]
    [InlineData("Host=db;Target Session Attributes=any")]
    [InlineData("Host=db;Include Error Detail=true")]
    [InlineData("Host=db;Multiplexing=true")]
    [InlineData("Host=db;Pooling=false")]
    [InlineData("Host=db;Application Name=ContextIndex2")]
    [InlineData("Host=db;Minimum Pool Size=50")]
    [InlineData("Host=db;Application Name=x")]
    [InlineData("Host=db;Server Compatibility Mode=NoTypeLoading")]
    [InlineData("Host=db;Keepalive=1")]
    [InlineData("Host=db;Log Parameters=true")]
    [InlineData("Host=db;Persist Security Info=true")]
    [InlineData("Host=db;Server=other")]
    [InlineData("Host=db;Password=a;PWD=b")]
    public void Other_settings_and_repeated_ones_are_refused(string entered) => AssertRefused(entered, ServiceMessages.DbPgSettingRefused, orInvalid: true);

    [Theory]
    [InlineData("Host=db;Root Certificate=C:\\certs\\ca.pem")]
    [InlineData("Host=db;Root Certificate=../cloud-ca.pem")]
    [InlineData("Host=db;Root Certificate=missing.pem")]
    [InlineData("Host=db;Root Certificate=cloud-ca.key")]
    public void A_root_certificate_must_be_a_file_in_the_certificates_folder(string entered) =>
        AssertRefused(entered, ServiceMessages.ConnectorCertificateMissing);

    [Fact]
    public void A_root_certificate_may_be_given_with_its_full_path_in_the_certificates_folder_only()
    {
        var full = Path.Join(paths.CertificatesDirectory, "cloud-ca.pem");
        Assert.Equal(full, Accepted($"Host=db;Root Certificate={full}").RootCertificate);
        AssertRefused($"Host=db;Root Certificate={Path.Join(dataDirectory, "cloud-ca.pem")}", ServiceMessages.ConnectorCertificateMissing);
        AssertRefused($"Host=db;Root Certificate={Path.Join(paths.CertificatesDirectory, "..", "certificates", "cloud-ca.pem")}", ServiceMessages.ConnectorCertificateMissing);
    }

    [Fact]
    public void The_string_the_server_builds_for_a_saved_database_connection_passes_the_check()
    {
        // "Use the saved connection" (Administration → Database) tests this server-built string through the same provider check.
        var settings = new ConnectorSettings
        {
            Host = "db.example.org", Port = 5433, Username = "ci_owner", Password = "p;w=\"x\"", MaintenanceDatabase = "postgres",
            ConnectTimeoutSeconds = 20, CommandTimeoutSeconds = 600, SslMode = ConnectorSslModes.Require,
            CertificateValidation = ConnectorCertificateValidation.Full, RootCertificatePath = Path.Join(paths.CertificatesDirectory, "cloud-ca.pem"),
        };
        var built = new PostgreSqlServerConnector().OwnerConnectionString(settings, "contextindex_mgmt");
        var rebuilt = Accepted(built);
        var expected = new NpgsqlConnectionStringBuilder(built);
        Assert.Equal((expected.Host, expected.Port, expected.Database, expected.Username, expected.Password),
            (rebuilt.Host, rebuilt.Port, rebuilt.Database, rebuilt.Username, rebuilt.Password));
        Assert.Equal((SslMode.VerifyFull, expected.RootCertificate, 20, 600, "ContextIndex", true),
            (rebuilt.SslMode, rebuilt.RootCertificate, rebuilt.Timeout, rebuilt.CommandTimeout, rebuilt.ApplicationName, rebuilt.Pooling));
    }

    [Theory]
    [InlineData("Host=db;Port=0", nameof(ServiceMessages.ConnectorPortRange))]
    [InlineData("Host=db;Port=70000", nameof(ServiceMessages.ConnectorPortRange))]
    [InlineData("Host=db;Database=\"a b\"", nameof(ServiceMessages.ConnectorDatabaseNameInvalid))]
    [InlineData("Host=db;Database=\"x;Passfile=y\"", nameof(ServiceMessages.ConnectorDatabaseNameInvalid))]
    [InlineData("Host=db;Username=\"bad user\"", nameof(ServiceMessages.ConnectorRoleInvalid))]
    [InlineData("Host=db;Username=1abc", nameof(ServiceMessages.ConnectorRoleInvalid))]
    [InlineData("Host=db;Timeout=0", nameof(ServiceMessages.ConnectorConnectTimeoutRange))]
    [InlineData("Host=db;Timeout=301", nameof(ServiceMessages.ConnectorConnectTimeoutRange))]
    [InlineData("Host=db;Command Timeout=0", nameof(ServiceMessages.ConnectorCommandTimeoutRange))]
    [InlineData("Host=db;Command Timeout=3601", nameof(ServiceMessages.ConnectorCommandTimeoutRange))]
    [InlineData("Host=db;Maximum Pool Size=0", nameof(ServiceMessages.DbPgPoolSizeRange))]
    [InlineData("Host=db;Maximum Pool Size=1001", nameof(ServiceMessages.DbPgPoolSizeRange))]
    public void Values_outside_the_rules_of_database_connections_are_refused(string entered, string message) =>
        AssertRefused(entered, (string)typeof(ServiceMessages).GetField(message)!.GetValue(null)!, orInvalid: true);

    [Fact]
    public void A_too_long_password_and_a_malformed_string_are_refused()
    {
        AssertRefused("Host=db;Password=" + new string('x', 1025), ServiceMessages.ConnectorPasswordTooLong);
        var malformed = Check("Host=db;NoSuchKeyword=1");
        Assert.Null(malformed.ConnectionString);
        Assert.StartsWith(Invalid, malformed.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_provider_test_refuses_without_connecting()
    {
        var (success, message) = await new PostgreSqlProviderModule().TestConnectionAsync("Host=127.0.0.1;Port=1;Passfile=C:\\pgpass.conf", paths, Ct);
        Assert.False(success);
        Assert.Equal(ServiceMessages.DbPgSettingRefused, message);
    }

    [Fact]
    public async Task The_management_database_service_refuses_tests_and_selections_with_other_settings_and_audits_them_without_the_string()
    {
        await using var env = await TestEnvironment.CreateAsync();
        const string entered = "Host=127.0.0.1;Port=1;Username=contextindex;Password=topsecret;SSL Key=C:\\keys\\client.key";
        var request = new ManagementDatabaseRequest { Provider = "postgresql", ConnectionString = entered };

        var test = await env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().TestAsync(TestEnvironment.Admin, request, Ct));
        Assert.False(test.Success);
        Assert.Equal(ServiceMessages.DbPgSettingRefused, test.Message);

        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().SaveAsync(TestEnvironment.Admin, request, Ct)));
        Assert.Equal(ServiceMessages.DbPgSettingRefused, Assert.Single(refused.Errors["connectionString"]));
        Assert.Null(DatabaseBootstrap.ReadSelection(new DataPaths(env.DataDirectory)));

        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "database.connection-tested" || a.Action == "database.selection-refused").ToListAsync(Ct));
        var tested = Assert.Single(audit, a => a.Action == "database.connection-tested");
        Assert.False(tested.Success);
        Assert.Equal("PostgreSql", tested.Target);
        Assert.Contains(ServiceMessages.DbPgSettingRefused, tested.Details, StringComparison.Ordinal);
        Assert.Single(audit, a => a.Action == "database.selection-refused");
        Assert.All(audit, a => Assert.DoesNotContain("topsecret", a.Details ?? "", StringComparison.Ordinal));
        Assert.All(audit, a => Assert.DoesNotContain("client.key", a.Details ?? "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_management_database_service_tests_an_accepted_string_against_the_server_it_names()
    {
        await using var env = await TestEnvironment.CreateAsync();
        // Port 1 on the loopback address: nothing listens there, so the test fails as unreachable (not as refused).
        var request = new ManagementDatabaseRequest { Provider = "postgresql", ConnectionString = "Host=127.0.0.1;Port=1;Username=contextindex;Password=x;Timeout=2" };
        var test = await env.WithScopeAsync(sp => sp.GetRequiredService<ManagementDatabaseService>().TestAsync(TestEnvironment.Admin, request, Ct));
        Assert.False(test.Success);
        Assert.NotEqual(ServiceMessages.DbPgSettingRefused, test.Message);
        Assert.NotEqual(ServiceMessages.DbPgHostRefused, test.Message);
        Assert.Contains("127.0.0.1:1", test.Message, StringComparison.Ordinal);
    }
}
