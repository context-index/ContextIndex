// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The real web host (UI, HTTP API, remote MCP) on an in-memory test server with a temporary data directory and
/// deterministic hash embeddings. Helpers create users and API keys.
/// </summary>
public class ContextIndexWebFactory : WebApplicationFactory<Program>
{
    public const string AdminUser = "admin";
    public const string AdminPassword = "CorrectHorseBattery1";

    public string Root { get; } = TestPaths.NewTempDirectory("ci-webfx-");
    public string DataDirectory => Path.Combine(Root, "data");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
        builder.UseSetting("ContextIndex:DataDirectory", DataDirectory);
        builder.UseSetting("urls", "http://127.0.0.1:0");
        builder.UseEnvironment("Development");
        builder.WithoutEventLog();
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("Logging:LogLevel:ModelContextProtocol", "Error");
        builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore", "Error");
        builder.ConfigureTestServices(services => services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>());
    }

    /// <summary>Initializes the database, the administrator and hash embeddings. Idempotent.</summary>
    public async Task<string> EnsureInitializedAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByNameAsync(AdminUser)
                    ?? await scope.ServiceProvider.GetRequiredService<SetupService>().CreateAdministratorAsync(AdminUser, "Admin", AdminPassword, null);
        var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
        var profile = (await profiles.GetDefaultAsync())!;
        if (profile.Provider != HashEmbeddingProviderFactory.Id)
        {
            profile.Provider = HashEmbeddingProviderFactory.Id;
            profile.Model = "hash-test";
            profile.Dimensions = 64;
            await profiles.SaveAsync(profile);
            scope.ServiceProvider.GetRequiredService<IEmbeddingService>().Invalidate();
        }
        return admin.Id;
    }

    public async Task<string> CreateUserAsync(string userName, string role)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            user = new ApplicationUser { UserName = userName, DisplayName = userName };
            var created = await users.CreateAsync(user, "CorrectHorseBattery-" + userName);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, role);
        }
        return user.Id;
    }

    public async Task<string> CreateApiKeyAsync(string userId, IReadOnlyCollection<string>? projects = null)
    {
        using var scope = Services.CreateScope();
        var keys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
        var owner = new AccessScope { IsAuthenticated = true, UserId = userId, DisplayName = "test", ReadableProjects = null };
        return (await keys.CreateAsync(owner, "test-" + Guid.NewGuid().ToString("N")[..6], projects, null, null, CancellationToken.None)).Secret;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Hosting.FactoryRelease.Release(this);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(Root);
        GC.SuppressFinalize(this);
    }
}
