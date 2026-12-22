// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// What of a Database connection reaches SQL text and logs: the runtime role becomes an SQL identifier only as a role name the connector
/// accepts, rebuilt from its characters (CodeQL cs/sql-injection, alert 89), and the text that names a connection in logs and audit entries
/// is rebuilt from fixed characters and the known option values, without passwords (cs/cleartext-storage-of-sensitive-information, alert 85).
/// No server is needed: the refusal comes before the first connection.
/// </summary>
public sealed class PostgreSqlConnectorIdentifierTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ConnectorSettings Settings(string? runtimeRole = "contextindex_runtime") => new()
    {
        // Nothing listens on port 1: a connection attempt would fail with a connection error, not with the role refusal.
        Host = "127.0.0.1", Port = 1, Username = "contextindex", Password = "owner-secret", RuntimeUsername = runtimeRole, RuntimePassword = "runtime-secret",
        ConnectTimeoutSeconds = 1,
    };

    [Theory]
    [InlineData("contextindex_runtime")]
    [InlineData("App.User-1")]
    [InlineData("user@tenant")]
    [InlineData("_role$1")]
    public void A_role_name_a_connection_accepts_is_kept(string role) => Assert.Equal(role, PostgreSqlEnteredConnectionString.RoleName(role));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1role")]
    [InlineData("role\"; DROP DATABASE x; --")]
    [InlineData("role name")]
    [InlineData("role\nname")]
    [InlineData("rôle")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Any_other_role_name_is_refused(string? role) => Assert.Null(PostgreSqlEnteredConnectionString.RoleName(role));

    [Fact]
    public async Task Provisioning_refuses_a_runtime_role_that_is_no_role_name_before_it_connects()
    {
        var connector = new PostgreSqlServerConnector();
        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            connector.ProvisionDatabaseAsync(Settings("x\" TO PUBLIC; --"), "ci_project_1", Ct));
        Assert.StartsWith(ServiceMessages.ConnectorRoleInvalid, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Provisioning_with_a_valid_runtime_role_goes_on_to_the_server()
    {
        // The role passes the check; the attempt then fails only because nothing listens on the port.
        var failure = await Record.ExceptionAsync(() => new PostgreSqlServerConnector().ProvisionDatabaseAsync(Settings(), "ci_project_1", Ct));
        Assert.NotNull(failure);
        Assert.IsNotType<ArgumentException>(failure);
    }

    [Fact]
    public void The_connection_text_names_user_server_and_options_without_passwords()
    {
        var settings = Settings() with { SslMode = ConnectorSslModes.Require, CertificateValidation = ConnectorCertificateValidation.CertificateAuthority };
        Assert.Equal("contextindex@127.0.0.1:1 (ssl=require, validation=ca)", settings.ToString());
        Assert.Equal("ci@[::1]:5432 (ssl=prefer, validation=full)", (settings with { Username = "ci", Host = "[::1]", Port = 5432, SslMode = ConnectorSslModes.Prefer,
            CertificateValidation = ConnectorCertificateValidation.Full }).ToString());
        Assert.DoesNotContain("secret", settings.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Other_characters_and_unknown_options_are_not_written_as_they_are()
    {
        var settings = Settings() with { Username = "a\r\nb", Host = "db.example.test\n[fake] entry", SslMode = "maybe", CertificateValidation = "x" };
        Assert.Equal("a??b@db.example.test?[fake]?entry:1 (ssl=?, validation=?)", settings.ToString());
    }
}
