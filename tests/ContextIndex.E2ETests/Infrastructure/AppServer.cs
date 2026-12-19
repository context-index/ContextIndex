// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>Options for a hosted ContextIndex web application.</summary>
public sealed class AppServerOptions
{
    public string EnvironmentName { get; init; } = "Production";

    /// <summary>Create the administrator account (otherwise the app starts in first-run setup mode).</summary>
    public bool SeedAdministrator { get; init; } = true;
    /// <summary>Replace the default embedding profile with deterministic test embeddings.</summary>
    public bool HashEmbeddings { get; init; } = true;
    /// <summary>Additional configuration (e.g. <c>ContextIndex:Plugins:Enabled</c>).</summary>
    public IDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();
    /// <summary>Use an existing data directory (e.g. to restart a server on the same data).</summary>
    public string? DataDirectory { get; init; }
    /// <summary>Additional services registered after the application's (e.g. a deterministic chat provider).</summary>
    public Action<IServiceCollection>? ConfigureServices { get; init; }
}

/// <summary>
/// The real ContextIndex web host (same composition as <c>Program</c>) on a Kestrel loopback port with an isolated
/// temporary data directory.
/// </summary>
public sealed partial class AppServer : IAsyncDisposable
{
    public const string AdminUser = "admin";
    public const string AdminPassword = "Correct-Horse-Battery-1";

    private readonly Factory factory;
    private readonly bool ownsRoot;

    private AppServer(Factory factory, string root, bool ownsRoot)
    {
        this.factory = factory;
        Root = root;
        this.ownsRoot = ownsRoot;
    }

    /// <summary>Temporary root folder (data directory and copied example sources live below).</summary>
    public string Root { get; }
    public string DataDirectory => factory.DataDirectory;
    public Uri BaseUri { get; private set; } = default!;
    public string BaseUrl => BaseUri.ToString().TrimEnd('/');
    public IServiceProvider Services => factory.Services;

