namespace ContextIndex.Showcase;

/// <summary>
/// Renders every composition (templates/*.html, files starting with "_" are shared parts) in the light and the dark theme with
/// Chromium at device scale factor 2 and writes optimized PNGs to the output directory as &lt;name&gt;-&lt;theme&gt;.png.
/// The templates are served from a virtual origin (no web server, no file:// restrictions): /templates, /captures (the screenshots),
/// /fonts (the product's self-hosted fonts) and /brand (docs/brand).
/// </summary>
public sealed class Composer(ShowcaseOptions options, Action<string> log)
{
    public const string Origin = "http://showcase.local";

    public async Task RunAsync()
    {
        if (!File.Exists(Path.Combine(options.CapturesDirectory, "manifest.json")))
            throw new InvalidOperationException($"No captures in {options.CapturesDirectory}: run without --compose-only first.");
        Directory.CreateDirectory(options.OutputDirectory);
        var roots = new Dictionary<string, string>
        {
            ["templates"] = Path.Combine(options.ToolDirectory, "templates"),
            ["captures"] = options.CapturesDirectory,
            ["fonts"] = Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web", "wwwroot", "fonts"),
            ["brand"] = Path.Combine(options.RepositoryRoot, "docs", "brand"),
        };

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1600, Height = 1400 },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        await ServeAsync(context, roots);

        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type is "error" or "warning") log($"  console: {message.Text}"); };
        page.PageError += (_, error) => log($"  page error: {error}");

        var templates = Directory.EnumerateFiles(roots["templates"], "*.html")
            .Where(f => !Path.GetFileName(f).StartsWith('_'))
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => options.Only is null || options.Only.Split(',').Contains(n))
            .Order(StringComparer.Ordinal)
            .ToList();
        foreach (var name in templates)
        {
            foreach (var theme in Capture.Themes)
            {
                await page.GotoAsync($"{Origin}/templates/{name}.html?theme={theme}");
                await page.WaitForSelectorAsync("body[data-ready=true]", new() { Timeout = 30_000 });
                var png = await page.Locator("#stage").ScreenshotAsync(new LocatorScreenshotOptions
                {
                    OmitBackground = true, Animations = ScreenshotAnimations.Disabled, Type = ScreenshotType.Png,
                });
                var target = Path.Combine(options.OutputDirectory, $"{name}-{theme}.png");
                var optimized = PngOptimizer.Optimize(png);
                await File.WriteAllBytesAsync(target, optimized);
                log($"  {Path.GetRelativePath(options.RepositoryRoot, target)}: {optimized.Length / 1024} KB (raw {png.Length / 1024} KB)");
            }
        }
    }

    /// <summary>
    /// Serves the templates from the virtual origin <see cref="Origin"/>: <c>/&lt;root&gt;/&lt;path&gt;</c> maps to a file below the directory of
    /// that root (no web server, no file:// restrictions). Anything else, or a path leaving its root, is a 404.
    /// </summary>
    public static Task ServeAsync(IBrowserContext context, IReadOnlyDictionary<string, string> roots) =>
        context.RouteAsync(Origin + "/**", async route =>
        {
            var path = Uri.UnescapeDataString(new Uri(route.Request.Url).AbsolutePath).TrimStart('/');
            var slash = path.IndexOf('/');
            if (slash < 0 || !roots.TryGetValue(path[..slash], out var root)) { await route.FulfillAsync(new() { Status = 404 }); return; }
            var file = Path.GetFullPath(Path.Combine(root, path[(slash + 1)..]));
            if (!file.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                await route.FulfillAsync(new() { Status = 404 });
                return;
            }
            await route.FulfillAsync(new() { Status = 200, Path = file, ContentType = ContentType(file) });
        });

    private static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".json" => "application/json",
        ".png" => "image/png",
        ".svg" => "image/svg+xml",
        ".woff2" => "font/woff2",
        _ => "application/octet-stream",
    };
}
