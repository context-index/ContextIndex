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
        server = await AppServer.StartAsync(Options);
        await SeedAsync(server);
    }

    /// <summary>Seeds data (projects, users, indexes) after the server has started.</summary>
    protected virtual Task SeedAsync(AppServer app) => Task.CompletedTask;

    /// <summary>Signs in through the login form once per user and returns the browser storage state (cookies).</summary>
    public async Task<string> GetStorageStateAsync(IBrowser browser, string userName, string password)
    {
        if (storageStates.TryGetValue(userName, out var cached)) return cached;
        await loginGate.WaitAsync();
        try
        {
            if (storageStates.TryGetValue(userName, out cached)) return cached;
            await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = Server.BaseUrl });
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
        GC.SuppressFinalize(this);
    }
}