    /// <param name="options">Options of the host.</param>
    /// <param name="populateRoot">
    /// Fills the new temporary root before the host starts (e.g. with a copy of <see cref="SeededTemplate"/>); not called for an existing
    /// <see cref="AppServerOptions.DataDirectory"/>.
    /// </param>
    public static async Task<AppServer> StartAsync(AppServerOptions? options = null, Action<string>? populateRoot = null)
    {
        options ??= new AppServerOptions();
        var root = options.DataDirectory is null
            ? Path.Combine(Path.GetTempPath(), "ci-e2e-" + Guid.NewGuid().ToString("N")[..10])
            : Path.GetDirectoryName(Path.GetFullPath(options.DataDirectory))!;
        var dataDirectory = options.DataDirectory ?? Path.Combine(root, "data");
        if (options.DataDirectory is null && populateRoot is not null)
        {
            try
            {
                populateRoot(root);
            }
            catch
            {
                try { Directory.Delete(root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                throw;
            }
        }
        Directory.CreateDirectory(dataDirectory);
        var factory = new Factory(dataDirectory, options);
        factory.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var server = new AppServer(factory, root, options.DataDirectory is null);
        await Task.Run(factory.StartServer);
        var address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        server.BaseUri = new Uri(address.TrimEnd('/') + "/");
        if (options.SeedAdministrator) await server.EnsureAdministratorAsync();
        if (options.HashEmbeddings) await server.UseHashEmbeddingsAsync();
        await server.WarmUpAsync();
        return server;
    }

    /// <summary>
    /// Loads the sign-in page and the styles and scripts it references once. The first request of a new server builds what ASP.NET Core and
    /// the application create lazily (the routing tables of pages, API and static assets, the data protection key ring, the first render):
    /// measured on two cores, the first load of the sign-in page took 1.5-2 s idle and up to 10 s under the load of the other test classes,
    /// every later load well under 1 s. That is the fixture's start-up, not part of the first test's sign-in, whose navigation must finish
    /// within Playwright's 30 s (on the Windows CI runner the first sign-in of a class exceeded them). Failures are left to the tests.
    /// </summary>
    private async Task WarmUpAsync()
    {
        using var client = new HttpClient { BaseAddress = BaseUri, Timeout = TimeSpan.FromMinutes(2) };
        try
        {
            using var page = await client.GetAsync("account/login");
            var html = await page.Content.ReadAsStringAsync();
            var assets = AssetReference().Matches(html).Select(m => m.Groups["url"].Value).Append("_framework/blazor.web.js").Distinct(StringComparer.Ordinal);
            await Task.WhenAll(assets.Select(async asset =>
            {
                using var response = await client.GetAsync(asset.TrimStart('/'));
                await response.Content.ReadAsByteArrayAsync();
            }));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
        }
    }

    [GeneratedRegex(@"(?:href|src)=""(?<url>[^""#?:]+\.(?:css|js))""")]
    private static partial Regex AssetReference();

    public static AccessScope AdminScope => AccessScope.LocalAdministrator("e2e");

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

    public Task EnsureAdministratorAsync() => WithScopeAsync(async sp =>
    {
        var setup = sp.GetRequiredService<SetupService>();
        if (await setup.IsSetupRequiredAsync()) await setup.CreateAdministratorAsync(AdminUser, "Administrator", AdminPassword, null);
    });

    /// <summary>Issues a first-run setup token (what the console banner or <c>contextindex setup-token --new</c> shows) and returns it.</summary>
    public string IssueSetupToken() => Services.GetRequiredService<ISetupTokenStore>().Issue().Value;

    /// <summary>Creates a local user with a role (no project permissions).</summary>
    public Task<string> CreateUserAsync(string userName, string password, string role) => WithScopeAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await users.FindByNameAsync(userName);
        if (existing is not null) return existing.Id;
        var user = new ApplicationUser { UserName = userName, DisplayName = userName };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded) throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return user.Id;
    });

    private Task UseHashEmbeddingsAsync() => WithScopeAsync(async sp =>
    {
        var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
        var profile = (await profiles.GetDefaultAsync())!;
        profile.Provider = HashEmbeddingProviderFactory.Id;
        profile.Model = "hash-test";
        profile.Dimensions = 64;
        profile.Revision = null;
        profile.QueryPrefix = profile.PassagePrefix = null;
        await profiles.SaveAsync(profile);
        sp.GetRequiredService<IEmbeddingService>().Invalidate();
    });

    /// <summary>Copies an example corpus of the repository into the temporary root and returns its absolute path.</summary>
    public string CopyExample(string name, string? targetName = null)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "examples", name);
        var target = Path.Combine(Root, "sources", targetName ?? name);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
        return target;
    }

    /// <summary>Creates a project with one folder per (name, path, kind) through the project service.</summary>
    public Task<Project> CreateProjectAsync(string id, string name, params (string Name, string Path, SourceKind Kind)[] folders) => WithScopeAsync(sp =>
        sp.GetRequiredService<ProjectService>().CreateAsync(AdminScope, new Project
        {
            Id = id, Name = name, IndexingMode = IndexingMode.Manual,
            Folders = folders.Select(f => new SourceFolder { Name = f.Name, Path = f.Path, Kind = f.Kind, GitMode = GitMode.None }).ToList(),
        }));

    /// <summary>Queues an indexing run through the coordinator and waits for it to finish.</summary>
    public async Task<IndexRun> IndexAndWaitAsync(string projectId, bool fullRebuild = false, TimeSpan? timeout = null)
    {
        var coordinator = Services.GetRequiredService<IIndexingCoordinator>();
        var run = await coordinator.EnqueueAsync(projectId, IndexTrigger.Manual, fullRebuild, "e2e");
        return await WaitForRunAsync(run.Id, timeout ?? TimeSpan.FromMinutes(3));
    }

    public async Task<IndexRun> WaitForRunAsync(Guid runId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var current = await WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().FirstAsync(r => r.Id == runId));
            if (current.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running)) return current;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Indexing run {runId} did not finish within {timeout}.");
            await Task.Delay(100);
        }
    }

    /// <summary>Stops the host but keeps the data directory (for a restart on the same data).</summary>
    public async ValueTask StopAsync()
    {
        await factory.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        if (!ownsRoot) return;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(300);
            }
        }
    }

    private sealed class Factory(string dataDirectory, AppServerOptions options) : WebApplicationFactory<Program>
    {
        public string DataDirectory { get; } = dataDirectory;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Production behavior (exception handler, no hot reload) with the static web assets of the build output.
            builder.UseEnvironment(options.EnvironmentName);
            builder.UseStaticWebAssets();
            builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
            builder.UseSetting("ContextIndex:DataDirectory", DataDirectory);
            builder.UseSetting("urls", "http://127.0.0.1:0");
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Warning");
            // Browser tests never send usage statistics to a real receiver.
            builder.UseSetting("ContextIndex:UsageStatistics:Endpoint", "");
            // The first-run setup starts the chosen models' downloads: browser tests point them at a closed port, never at the internet.
            if (!options.SeedAdministrator)
            {
                builder.UseSetting("ContextIndex:Models:DownloadBaseUrl", "http://127.0.0.1:9");
                builder.UseSetting("ContextIndex:Chat:DownloadBaseUrl", "http://127.0.0.1:9");
            }
            foreach (var (key, value) in options.Settings) builder.UseSetting(key, value);
            if (string.IsNullOrWhiteSpace(builder.GetSetting("ContextIndex:DataProtection:CertificatePath")))
                TestKeyProtection.Configure(this.DataDirectory, (key, value) => builder.UseSetting(key, value));
            builder.ConfigureServices(services =>
            {
                // No Windows event log (WebApplication.CreateBuilder adds it on Windows): the test servers must not write into the machine's
                // Application log, and the provider fails every log call once its EventLog is disposed ("Cannot access a disposed object.
                // Object name: 'EventLogInternal'"), which failed the fixture's DisposeAsync. The console provider (test output) stays.
                foreach (var descriptor in services.Where(d => d.ServiceType == typeof(ILoggerProvider) && d.ImplementationType == typeof(EventLogLoggerProvider)).ToList())
                    services.Remove(descriptor);
                // Program.Main's InitializeAsync is not executed under WebApplicationFactory: initialize the database
                // before any other hosted service (indexing coordinator, maintenance) starts.
                services.Insert(0, ServiceDescriptor.Singleton<IHostedService, DatabaseInitializerHostedService>());
                if (options.HashEmbeddings) services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
                if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_EPHEMERAL_KEYS") == "1")
                    services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
                options.ConfigureServices?.Invoke(services);
            });
        }
    }

    private sealed class DatabaseInitializerHostedService(DatabaseInitializer initializer) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => initializer.InitializeAsync(cancellationToken);
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
