using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase;

/// <summary>
/// Screenshots of the real UI with Playwright (Chromium, device scale factor 2), once per theme: full pages and element crops. The
/// files land in <c>&lt;work&gt;/captures/&lt;theme&gt;/&lt;name&gt;.png</c>; <c>captures/manifest.json</c> records their CSS sizes.
/// </summary>
public sealed class Capture(DemoHost host, ShowcaseOptions options, Action<string> log)
{
    public const float Scale = 2;
    public static readonly string[] Themes = ["light", "dark"];

    private readonly Dictionary<string, object> manifest = [];

    private string ManifestPath => Path.Combine(options.CapturesDirectory, "manifest.json");

    public async Task RunAsync()
    {
        log("Installing Chromium for Playwright (no-op when present)");
        var exit = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (exit != 0) throw new InvalidOperationException("playwright install chromium failed with exit code " + exit);

        // A partial run (--steps) keeps the entries of the other steps.
        if (options.Steps is not null && File.Exists(ManifestPath))
            foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(await File.ReadAllTextAsync(ManifestPath))!)
                manifest[key] = value;

        await AcknowledgeAlertsAsync();

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var state = await SignInAsync(browser);
        foreach (var theme in Themes)
        {
            log($"Capturing ({theme})");
            var dir = Path.Combine(options.CapturesDirectory, theme);
            Directory.CreateDirectory(dir);
            await using var context = await NewContextAsync(browser, state, theme, "en");
            var page = await context.NewPageAsync();
            await CaptureEnglishAsync(page, dir);
            if (Runs("arabic"))
            {
                await using var arabic = await NewContextAsync(browser, state, theme, "ar");
                await CaptureArabicAsync(await arabic.NewPageAsync(), dir);
            }
        }
        await File.WriteAllTextAsync(ManifestPath,
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>
    /// Acknowledges the open alerts, as the administrator would after reading them: resource alerts reflect the machine that runs
    /// the generator (CPU, disk), not the demo, and would put a warning badge on every screenshot. They are logged.
    /// </summary>
    private async Task AcknowledgeAlertsAsync()
    {
        var user = await host.EnsureAdministratorAsync();
        var scope = DemoHost.AdminScope with { UserId = user.Id, DisplayName = user.DisplayName ?? DemoHost.AdminDisplayName };
        await host.WithScopeAsync(async sp =>
        {
            var service = sp.GetRequiredService<ContextIndex.Modules.Monitoring.Notifications.NotificationService>();
            var list = await service.ListAsync(scope, false, null, 500, CancellationToken.None);
            foreach (var item in list.Items.Where(n => n.AcknowledgedAt is null && n.Id != 0))
            {
                log($"  acknowledging alert: {item.Kind}: {item.Title}");
                await service.AcknowledgeAsync(scope, item.Id, CancellationToken.None);
            }
        });
    }

    private async Task<string> SignInAsync(IBrowser browser)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = host.BaseUrl, Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/account/login");
        await page.GetByLabel("User name").FillAsync(DemoHost.AdminUser);
        await page.GetByLabel("Password").FillAsync(DemoHost.AdminPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        return await context.StorageStateAsync();
    }

    private async Task<IBrowserContext> NewContextAsync(IBrowser browser, string state, string theme, string language)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = host.BaseUrl,
            StorageState = state,
            Locale = language == "ar" ? "ar" : "en-US",
            TimezoneId = "Europe/Berlin",
            ColorScheme = theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            ViewportSize = new ViewportSize { Width = 1440, Height = 900 },
            DeviceScaleFactor = Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        context.SetDefaultTimeout(30_000);
        await context.AddCookiesAsync([new Cookie { Name = ".AspNetCore.Culture", Value = $"c={language}|uic={language}", Url = host.BaseUrl }]);
        // The stored theme wins over prefers-color-scheme (js/theme-init.js): set it explicitly.
        await context.AddInitScriptAsync($"try {{ localStorage.setItem('ci-theme', '{theme}'); }} catch (e) {{}}");
        return context;
    }

