// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ContextIndex.Showcase;

/// <summary>
/// The real ContextIndex web host (the composition of <c>Program</c>, like the E2E tests' <c>AppServer</c>) on a free loopback port with
/// the given SQLite data directory. Production environment: no hot reload, the real exception handler, the build's static web assets.
/// </summary>
public sealed class DemoHost : IAsyncDisposable
{
    public const string AdminUser = "alex.morgan";
    public const string AdminDisplayName = "Alex Morgan";
    /// <summary>Password of the local demo administrator (a throw-away data directory on a loopback port).</summary>
    public const string AdminPassword = "Showcase-Demo-Password-1";

    private readonly Factory factory;

    private DemoHost(Factory factory) => this.factory = factory;

    public Uri BaseUri { get; private set; } = default!;
    public string BaseUrl => BaseUri.ToString().TrimEnd('/');
    public IServiceProvider Services => factory.Services;

    public static AccessScope AdminScope => AccessScope.LocalAdministrator("showcase");

    public static async Task<DemoHost> StartAsync(string contentRoot, string dataDirectory, Action<IServiceCollection>? configureServices = null,
        IReadOnlyDictionary<string, string>? settings = null, string environment = "Production")
    {
        Directory.CreateDirectory(dataDirectory);
        var factory = new Factory(contentRoot, dataDirectory, configureServices, settings, environment);
        factory.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var host = new DemoHost(factory);
        await Task.Run(factory.StartServer);
        var address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        host.BaseUri = new Uri(address.TrimEnd('/') + "/");
        if (AfterStart is { } afterStart) await afterStart(host);
        return host;
    }

    /// <summary>Runs after every host has started (the docs scenario quiets the resource alerts of the generating machine).</summary>
    public static Func<DemoHost, Task>? AfterStart { get; set; }

    /// <summary>
    /// Registers services in every host, after the host's own (the docs scenario offers the Dark Mode stand-in to the dark variants'
    /// browsers in every host of a run that takes dark variants).
    /// </summary>
    public static Action<IServiceCollection>? ConfigureEvery { get; set; }

    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public async Task WithScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    public Task<ApplicationUser> EnsureAdministratorAsync() => EnsureAdministratorAsync(AdminUser, AdminDisplayName, "alex.morgan@example.com");

    public Task<ApplicationUser> EnsureAdministratorAsync(string userName, string displayName, string? email) => WithScopeAsync(async sp =>
    {
        var setup = sp.GetRequiredService<SetupService>();
        if (await setup.IsSetupRequiredAsync())
            return await setup.CreateAdministratorAsync(userName, displayName, AdminPassword, email);
        var users = sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
        return (await users.FindByNameAsync(userName))!;
    });

    public Task<Project> CreateProjectAsync(Project project) => WithScopeAsync(sp =>
        sp.GetRequiredService<ProjectService>().CreateAsync(AdminScope, project));

    /// <summary>Queues an indexing run through the coordinator and waits for it to finish.</summary>
    public async Task<IndexRun> IndexAndWaitAsync(string projectId, TimeSpan timeout, bool fullRebuild = false)
    {
        var coordinator = Services.GetRequiredService<IIndexingCoordinator>();
        var run = await coordinator.EnqueueAsync(projectId, IndexTrigger.Manual, fullRebuild, "showcase");
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var current = await WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().FirstAsync(r => r.Id == run.Id));
            if (current.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running)) return current;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Indexing run of {projectId} did not finish within {timeout}.");
            await Task.Delay(200);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await factory.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    private sealed class Factory(string contentRoot, string dataDirectory, Action<IServiceCollection>? configureServices,
        IReadOnlyDictionary<string, string>? settings, string environment) : WebApplicationFactory<global::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseContentRoot(contentRoot);
            builder.UseStaticWebAssets();
            builder.UseSetting("ContextIndex:DataDirectory", dataDirectory);
            builder.UseSetting("urls", "http://127.0.0.1:0");
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Warning");
            // The demo shows no support (donation) links: their configuration is the owner's, not part of the product screenshots.
            builder.UseSetting("ContextIndex:Support:Enabled", "false");
            // No ContextIndex Cloud either (appsettings.json ships the release switch on): a documentation host must not contact the real
            // service. The hosts that show the cloud switch it on again, with the local fake cloud.
            builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
            foreach (var (key, value) in settings ?? new Dictionary<string, string>()) builder.UseSetting(key, value);
            builder.ConfigureServices(services =>
            {
                // Program.Main's InitializeAsync does not run under WebApplicationFactory: initialize the database first.
                services.Insert(0, ServiceDescriptor.Singleton<IHostedService, DatabaseInitializerHostedService>());
                if (Environment.GetEnvironmentVariable("CONTEXTINDEX_SHOWCASE_EPHEMERAL_KEYS") == "1")
                    ShowcaseSecretProtector.Register(services);
                configureServices?.Invoke(services);
                ConfigureEvery?.Invoke(services);
            });
        }
    }

    private sealed class DatabaseInitializerHostedService(DatabaseInitializer initializer) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => initializer.InitializeAsync(cancellationToken);
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
