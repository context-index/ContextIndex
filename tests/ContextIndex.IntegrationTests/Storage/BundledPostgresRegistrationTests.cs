// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// The bundled PostgreSQL server of a start-file installation (<c>ContextIndex:Storage:BundledPostgres</c>): saved as the
/// PostgreSQL connection and made the default for new projects once, never over an administrator's choice. Runs against a real
/// server (<see cref="PostgresConnectorServer"/>).
/// </summary>
public sealed class BundledPostgresRegistrationTests(PostgresConnectorServer server) : IClassFixture<PostgresConnectorServer>
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private Dictionary<string, string?> Bundled() => new()
    {
        ["ContextIndex:Storage:BundledPostgres:Enabled"] = "true",
        ["ContextIndex:Storage:BundledPostgres:Host"] = server.Host,
        ["ContextIndex:Storage:BundledPostgres:Port"] = server.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["ContextIndex:Storage:BundledPostgres:Username"] = server.Owner,
        ["ContextIndex:Storage:BundledPostgres:Password"] = server.OwnerPassword,
        ["ContextIndex:Storage:BundledPostgres:RuntimeUsername"] = server.Runtime,
        ["ContextIndex:Storage:BundledPostgres:RuntimePassword"] = server.RuntimePassword,
    };

    private static Task<string> DefaultProviderAsync(TestEnvironment env) => env.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<ProjectStorageSettings>().GetDefaultsAsync(Ct)).DefaultProvider);

    [Fact]
    public async Task New_projects_use_the_bundled_server_and_a_later_start_keeps_the_administrators_choice()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var env = await TestEnvironment.CreateAsync(database: TestDatabase.PostgreSql, settingsOverrides: Bundled());
        await BundledPostgresRegistration.RegisterAsync(env.Services, Ct);

        var view = (await env.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().GetAsync(Admin, ConnectorTypes.PostgreSql, Ct)))!;
        Assert.Equal((server.Owner, server.Runtime, BundledPostgresRegistration.Actor), (view.Username, view.RuntimeUsername, view.CreatedBy));
        Assert.True(view.HasPassword && view.HasRuntimePassword);
        Assert.Equal(ProjectStorageProviders.PostgreSql, await DefaultProviderAsync(env));
        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Actor == BundledPostgresRegistration.Actor).ToListAsync());
        Assert.Equal(["database-connector.created", "storage.defaults-updated"], audit.Select(a => a.Action).Order());
        Assert.All(audit, a =>
        {
            Assert.DoesNotContain(server.OwnerPassword, a.Details ?? "", StringComparison.Ordinal);
            Assert.DoesNotContain(server.RuntimePassword, a.Details ?? "", StringComparison.Ordinal);
        });

        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project { Id = "bundled", Name = "Bundled" }, null));
        var database = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.AsNoTracking().SingleAsync(d => d.ProjectId == "bundled"));
        Assert.Equal(StorageProviderKind.PostgreSql, database.Provider);
        Assert.Contains(database.Location, await server.DatabasesOwnedByOwnerAsync());

        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ProjectStorageSettings>().SaveDefaultsAsync(new ProjectStorageDefaults { DefaultProvider = ProjectStorageProviders.Sqlite }, "admin", Ct);
            return true;
        });
        await BundledPostgresRegistration.RegisterAsync(env.Services, Ct);
        Assert.Equal(ProjectStorageProviders.Sqlite, await DefaultProviderAsync(env));
    }

    [Fact]
    public async Task Without_the_start_file_or_with_an_administrators_connection_nothing_changes()
    {
        PostgresConnectorServer.SkipUnlessConfigured();
        await using var plain = await TestEnvironment.CreateAsync(database: TestDatabase.PostgreSql);
        await BundledPostgresRegistration.RegisterAsync(plain.Services, Ct);
        Assert.Equal(0, await plain.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));
        Assert.Equal(ProjectStorageProviders.Sqlite, await DefaultProviderAsync(plain));

        await using var configured = await TestEnvironment.CreateAsync(database: TestDatabase.PostgreSql, settingsOverrides: Bundled());
        await server.SeedProfileAsync(configured, server.Profile());
        await BundledPostgresRegistration.RegisterAsync(configured.Services, Ct);
        Assert.Equal(ProjectStorageProviders.Sqlite, await DefaultProviderAsync(configured));
    }
}