    public const string DemoQuestion = "How does the gateway prevent duplicate payment requests?";
    public const string DemoTable = "table:payments.payment_intents";

    private async Task CaptureEnglishAsync(IPage page, string dir)
    {
        if (Runs("dashboard")) await DashboardAsync(page, dir);
        if (Runs("search")) await SearchAsync(page, dir);
        if (Runs("graph")) await GraphAsync(page, dir);
        if (Runs("developers")) await DevelopersAsync(page, dir);
        if (Runs("models")) await ModelsAsync(page, dir);
        if (Runs("chat")) await ChatAsync(page, dir);
    }

    private bool Runs(string step) => options.Steps is null || options.Steps.Contains(step);

    private async Task DashboardAsync(IPage page, string dir)
    {
        // Dashboard: the viewport, the full page, element crops and the boxes of the regions the feature callouts magnify.
        await GotoAsync(page, "/");
        await page.Locator("[data-testid=kpis]").WaitForAsync();
        await SettleAsync(page);
        await ShotPageAsync(page, dir, "dashboard");
        await RecordBoxesAsync(page, "dashboard", new()
        {
            ["hero-search"] = "[data-testid=hero-search] form",
            ["hero-eyebrow"] = "[data-testid=hero-search] .ci-hero-eyebrow",
            ["kpis"] = "[data-testid=kpis]",
            ["kpi-relationships"] = "[data-testid=kpis] > .ci-stat:nth-child(5)",
            ["kpi-latency"] = "[data-testid=kpis] > .ci-stat:nth-child(6)",
            ["health"] = "[data-testid=system-health]",
            ["health-embeddings"] = "[data-testid=system-health] .ci-health-item:nth-child(2)",
            ["health-store"] = "[data-testid=system-health] .ci-health-item:nth-child(1)",
            ["throughput"] = "[data-testid=throughput]",
        });
        await ShotPageAsync(page, dir, "dashboard-full", fullPage: true);
        await ShotElementAsync(page, dir, "dashboard-kpis", "[data-testid=kpis]");
        for (var i = 1; i <= 6; i++) await ShotElementAsync(page, dir, $"dashboard-kpi-{i}", $"[data-testid=kpis] > .ci-stat:nth-child({i})");
        await ShotElementAsync(page, dir, "dashboard-hero", "[data-testid=hero-search]");
        await ShotElementAsync(page, dir, "dashboard-health", "[data-testid=system-health]");
        await ShotElementAsync(page, dir, "dashboard-throughput", "[data-testid=throughput]");
        await ShotElementAsync(page, dir, "dashboard-projects", "[data-testid=overview-projects]");
        await ShotElementAsync(page, dir, "dashboard-activity", "[data-testid=recent-activity]", maxHeight: 300);

    }

    private async Task SearchAsync(IPage page, string dir)
    {
        // Search: hybrid results of the demo question.
        await GotoAsync(page, "/search?mode=hybrid&q=" + Uri.EscapeDataString(DemoQuestion));
        await page.Locator("[data-testid=search-result]").First.WaitForAsync();
        await SettleAsync(page);
        await ShotPageAsync(page, dir, "search");
        await ShotElementAsync(page, dir, "search-result", "[data-testid=search-result]");

    }

