// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Base class for browser tests: a fresh browser context per test (signed in as <see cref="DefaultUser"/>), console and
/// network error collection, Blazor interactivity waits, UI component helpers, and a screenshot plus Playwright trace in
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

    /// <summary>
    /// The browser asks for reduced motion (<see cref="ReducedMotion.Reduce"/>, the default here): the loading animations run their reduced
    /// versions (css/motion.css: opacity only, or a still mark; no box moves) and base.css cuts transitions short. So no test depends on
    /// animation timing, an element is never moving when a click waits for it to be "stable", and headless Chromium does not paint the
    /// endless animations (shimmer, aura, skeleton sheen, progress stripes) frame by frame on the CPU the server shares. Tests of the
    /// motion itself (<c>MotionTests</c>) ask for full motion.
    /// </summary>
    protected virtual ReducedMotion Motion => ReducedMotion.Reduce;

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
            ReducedMotion = Motion,
        };
        if (credentials is { } c) options.StorageState = await Fixture.GetStorageStateAsync(Playwright.Browser, c.User, c.Password);
        Context = await Playwright.Browser.NewContextAsync(options);
        Context.SetDefaultTimeout(20_000);
        await Context.Tracing.StartAsync(new TracingStartOptions { Screenshots = true, Snapshots = true, Sources = false });
        await Context.AddInitScriptAsync(ToastRecorder);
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
        await Page.GotoAsync(path, new() { WaitUntil = WaitUntilState.Commit });
        await WaitForInteractiveAsync();
    }

    /// <summary>Opens every closed section of the sidebar: only the first one and the current page's start open.</summary>
    protected async Task OpenNavSectionsAsync()
    {
        var closed = Page.Locator("details.ci-sidenav-section:not([open]) > summary");
        await Expect(Page.Locator("details.ci-sidenav-section").First).ToBeVisibleAsync();
        while (await closed.CountAsync() is var count && count > 0)
        {
            await closed.First.ClickAsync();
            await Expect(closed).ToHaveCountAsync(count - 1);
        }
    }

    protected Task OpenTabAsync(string pageId, string tabId) =>
        OpenTabAsync(this.Page.Locator($"[data-ui-id='{pageId}.tab.{tabId}']"));

    protected static async Task OpenTabAsync(ILocator tab)
    {
        await tab.ClickAsync();
        await Expect(tab).ToHaveAttributeAsync("aria-selected", "true");
    }

    protected Task WaitForInteractiveAsync() => WaitForInteractiveAsync(Page);

    /// <summary>
    /// The full view (every stage bar) of a run in "Recently finished" on the indexing page: opens the folded list when it is closed and
    /// expands the run's row (<paramref name="row"/> filters the rows, e.g. <c>[data-run='…']</c> or <c>[data-ui-key=alpha]</c>).
    /// </summary>
    protected async Task<ILocator> OpenFinishedRunAsync(string row)
    {
        var section = Page.GetByTestId("finished-runs");
        var toggle = section.GetByTestId("finished-runs-toggle");
        await Expect(toggle).ToBeVisibleAsync();
        if (await toggle.GetAttributeAsync("aria-expanded") != "true") await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        var item = section.Locator($"[data-testid=finished-run]{row}");
        var expand = item.GetByTestId("finished-run-expand");
        await Expect(expand).ToBeVisibleAsync();
        if (await expand.GetAttributeAsync("aria-expanded") != "true") await expand.ClickAsync();
        await Expect(expand).ToHaveAttributeAsync("aria-expanded", "true");
        return item.GetByTestId("finished-run-stages").Locator("[data-testid=index-progress]");
    }

    /// <summary>
    /// Chooses a UI language in the top bar's language picker and waits until the page has been loaded again in that language and is
    /// interactive. The option is a link through /culture/set: until the new page replaces it, the old one is still there - and still
    /// interactive, so waiting for interactivity alone could return at once and the next action would hit the page being replaced.
    /// </summary>
    protected async Task SwitchLanguageAsync(string code)
    {
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-" + code).ClickAsync();
        await Assertions.Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", code);
        await WaitForInteractiveAsync();
    }

    protected static Task WaitForInteractiveAsync(IPage page) =>
        page.Locator("#ci-interactive[data-interactive='true']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached, Timeout = 60_000 });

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


    /// <summary>
    /// Clicks a copy button and returns the clipboard text once it satisfies <paramref name="expected"/>. Copying is
    /// asynchronous (the click returns before the text is written), and the clipboard is shared with the other tests, so
    /// clipboard tests run one at a time and wait for the new content instead of reading it right after the click.
    /// The context needs the clipboard-read/clipboard-write permissions.
    /// </summary>
    protected async Task<string> CopyAndReadClipboardAsync(ILocator copyButton, Func<string, bool> expected, string what)
    {
        await ClipboardLock.Gate.WaitAsync();
        try
        {
            // Another browser process (for example a test outside this assembly's gate) may still overwrite the shared
            // clipboard, so copy again a few times before giving up.
            var deadline = DateTime.UtcNow.AddSeconds(20);
            var last = "";
            while (true)
            {
                await Page.EvaluateAsync("() => navigator.clipboard.writeText('')");
                await copyButton.ClickAsync();
                var attemptEnd = DateTime.UtcNow.AddSeconds(4);
                while (DateTime.UtcNow < attemptEnd)
                {
                    last = await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()");
                    if (expected(last)) return last;
                    await Task.Delay(100);
                }
                if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting for {what}; last value: {last}");
            }
        }
        finally
        {
            ClipboardLock.Gate.Release();
        }
    }

    // ------------------------------------------------------------------ UI component helpers

    /// <summary>
    /// Selects an option of a select (a native <c>&lt;select&gt;</c> of the Select component) identified by its label. The
    /// change is a server round trip; the helper waits until the select shows the chosen option.
    /// </summary>
    protected async Task SelectAsync(string label, string option, ILocator? scope = null)
    {
        var root = scope ?? Page.Locator("body");
        var select = root.GetByRole(AriaRole.Combobox, new() { Name = label, Exact = true });
        await select.SelectOptionAsync(new SelectOptionValue { Label = option });
        await Expect(select.Locator("option:checked")).ToHaveTextAsync(option);
    }

    /// <summary>
    /// Toggles checkboxes (e.g. the filter options of a filter group) identified by their labels inside the group with the
    /// given accessible name. Each toggle is a server round trip: the helper waits until the checkbox state has flipped
    /// before the next click.
    /// </summary>
    protected async Task ToggleMultiSelectAsync(string label, params string[] options)
    {
        // Fieldset legends may carry a hint after the label ("Projects · all projects when empty").
        var group = Page.GetByRole(AriaRole.Group, new() { Name = label }).First;
        foreach (var name in options)
        {
            var checkbox = group.GetByRole(AriaRole.Checkbox, new() { Name = name, Exact = true });
            var wasChecked = await checkbox.IsCheckedAsync();
            await checkbox.ClickAsync();
            if (wasChecked) await Expect(checkbox).Not.ToBeCheckedAsync();
            else await Expect(checkbox).ToBeCheckedAsync();
        }
    }

    /// <summary>
    /// Chooses a model in the chat composer's model picker (ChatModelPicker: a button with a listbox): opens it and clicks the model's option.
    /// "" or the default model's reference choose the default model's option, which makes the conversation follow the default again.
    /// Waits until the list is closed; the conversation's model is the button's <c>data-value</c>.
    /// </summary>
    protected static async Task ChooseModelAsync(IPage page, string reference)
    {
        var trigger = page.GetByTestId("chat-model");
        await Expect(trigger).ToBeEnabledAsync();
        await trigger.ClickAsync();
        var list = page.GetByTestId("chat-model-list");
        await Expect(list).ToBeVisibleAsync();
        var option = reference.Length == 0 ? list.Locator("[role=option][data-default=true]") : list.Locator($"[role=option][data-ref='{reference}']");
        await option.ClickAsync();
        await Expect(page.GetByTestId("chat-model-popover")).ToHaveCountAsync(0);
    }

    /// <summary><see cref="ChooseModelAsync(IPage, string)"/> on the test's page.</summary>
    protected Task ChooseModelAsync(string reference) => ChooseModelAsync(Page, reference);

    /// <summary>The selected option of the select with the given label (a native select's own text lists all options).</summary>
    protected ILocator SelectedOption(string label, ILocator? scope = null) =>
        (scope ?? Page.Locator("body")).GetByRole(AriaRole.Combobox, new() { Name = label, Exact = true }).Locator("option:checked");

    /// <summary>
    /// The first step of the setup page: enters the setup token and continues (enhanced form handling, no page load) to the database step.
    /// Opens the token step first when the page shows another one.
    /// </summary>
    protected async Task AcceptSetupTokenAsync(string token)
    {
        if (await Page.Locator("#setupToken").CountAsync() == 0) await Page.GotoAsync("/account/setup?step=token");
        await Page.Locator("#setupToken").FillAsync(token);
        await Page.GetByTestId("setup-token-continue").ClickAsync();
        await Expect(Page.GetByTestId("setup-database")).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }

    /// <summary>From the database step: keeps the database and the usage statistics choice and opens the administrator step.</summary>
    protected async Task ContinueToAdministratorAsync()
    {
        await Page.GetByTestId("setup-database-continue").ClickAsync();
        await Expect(Page.GetByTestId("setup-usage")).ToBeVisibleAsync();
        await Page.GetByTestId("setup-usage-continue").ClickAsync();
        await ChooseSetupModelsAsync();
    }

    /// <summary>The models step: keeps the preselected models, accepts their licenses and opens the administrator step.</summary>
    protected async Task ChooseSetupModelsAsync()
    {
        await Expect(Page.GetByTestId("setup-models")).ToBeVisibleAsync();
        await Page.GetByTestId("setup-models-accept").CheckAsync();
        await Page.GetByTestId("setup-models-continue").ClickAsync();
        await Expect(Page.GetByTestId("setup-administrator")).ToBeVisibleAsync();
    }

    /// <summary>The administrator step: fills the form and selects Create administrator.</summary>
    protected async Task SubmitAdministratorAsync(string user, string password, string? confirmation = null)
    {
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await Page.GetByLabel("Confirm password").FillAsync(confirmation ?? password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" }).ClickAsync();
    }

    /// <summary>
    /// The steps of the first-run setup after the administrator form: save the recovery codes (tick the confirmation, continue), then skip
    /// the optional e-mail step. Ends on the dashboard. Returns the codes that were shown.
    /// </summary>
    protected async Task<IReadOnlyList<string>> CompleteSetupAfterAdministratorAsync()
    {
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?setup=1$"));
        var codes = await Page.GetByTestId("recovery-code").AllTextContentsAsync();
        await Page.GetByTestId("recovery-codes-saved-check").CheckAsync();
        await Page.GetByTestId("recovery-codes-continue").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/account/setup/email$"));
        await Page.GetByTestId("setup-email-skip").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        return codes;
    }

    /// <summary>
    /// Saves the recovery codes a new user (or one whose codes an administrator renewed) has to save first: opens the page when not on it,
    /// ticks the confirmation and continues. Returns the codes that were shown.
    /// </summary>
    protected async Task<IReadOnlyList<string>> SaveRecoveryCodesAsync()
    {
        if (!Page.Url.Contains("/account/recovery-codes", StringComparison.Ordinal)) await Page.GotoAsync("/account/recovery-codes");
        var codes = await Page.GetByTestId("recovery-code").AllTextContentsAsync();
        await Page.GetByTestId("recovery-codes-saved-check").CheckAsync();
        await Page.GetByTestId("recovery-codes-continue").ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/recovery-codes", StringComparison.Ordinal));
        return codes;
    }

    /// <summary>Signs out through the user menu (a form POST with an antiforgery token).</summary>
    protected async Task SignOutAsync()
    {
        await Page.GetByTestId("user-menu").ClickAsync();
        await Page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();
    }

    /// <summary>Toast notifications (status and alert live regions) containing the text.</summary>
    protected ILocator Snackbar(string text) => Page.Locator(".ci-toast").Filter(new() { HasText = text });

    private const int SnackbarTimeoutMs = 15_000;

    /// <summary>
    /// Records every toast the page shows in <c>window.__ciToasts</c> (lower-case text with collapsed whitespace, and whether an
    /// expectation has matched it). Added to each browser context, so it runs in every document before the page's own scripts.
    /// </summary>
    private const string ToastRecorder = """
        (() => {
          const log = window.__ciToasts = [];
          const normalize = s => (s || '').replace(/\s+/g, ' ').trim().toLowerCase();
          const record = node => {
            if (!(node instanceof Element)) return;
            for (const toast of node.matches('.ci-toast') ? [node] : node.querySelectorAll('.ci-toast'))
              log.push({ text: normalize(toast.textContent), matched: false });
          };
          new MutationObserver(mutations => { for (const m of mutations) for (const n of m.addedNodes) record(n); })
            .observe(document, { childList: true, subtree: true });
        })();
        """;

    /// <summary>
    /// True once a toast containing the text is visible or was shown since the last expectation that matched it; the matching
    /// recorded toasts are then marked, so expecting the same message again needs a new toast.
    /// </summary>
    private const string ToastShown = """
        text => {
          const normalize = s => (s || '').replace(/\s+/g, ' ').trim().toLowerCase();
          const log = window.__ciToasts || [];
          const visible = [...document.querySelectorAll('.ci-toast')].some(t => t.checkVisibility() && normalize(t.textContent).includes(text));
          if (!visible && !log.some(e => !e.matched && e.text.includes(text))) return false;
          for (const e of log) if (e.text.includes(text)) e.matched = true;
          return true;
        }
        """;

    /// <summary>
    /// Expects a toast containing <paramref name="text"/>. Non-error toasts disappear after <c>ToastHost.Lifetime</c> (6 s); a toast
    /// that was shown and has expired before the expectation polled (the test process stalled under CPU load between the action and
    /// this call) still counts, because <see cref="ToastRecorder"/> recorded it when it was added to the page.
    /// </summary>
    protected async Task ExpectSnackbarAsync(string text)
    {
        var needle = Regex.Replace(text, @"\s+", " ").Trim().ToLowerInvariant();
        var until = DateTime.UtcNow.AddMilliseconds(SnackbarTimeoutMs);
        while (true)
        {
            try
            {
                var remaining = Math.Max(1, (until - DateTime.UtcNow).TotalMilliseconds);
                await Page.WaitForFunctionAsync(ToastShown, needle, new() { Timeout = (float)remaining, PollingInterval = 100 });
                return;
            }
            catch (PlaywrightException ex) when (ex.Message.Contains("Execution context was destroyed", StringComparison.Ordinal) && DateTime.UtcNow < until)
            {
                // A full page load replaced the document: wait in the new one (whose recorder starts with it).
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                var shown = await Page.Locator(".ci-toast").AllInnerTextsAsync();
                var recorded = await Page.EvaluateAsync<string[]?>("() => (window.__ciToasts || []).map(e => e.text)");
                throw new PlaywrightException($"Toast '{text}' not shown. Visible toasts: [{string.Join(" | ", shown)}]. " +
                                              $"Shown on this page: [{string.Join(" | ", recorded ?? [])}]. {ex.Message}");
            }
        }
    }

    /// <summary>Open modal dialogs (native <c>&lt;dialog open&gt;</c>: role dialog, or alertdialog for destructive confirmations).</summary>
    protected ILocator Dialog => Page.Locator("dialog[open]");

    /// <summary>Answers an open confirmation dialog by clicking the button with the given text.</summary>
    protected async Task ConfirmDialogAsync(string button)
    {
        var dialog = Dialog.Last;
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = button, Exact = true }).ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
    }

    /// <summary>Waits until no loading skeleton is shown.</summary>
    protected async Task WaitForLoadedAsync() => await Expect(Page.Locator("[data-testid=loading]")).ToHaveCountAsync(0, new() { Timeout = 60_000 });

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

/// <summary>
/// One lock for every test class: the clipboard of headless Chromium is the operating system's clipboard (on macOS in
/// particular), shared by all tests running in parallel. It must not live in the generic <see cref="BrowserTest{TFixture}"/>,
/// whose static fields exist once per fixture type.
/// </summary>
internal static class ClipboardLock
{
    public static readonly SemaphoreSlim Gate = new(1, 1);
}
