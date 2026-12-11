// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A web application instance shared by the tests of one test class. Sign-ins are performed once per user through
/// the real login form and the resulting cookies are reused by every test (the login endpoint is rate limited).
/// </summary>
public class ServerFixture : IAsyncLifetime
{
    private readonly ConcurrentDictionary<string, string> storageStates = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim loginGate = new(1, 1);
    private AppServer? server;

    public AppServer Server => server ?? throw new InvalidOperationException("Server not started.");

    protected virtual AppServerOptions Options => new();

    public virtual async ValueTask InitializeAsync()
    {
        server = await StartServerAsync(Options);
        await SeedAsync(server);
    }

    /// <summary>Starts the server of the fixture (a new temporary data directory unless the options name one).</summary>
    protected virtual Task<AppServer> StartServerAsync(AppServerOptions options) => AppServer.StartAsync(options);

    /// <summary>Seeds data (projects, users, indexes) after the server has started.</summary>
    protected virtual Task SeedAsync(AppServer app) => Task.CompletedTask;

    /// <summary>
    /// Stops the server and starts a new one on the same data directory with different options (e.g. configuration that
    /// only takes effect at startup). Cached sign-ins are discarded.
    /// </summary>
    public async Task RestartAsync(IDictionary<string, string?> settings, bool hashEmbeddings = true, Func<Task>? whileStopped = null,
        bool seedAdministrator = true)
    {
        var dataDirectory = Server.DataDirectory;
        await Server.StopAsync();
        if (whileStopped is not null) await whileStopped();
        storageStates.Clear();
        server = await AppServer.StartAsync(new AppServerOptions
        {
            DataDirectory = dataDirectory, Settings = settings, HashEmbeddings = hashEmbeddings, SeedAdministrator = seedAdministrator,
            ConfigureServices = Options.ConfigureServices,
        });
        restartedRoot ??= Path.GetDirectoryName(dataDirectory);
    }

    private string? restartedRoot;

    /// <summary>Signs in through the login form once per user and returns the browser storage state (cookies).</summary>
    public async Task<string> GetStorageStateAsync(IBrowser browser, string userName, string password)
    {
        if (storageStates.TryGetValue(userName, out var cached)) return cached;
        await loginGate.WaitAsync();
        try
        {
            if (storageStates.TryGetValue(userName, out cached)) return cached;
            await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = Server.BaseUrl, ReducedMotion = ReducedMotion.Reduce });
            var page = await context.NewPageAsync();
            await page.GotoAsync("/account/login");
            await page.GetByLabel("User name").FillAsync(userName);
            await page.GetByLabel("Password").FillAsync(password);
            await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
            await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
            var state = await context.StorageStateAsync();
            storageStates[userName] = state;
            return state;
        }
        finally
        {
            loginGate.Release();
        }
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (server is not null) await server.DisposeAsync();
        loginGate.Dispose();
        if (restartedRoot is not null)
        {
            // Restarted servers do not own the data directory; remove the original temporary root here.
            try { Directory.Delete(restartedRoot, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        GC.SuppressFinalize(this);
    }
}