    private async Task GraphAsync(IPage page, string dir)
    {
        // Knowledge graph: the direct neighbourhood of the payment_intents table, fitted to the canvas.
        await GotoAsync(page, "/graph/knowledge?depth=1&focus=" + Uri.EscapeDataString(DemoTable));
        await page.Locator("[data-testid=graph-canvas]").WaitForAsync();
        await SettleAsync(page, 1500);
        var fit = page.Locator("[data-testid=graph-fit]");
        if (await fit.CountAsync() > 0) { await fit.First.ClickAsync(); await page.WaitForTimeoutAsync(800); }
        await ShotPageAsync(page, dir, "graph");
        await ShotElementAsync(page, dir, "graph-canvas", "[data-testid=graph-canvas-host]");

        // Depth 2 and the cross-project map, for comparison.
        await GotoAsync(page, "/graph/knowledge?depth=2&maxNodes=40&focus=" + Uri.EscapeDataString(DemoTable));
        await page.Locator("[data-testid=graph-canvas]").WaitForAsync();
        await SettleAsync(page, 1500);
        await ShotElementAsync(page, dir, "graph-canvas-d2", "[data-testid=graph-canvas-host]");
        await GotoAsync(page, "/graph/cross-project");
        await page.Locator("[data-testid=graph-apply]").ClickAsync();
        await page.Locator("[data-testid=graph-canvas]").WaitForAsync();
        await SettleAsync(page, 1500);
        await ShotElementAsync(page, dir, "graph-cross-canvas", "[data-testid=graph-canvas-host]");
        await GotoAsync(page, "/graph/architecture?project=payments-gateway");
        await page.Locator("[data-testid=graph-apply]").ClickAsync();
        await page.Locator("[data-testid=graph-canvas]").WaitForAsync();
        await SettleAsync(page, 1500);
        await ShotElementAsync(page, dir, "graph-arch-canvas", "[data-testid=graph-canvas-host]");

    }

    private async Task DevelopersAsync(IPage page, string dir)
    {
        // Developers: the MCP tool directory (the setup card names the local data path, so it is not cropped).
        await GotoAsync(page, "/developers");
        await SettleAsync(page);
        await ShotPageAsync(page, dir, "developers");
        await ShotElementAsync(page, dir, "mcp-tools", "[data-testid=tool-directory]", maxHeight: 360);

    }

    private async Task ModelsAsync(IPage page, string dir)
    {
        // Local AI models: the curated catalog (the status card shows this machine's GPU, so it is not cropped).
        await GotoAsync(page, "/admin/ai-models");
        await page.Locator("[data-testid=ai-catalog-entry]").First.WaitForAsync();
        await SettleAsync(page);
        await ShotElementAsync(page, dir, "ai-model-card", "[data-testid=ai-catalog-entry]");
        await ShotUnionAsync(page, dir, "ai-model-cards", "[data-testid=ai-catalog-entry]", 2);

    }

