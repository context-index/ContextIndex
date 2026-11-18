using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Base class for browser tests: a fresh browser context per test (signed in as <see cref="DefaultUser"/>), console and
/// network error collection, Blazor interactivity waits, MudBlazor helpers, and a screenshot plus Playwright trace in
/// the test output directory (<c>playwright-artifacts</c>) when a test fails.
/// </summary>
public abstract partial class BrowserTest<TFixture> : IAsyncLifetime where TFixture : ServerFixture
{
    private readonly List<Regex> allowedConsoleErrors = [];
    private readonly List<Regex> allowedFailedRequests = [];
    private readonly List<string> consoleErrors = [];
    private readonly List<string> failedRequests = [];
    private readonly Lock gate = new();

    protected BrowserTest(TFixture fixture, PlaywrightFixture playwright)
    {
        Fixture = fixture;
        Playwright = playwright;
        // Debug builds made with the .NET 11 SDK include a Blazor hot-reload browser module that probes this file.
        AllowConsoleError("dotnet-browser-tools/hot-reload-settings[.]json");
        AllowFailedRequest("dotnet-browser-tools/hot-reload-settings[.]json");
    }

    protected TFixture Fixture { get; }
    protected PlaywrightFixture Playwright { get; }
    protected AppServer Server => Fixture.Server;
    protected IBrowserContext Context { get; private set; } = default!;
    protected IPage Page { get; private set; } = default!;

    /// <summary>User the test starts signed in as (null: anonymous).</summary>
    protected virtual (string User, string Password)? DefaultUser => (AppServer.AdminUser, AppServer.AdminPassword);

    public static string ArtifactsDirectory => Path.Combine(AppContext.BaseDirectory, "playwright-artifacts");

    public virtual async ValueTask InitializeAsync()
    {
        var browser = Playwright.Browser;
        await OpenContextAsync(DefaultUser);
    }

    /// <summary>Replaces the browser context with one signed in as another user (or anonymous).</summary>
    protected async Task SwitchUserAsync(string? user, string? password)
    {
        await CloseContextAsync(saveArtifacts: false);
        await OpenContextAsync(user is null ? null : (user, password!));
    }

    private async Task OpenContextAsync((string User, string Password)? credentials)
    {
        var options = new BrowserNewContextOptions
        {
            BaseURL = Server.BaseUrl,
            Locale = "en-US",
            ViewportSize = new ViewportSize { Width = 1440, Height = 1000 },
            AcceptDownloads = true,
        };
        if (credentials is { } c) options.StorageState = await Fixture.GetStorageStateAsync(Playwright.Browser, c.User, c.Password);
        Context = await Playwright.Browser.NewContextAsync(options);
        Context.SetDefaultTimeout(20_000);
        await Context.Tracing.StartAsync(new TracingStartOptions { Screenshots = true, Snapshots = true, Sources = false });
        Page = await Context.NewPageAsync();
        AttachListeners(Page);
    }

    protected void AttachListeners(IPage page)
    {
        page.Console += (_, message) =>
        {
            if (message.Type != "error") return;
            lock (gate) consoleErrors.Add($"{page.Url}: {message.Text} ({message.Location})");
        };
        page.PageError += (_, error) =>
        {
            lock (gate) consoleErrors.Add($"{page.Url}: uncaught {error}");
        };
        page.RequestFailed += (_, request) =>
        {
            var failure = request.Failure ?? "";
            // Navigations away from a page abort its pending requests (and downloads abort the navigation itself).
            if (failure.Contains("ERR_ABORTED", StringComparison.Ordinal)) return;
            lock (gate) failedRequests.Add($"{request.Method} {request.Url}: {failure}");
        };
        page.Response += (_, response) =>
        {
            if (response.Status < 400) return;
            lock (gate) failedRequests.Add($"{response.Request.Method} {response.Url}: HTTP {response.Status}");
        };
    }

