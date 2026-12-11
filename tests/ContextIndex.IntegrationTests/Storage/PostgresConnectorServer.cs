// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.IntegrationTests.PostgreSql;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// A PostgreSQL server with password authentication (and ideally TLS) for connector tests, named by the environment variable
/// <c>CONTEXTINDEX_TEST_POSTGRES_ADMIN</c> (a superuser connection string). The fixture creates its own roles with random
/// passwords: an owner with CREATEDB, a restricted runtime role and a role without CREATEDB; it drops their databases and the
/// roles afterwards. <c>CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT</c> optionally names the server's CA certificate (full TLS validation).
/// </summary>
public sealed class PostgresConnectorServer : IAsyncLifetime
{
    public const string EnvironmentVariable = "CONTEXTINDEX_TEST_POSTGRES_ADMIN";
    public const string SkipReason = "Set " + EnvironmentVariable + " to a superuser connection string of a PostgreSQL server with password authentication.";

    private readonly string suffix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    public static string? AdminConnectionString => Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } value ? value : null;
    public static string? RootCertificate => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT") is { Length: > 0 } v && File.Exists(v) ? v : null;
    public static bool IsConfigured => AdminConnectionString is not null;

    public string Host { get; private set; } = "";
    public int Port { get; private set; }
    public string Owner => "ci_t_owner_" + suffix;
    public string Runtime => "ci_t_runtime_" + suffix;
    public string NoCreate => "ci_t_nocreate_" + suffix;
    public string OwnerPassword { get; } = "Ow-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    public string RuntimePassword { get; } = "Rt-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    public string NoCreatePassword { get; } = "Nc-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    public bool TlsAvailable { get; private set; }

    public static void SkipUnlessConfigured() => Assert.SkipWhen(!IsConfigured, SkipReason);

    public async ValueTask InitializeAsync()
    {
        if (AdminConnectionString is not { } admin) return;
        var builder = new NpgsqlConnectionStringBuilder(admin);
        Host = builder.Host!;
        Port = builder.Port;
        await ExecuteAsync($"""
            CREATE ROLE {Owner} LOGIN CREATEDB PASSWORD '{OwnerPassword}';
            CREATE ROLE {Runtime} LOGIN PASSWORD '{RuntimePassword}';
            CREATE ROLE {NoCreate} LOGIN PASSWORD '{NoCreatePassword}';
            """);
        TlsAvailable = await ScalarAsync<bool>("SELECT current_setting('ssl') = 'on'");
        // Server preparation documented in docs/DATABASE.md: pgvector is not a trusted extension in every build, so a database
        // administrator installs it into template1 once and every new project database inherits it.
        await ExecuteAsync("CREATE EXTENSION IF NOT EXISTS vector", "template1");
    }

    /// <summary>Settings of the owner profile (TLS required when the server offers it; full validation with the configured CA).</summary>
    public DatabaseConnectorRequest Profile(bool runtimeRole = true, string? username = null, string? password = null) => new()
    {
        Host = Host, Port = Port, Username = username ?? Owner, Password = password ?? OwnerPassword,
        RuntimeUsername = runtimeRole ? Runtime : null, RuntimePassword = runtimeRole ? RuntimePassword : null, ClearRuntimeRole = !runtimeRole,
        SslMode = TlsAvailable ? ConnectorSslModes.Require : ConnectorSslModes.Prefer,
        CertificateValidation = RootCertificate is null ? ConnectorCertificateValidation.None : ConnectorCertificateValidation.Full,
        RootCertificateFile = RootCertificate is null ? null : Path.GetFileName(RootCertificate), ConnectTimeoutSeconds = 60,
    };

    /// <summary>Copies the CA certificate into an environment's certificates folder (profiles reference certificates by file name).</summary>
    public void InstallRootCertificate(TestEnvironment env)
    {
        if (RootCertificate is null) return;
        var directory = Path.Combine(env.DataDirectory, "certificates");
        Directory.CreateDirectory(directory);
        File.Copy(RootCertificate, Path.Combine(directory, Path.GetFileName(RootCertificate)), true);
    }

    public async Task<T> ScalarAsync<T>(string sql, string database = "postgres")
    {
        await using var connection = await PostgresTestServer.OpenAdminAsync(new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = database }.ConnectionString);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task ExecuteAsync(string sql, string database = "postgres")
    {
        await using var connection = await PostgresTestServer.OpenAdminAsync(new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = database }.ConnectionString);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Stores a profile without the save-time connection test, as if the role lost a privilege after the profile was saved
    /// (the services refuse to save a role without CREATEDB).
    /// </summary>
    public async Task SeedProfileAsync(TestEnvironment env, DatabaseConnectorRequest request)
    {
        await env.WithScopeAsync(async sp =>
        {
            var protector = sp.GetRequiredService<ConnectorSecretProtector>();
            var db = sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>();
            db.DatabaseConnectors.Add(new DatabaseConnectorProfile
            {
                ConnectorType = ConnectorTypes.PostgreSql, Host = request.Host!, Port = request.Port, Username = request.Username!,
                ProtectedPassword = protector.Protect(request.Password!), SslMode = request.SslMode, CertificateValidation = request.CertificateValidation,
                RootCertificateFile = request.RootCertificateFile, ConnectTimeoutSeconds = request.ConnectTimeoutSeconds,
            });
            await db.SaveChangesAsync();
            return true;
        });
    }

    /// <summary>Opens a connection as one of the test roles.</summary>
    public NpgsqlConnection Connect(string role, string password, string database) => new(new NpgsqlConnectionStringBuilder(AdminConnectionString)
    {
        Username = role, Password = password, Database = database, Pooling = false,
    }.ConnectionString);

    public async Task<List<string>> DatabasesOwnedByOwnerAsync()
    {
        await using var connection = await PostgresTestServer.OpenAdminAsync(AdminConnectionString!);
        await using var command = new NpgsqlCommand("SELECT datname FROM pg_database WHERE datdba = (SELECT oid FROM pg_roles WHERE rolname = @owner) ORDER BY datname", connection);
        command.Parameters.AddWithValue("owner", Owner);
        var list = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) list.Add(reader.GetString(0));
        return list;
    }

    public async ValueTask DisposeAsync()
    {
        if (AdminConnectionString is null) return;
        foreach (var database in await DatabasesOwnedByOwnerAsync())
            await ExecuteAsync($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
        await ExecuteAsync($"DROP ROLE IF EXISTS {Owner}; DROP ROLE IF EXISTS {Runtime}; DROP ROLE IF EXISTS {NoCreate};");
    }
}