    private async Task ChatAsync(IPage page, string dir)
    {
        // AI chat: one question in "My projects" mode, answered with citations of the retrieved passages.
        await GotoAsync(page, "/chat");
        await SettleAsync(page);
        var projects = page.GetByTestId("chat-toggle-projects");
        if (await projects.CountAsync() > 0 && await projects.GetAttributeAsync("aria-pressed") == "false") await projects.ClickAsync();
        await page.GetByTestId("chat-input").FillAsync(DemoQuestion);
        await page.GetByTestId("chat-send").ClickAsync();
        await page.Locator("[data-testid=chat-answer][data-status=complete]").Last.WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page, 800);
        await ShotPageAsync(page, dir, "chat");
        await ShotElementAsync(page, dir, "chat-answer", "[data-testid=chat-answer]");
        await ShotElementAsync(page, dir, "chat-conversation", "[data-testid=chat-conversation]");
    }

    private async Task CaptureArabicAsync(IPage page, string dir)
    {
        await GotoAsync(page, "/");
        await page.Locator("[data-testid=kpis]").WaitForAsync();
        await SettleAsync(page);
        await ShotPageAsync(page, dir, "dashboard-ar");
        await ShotElementAsync(page, dir, "dashboard-ar-hero", "[data-testid=hero-search]");
        await ShotElementAsync(page, dir, "dashboard-ar-kpis", "[data-testid=kpis]");
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Records element boxes (CSS pixels of the viewport) for compositions that magnify regions of a page shot.</summary>
    private async Task RecordBoxesAsync(IPage page, string shot, Dictionary<string, string> selectors)
    {
        var boxes = new Dictionary<string, double[]>();
        foreach (var (name, selector) in selectors)
        {
            var box = await page.Locator(selector).First.BoundingBoxAsync();
            if (box is not null) boxes[name] = [Math.Round(box.X, 1), Math.Round(box.Y, 1), Math.Round(box.Width, 1), Math.Round(box.Height, 1)];
        }
        manifest[shot + ":boxes"] = boxes;
    }

    /// <summary>A screenshot of the union of the first <paramref name="count"/> elements matching the selector.</summary>
    private async Task ShotUnionAsync(IPage page, string dir, string name, string selector, int count)
    {
        var elements = page.Locator(selector);
        await elements.First.ScrollIntoViewIfNeededAsync();
        var boxes = new List<LocatorBoundingBoxResult>();
        for (var i = 0; i < Math.Min(count, await elements.CountAsync()); i++)
            if (await elements.Nth(i).BoundingBoxAsync() is { } b) boxes.Add(b);
        var x = boxes.Min(b => b.X);
        var y = boxes.Min(b => b.Y);
        var width = boxes.Max(b => b.X + b.Width) - x;
        var height = boxes.Max(b => b.Y + b.Height) - y;
        await page.ScreenshotAsync(new PageScreenshotOptions
        {
            Path = Path.Combine(dir, name + ".png"), Animations = ScreenshotAnimations.Disabled,
            Clip = new Clip { X = x, Y = y, Width = width, Height = height },
        });
        manifest[name] = new { width, height };
    }

    private static async Task GotoAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await page.Locator("#ci-interactive[data-interactive='true']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached });
    }

    /// <summary>Waits for fonts, images and the end of transitions; hides the caret and scrollbars.</summary>
    private static async Task SettleAsync(IPage page, int delay = 400)
    {
        await page.AddStyleTagAsync(new() { Content = "* { caret-color: transparent !important; } ::-webkit-scrollbar { display: none; } html { scrollbar-width: none; } [data-testid=resource-indicator] { visibility: hidden !important; }" });
        await page.EvaluateAsync("() => document.fonts.ready");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.WaitForTimeoutAsync(delay);
    }

    private async Task ShotPageAsync(IPage page, string dir, string name, bool fullPage = false)
    {
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(dir, name + ".png"), FullPage = fullPage, Animations = ScreenshotAnimations.Disabled });
        var size = await page.EvaluateAsync<double[]>(fullPage
            ? "() => [document.documentElement.scrollWidth, document.documentElement.scrollHeight]"
            : "() => [window.innerWidth, window.innerHeight]");
        manifest[name] = new { width = size[0], height = size[1] };
    }

    private async Task ShotElementAsync(IPage page, string dir, string name, string selector, double? maxHeight = null)
    {
        var element = page.Locator(selector).First;
        await element.ScrollIntoViewIfNeededAsync();
        var box = await element.BoundingBoxAsync() ?? throw new InvalidOperationException($"{selector} is not visible");
        var height = Math.Min(box.Height, maxHeight ?? double.MaxValue);
        if (height < box.Height || box.Height > 900)
        {
            // Tall elements: one full-page screenshot clipped in page coordinates (an element screenshot of something taller
            // than the viewport is stitched while scrolling and picks up the sticky top bar).
            // At scroll position 0 the sticky top bar stays above the element in the full-page image.
            await page.EvaluateAsync("() => window.scrollTo(0, 0)");
            await page.WaitForTimeoutAsync(200);
            box = await element.BoundingBoxAsync() ?? box;
            var scroll = await page.EvaluateAsync<double[]>("() => [window.scrollX, window.scrollY]");
            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(dir, name + ".png"), Animations = ScreenshotAnimations.Disabled, FullPage = true,
                Clip = new Clip { X = (float)(box.X + scroll[0]), Y = (float)(box.Y + scroll[1]), Width = box.Width, Height = (float)height },
            });
        }
        else
        {
            await element.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(dir, name + ".png"), Animations = ScreenshotAnimations.Disabled });
        }
        manifest[name] = new { width = box.Width, height };
    }
}