    /// <summary>Console errors matching the pattern are expected by the test.</summary>
    protected void AllowConsoleError(string pattern) => allowedConsoleErrors.Add(new Regex(pattern, RegexOptions.IgnoreCase));

    /// <summary>Failed requests (method, URL and status) matching the pattern are expected by the test.</summary>
    protected void AllowFailedRequest(string pattern) => allowedFailedRequests.Add(new Regex(pattern, RegexOptions.IgnoreCase));

    protected IReadOnlyList<string> UnexpectedConsoleErrors()
    {
        lock (gate) return consoleErrors.Where(e => !allowedConsoleErrors.Any(p => p.IsMatch(e))).ToList();
    }

    protected IReadOnlyList<string> UnexpectedFailedRequests()
    {
        lock (gate) return failedRequests.Where(e => !allowedFailedRequests.Any(p => p.IsMatch(e))).ToList();
    }

    protected void ClearCollectedErrors()
    {
        lock (gate)
        {
            consoleErrors.Clear();
            failedRequests.Clear();
        }
    }

    /// <summary>Asserts that the Blazor error UI is hidden and no unexpected console errors or failed requests occurred.</summary>
    protected async Task AssertHealthyAsync()
    {
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        Assert.Empty(UnexpectedConsoleErrors());
        Assert.Empty(UnexpectedFailedRequests());
    }

    /// <summary>Navigates (full page load) and waits until the Blazor circuit has rendered interactively.</summary>
    protected async Task GotoAsync(string path)
    {
        await Page.GotoAsync(path);
        await WaitForInteractiveAsync();
    }

    protected Task WaitForInteractiveAsync() => WaitForInteractiveAsync(Page);

    protected static Task WaitForInteractiveAsync(IPage page) =>
        page.Locator("#ci-interactive[data-interactive='true']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached });

    /// <summary>Path and query of the current page URL.</summary>
    protected string CurrentPath
    {
        get
        {
            var uri = new Uri(Page.Url);
            return uri.PathAndQuery;
        }
    }

    /// <summary>Polls <paramref name="probe"/> until <paramref name="condition"/> holds (for values that are not DOM assertions).</summary>
    protected static async Task<T> EventuallyAsync<T>(Func<Task<T>> probe, Func<T, bool> condition, string what, int timeoutMs = 20_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        T value;
        while (!condition(value = await probe()))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting for {what}; last value: {value}");
            await Task.Delay(100);
        }
        return value;
    }

    // The clipboard of headless Chromium is the operating system's clipboard, shared by all tests running in parallel.
    private static readonly SemaphoreSlim ClipboardGate = new(1, 1);

    /// <summary>
    /// Clicks a copy button and returns the clipboard text once it satisfies <paramref name="expected"/>. Copying is
    /// asynchronous (the click returns before the text is written), and the clipboard is shared with the other tests, so
    /// clipboard tests run one at a time and wait for the new content instead of reading it right after the click.
    /// The context needs the clipboard-read/clipboard-write permissions.
    /// </summary>
    protected async Task<string> CopyAndReadClipboardAsync(ILocator copyButton, Func<string, bool> expected, string what)
    {
        await ClipboardGate.WaitAsync();
        try
        {
            await Page.EvaluateAsync("() => navigator.clipboard.writeText('')");
            await copyButton.ClickAsync();
            return await EventuallyAsync(() => Page.EvaluateAsync<string>("() => navigator.clipboard.readText()"), expected, what);
        }
        finally
        {
            ClipboardGate.Release();
        }
    }

    // ------------------------------------------------------------------ MudBlazor helpers

