// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>One profile per connector type (also under concurrency), credential protection and validation.</summary>
public sealed class DatabaseConnectorTests
{
    private const string Secret = "Unit-Test-Secret-7f3a!";
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static DatabaseConnectorRequest Request(string host = "db.example.test", string? password = Secret) => new()
    {
        Host = host, Port = 5432, Username = "ci_owner", Password = password, RuntimeUsername = "ci_runtime", RuntimePassword = Secret + "-runtime",
        SslMode = ConnectorSslModes.Require, CertificateValidation = ConnectorCertificateValidation.Full, ConnectTimeoutSeconds = 5,
    };

    [Fact]
    public async Task Only_one_profile_per_connector_type_exists_even_under_concurrent_requests()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
        {
            try
            {
                await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql,
                    Request($"db{i}.example.test"), Ct));
                return "created";
            }
            catch (ConnectorAlreadyExistsException)
            {
                return "conflict";
            }
        })));
        Assert.Equal(1, attempts.Count(a => a == "created"));
        Assert.Equal(7, attempts.Count(a => a == "conflict"));
        Assert.Equal(1, await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));

        // A second profile is refused; editing the one profile works and keeps the password when none is sent.
        await Assert.ThrowsAsync<ConnectorAlreadyExistsException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql, Request(), Ct)));
        var current = (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!;
        var updated = await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().UpdateAsync(Admin, ConnectorTypes.PostgreSql,
            Request("replaced.example.test", password: null) with { Version = current.Version }, Ct));
        Assert.Equal("replaced.example.test", updated.Host);
        Assert.True(updated.HasPassword);
        var settings = (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetSettingsAsync(ConnectorTypes.PostgreSql, Ct)))!;
        Assert.Equal(Secret, settings.Password);
        // A stale version is a conflict, not a silent overwrite.
        await Assert.ThrowsAsync<InvalidOperationException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<DatabaseConnectorService>().UpdateAsync(Admin, ConnectorTypes.PostgreSql, Request() with { Version = current.Version }, Ct)));
    }

    [Fact]
    public async Task Passwords_are_encrypted_at_rest_and_never_returned_or_audited()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var view = await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(Admin, ConnectorTypes.PostgreSql, Request(), Ct));
        Assert.True(view.HasPassword);
        Assert.True(view.HasRuntimePassword);
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(view));

        var row = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.AsNoTracking().SingleAsync());
        Assert.DoesNotContain(Secret, row.ProtectedPassword);
        Assert.DoesNotContain(Secret, row.ProtectedRuntimePassword);
        // The database and its write-ahead log (the -shm index holds no row data and may disappear at any time).
        foreach (var file in Directory.EnumerateFiles(env.DataDirectory, "contextindex.db*").Where(f => !f.EndsWith("-shm", StringComparison.Ordinal)))
        {
            FileStream stream;
            try
            {
                stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (FileNotFoundException)
            {
                continue; // the write-ahead log was checkpointed and removed meanwhile
            }
            await using var owned = stream;
            using var reader = new StreamReader(stream, System.Text.Encoding.Latin1);
            Assert.DoesNotContain(Secret, await reader.ReadToEndAsync());
        }

        // The (failing) connection test reports problems without the secret; the audit trail never contains it.
        var report = await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().TestAsync(Admin, ConnectorTypes.PostgreSql,
            new DatabaseConnectorTestRequest { Draft = Request("127.0.0.1") with { Port = 1, Password = null } }, Ct));
        Assert.Equal(CheckStatus.Failed, report.Status(ConnectorCheckIds.Connectivity));
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(report));
        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("database-connector")).ToListAsync());
        Assert.Contains(audit, a => a.Action == "database-connector.created");
        Assert.Contains(audit, a => a.Action == "database-connector.tested");
        Assert.All(audit, a => Assert.DoesNotContain(Secret, a.Details ?? ""));
        Assert.DoesNotContain(Secret, (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>()
            .GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!.ToString());
    }

    [Fact]
    public async Task The_management_database_connection_is_built_on_the_server_from_the_saved_profile()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = (IServiceProvider sp) => sp.GetRequiredService<DatabaseConnectorService>();
        // Nothing saved yet.
        await Assert.ThrowsAsync<NotFoundException>(() => env.WithScopeAsync(sp =>
            service(sp).ManagementConnectionStringAsync(Admin, ConnectorTypes.PostgreSql, "contextindex", Ct)));
        await env.WithScopeAsync(sp => service(sp).CreateAsync(Admin, ConnectorTypes.PostgreSql, Request(), Ct));

        // The provisioning role (DDL for the migrations) with the stored password, the chosen database and the profile's TLS settings.
        var cs = await env.WithScopeAsync(sp => service(sp).ManagementConnectionStringAsync(Admin, ConnectorTypes.PostgreSql, " contextindex_mgmt ", Ct));
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(cs);
        Assert.Equal("db.example.test", builder.Host);
        Assert.Equal(5432, builder.Port);
        Assert.Equal("contextindex_mgmt", builder.Database);
        Assert.Equal("ci_owner", builder.Username);
        Assert.Equal(Secret, builder.Password);
        Assert.Equal(Npgsql.SslMode.VerifyFull, builder.SslMode); // TLS required with full certificate validation

        // Only interactive administrators; database names are validated (no connection string injection).
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp =>
            service(sp).ManagementConnectionStringAsync(Reader(), ConnectorTypes.PostgreSql, "contextindex", Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp =>
            service(sp).ManagementConnectionStringAsync(Admin with { ApiKeyId = "key" }, ConnectorTypes.PostgreSql, "contextindex", Ct)));
        foreach (var name in new[] { "", " ", "db;Password=x", "a b", new string('d', 64) })
        {
            var invalid = await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp =>
                service(sp).ManagementConnectionStringAsync(Admin, ConnectorTypes.PostgreSql, name, Ct)));
            Assert.Contains("databaseName", invalid.Errors.Keys);
        }
    }

    [Fact]
    public async Task Only_interactive_administrators_manage_connectors_and_input_is_validated()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = (IServiceProvider sp) => sp.GetRequiredService<DatabaseConnectorService>();
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp => service(sp).CreateAsync(Reader(), ConnectorTypes.PostgreSql, Request(), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp =>
            service(sp).CreateAsync(Admin with { ApiKeyId = "key" }, ConnectorTypes.PostgreSql, Request(), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp =>
            service(sp).TestAsync(Reader(), ConnectorTypes.PostgreSql, new DatabaseConnectorTestRequest { Draft = Request() }, Ct)));

        var invalid = await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp => service(sp).CreateAsync(Admin, ConnectorTypes.PostgreSql,
            Request("bad host;Password=x") with { Port = 70000, Username = "", Password = "", SslMode = "maybe", RootCertificateFile = "../../etc/passwd" }, Ct)));
        Assert.Contains("host", invalid.Errors.Keys);
        Assert.Contains("port", invalid.Errors.Keys);
        Assert.Contains("username", invalid.Errors.Keys);
        Assert.Contains("password", invalid.Errors.Keys);
        Assert.Contains("sslMode", invalid.Errors.Keys);
        Assert.Contains("rootCertificateFile", invalid.Errors.Keys);
        await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp => service(sp).CreateAsync(Admin, ConnectorTypes.PostgreSql,
            Request() with { RuntimeUsername = "ci_owner" }, Ct)));
        await Assert.ThrowsAsync<NotFoundException>(() => env.WithScopeAsync(sp => service(sp).CreateAsync(Admin, "oracle", Request(), Ct)));
        Assert.Equal(0, await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));
    }
}