    /// <summary>Selects an option of a MudSelect identified by its label.</summary>
    protected async Task SelectAsync(string label, string option, ILocator? scope = null)
    {
        var root = scope ?? Page.Locator("body");
        await root.GetByRole(AriaRole.Combobox, new() { Name = label, Exact = true }).ClickAsync();
        await Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = option, Exact = true }).ClickAsync();
        await Expect(Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option)).ToHaveCountAsync(0);
    }

    /// <summary>
    /// Toggles options of a multi-selection MudSelect and closes its list. Each option click is a server round trip: the
    /// helper waits until the option's <c>aria-selected</c> state has flipped (the server applied the selection and
    /// re-rendered) before the next click or key. Pressing Escape while a selection was still in flight left the list open
    /// on a busy machine, where it then covered the controls below it.
    /// </summary>
    protected async Task ToggleMultiSelectAsync(string label, params string[] options)
    {
        var combobox = Page.GetByRole(AriaRole.Combobox, new() { Name = label, Exact = true });
        await combobox.ClickAsync();
        foreach (var name in options)
        {
            var option = Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = name, Exact = true });
            var wasSelected = await option.GetAttributeAsync("aria-selected") == "true";
            await option.ClickAsync();
            await Expect(option).ToHaveAttributeAsync("aria-selected", wasSelected ? "false" : "true");
        }
        // Escape is handled by the select's key interceptor, i.e. while the focus is on the select.
        await Expect(combobox).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option)).ToHaveCountAsync(0);
    }

    protected ILocator Snackbar(string text) => Page.Locator(".mud-snackbar").Filter(new() { HasText = text });

    protected async Task ExpectSnackbarAsync(string text)
    {
        try
        {
            await Expect(Snackbar(text).First).ToBeVisibleAsync();
        }
        catch (PlaywrightException ex)
        {
            var shown = await Page.Locator(".mud-snackbar").AllInnerTextsAsync();
            throw new PlaywrightException($"Snackbar '{text}' not shown. Visible snackbars: [{string.Join(" | ", shown)}]. {ex.Message}");
        }
    }

    protected ILocator Dialog => Page.GetByRole(AriaRole.Dialog);

    /// <summary>Confirms an open MudBlazor message box by clicking the button with the given text.</summary>
    protected async Task ConfirmDialogAsync(string button)
    {
        var dialog = Dialog.Last;
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = button, Exact = true }).ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
    }

    // ------------------------------------------------------------------ teardown

    public virtual async ValueTask DisposeAsync()
    {
        var failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        var console = UnexpectedConsoleErrors();
        var network = UnexpectedFailedRequests();
        var unhealthy = console.Count > 0 || network.Count > 0;
        await CloseContextAsync(saveArtifacts: failed || unhealthy);
        GC.SuppressFinalize(this);
        if (!failed && unhealthy)
            throw new InvalidOperationException("Unexpected browser errors:" + Environment.NewLine +
                                                string.Join(Environment.NewLine, console.Concat(network)));
    }

    private async Task CloseContextAsync(bool saveArtifacts)
    {
        if (Context is null) return;
        try
        {
            if (saveArtifacts)
            {
                Directory.CreateDirectory(ArtifactsDirectory);
                var name = ArtifactName();
                try
                {
                    if (!Page.IsClosed) await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ArtifactsDirectory, name + ".png"), FullPage = true });
                }
                catch (PlaywrightException)
                {
                    // The page may have crashed; the trace is still useful.
                }
                await Context.Tracing.StopAsync(new TracingStopOptions { Path = Path.Combine(ArtifactsDirectory, name + ".trace.zip") });
                TestContext.Current.SendDiagnosticMessage($"Playwright artifacts: {Path.Combine(ArtifactsDirectory, name)}.(png|trace.zip)");
            }
            else
            {
                await Context.Tracing.StopAsync();
            }
        }
        finally
        {
            await Context.CloseAsync();
        }
    }

    private static string ArtifactName()
    {
        var test = TestContext.Current.Test?.TestDisplayName ?? "test";
        var safe = InvalidFileChars().Replace(test, "_");
        return (safe.Length > 120 ? safe[..120] : safe) + "-" + DateTime.UtcNow.ToString("HHmmss", System.Globalization.CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("[^A-Za-z0-9_.-]+")]
    private static partial Regex InvalidFileChars();
}
