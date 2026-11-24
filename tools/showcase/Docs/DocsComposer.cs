using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Turns the raw documentation captures (<see cref="DocsShots"/>) into the published images: renders <c>templates/docs/shot.html</c>
/// for every capture (page view, detail view, numbered highlights; see the template) with Chromium at device scale factor 2, encodes
/// the full-colour result as WebP and writes it to <c>website/static/img/docs/&lt;name&gt;.&lt;lang&gt;.&lt;theme&gt;.webp</c>. The site's
/// metadata, <c>website/src/data/screenshots.json</c>, gets the CSS size of every image and its numbered marks (region names in
/// numbering order), which the site's &lt;Screenshot&gt; component checks against the numbers of the page. Images of screenshots that
/// are no longer captured are removed.
/// </summary>
public sealed class DocsComposer(ShowcaseOptions options, string captureDirectory, Action<string> log)
{
    public async Task RunAsync()
    {
        var manifest = DocsShots.Load(captureDirectory);
        if (manifest.Count == 0) throw new InvalidOperationException($"No documentation captures in {captureDirectory}: run without --compose-only first.");
        var imageRoot = Path.Combine(options.SiteDirectory, "static", "img", "docs");
        var dataFile = Path.Combine(options.SiteDirectory, "src", "data", "screenshots.json");
        var only = options.Only?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var existing = File.Exists(dataFile) && JsonNode.Parse(await File.ReadAllTextAsync(dataFile)) is JsonObject previous ? previous : new JsonObject();

        var roots = new Dictionary<string, string>
        {
            ["templates"] = Path.Combine(options.ToolDirectory, "templates"),
            ["captures"] = captureDirectory,
            ["fonts"] = Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web", "wwwroot", "fonts"),
            ["brand"] = Path.Combine(options.RepositoryRoot, "docs", "brand"),
        };
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1200, Height = 1000 },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        await Composer.ServeAsync(context, roots);
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type is "error" or "warning") log($"  console: {message.Text}"); };
        page.PageError += (_, error) => log($"  page error: {error}");

        var data = new JsonObject();
        long bytes = 0;
        var failures = new List<string>();
        var checkedImages = 0;
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        log($"Composing {manifest.Count} documentation screenshots");
        foreach (var (key, node) in manifest.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var shot = node!.AsObject();
            var name = shot["name"]!.GetValue<string>();
            var language = shot["language"]!.GetValue<string>();
            var theme = shot["theme"]!.GetValue<string>();
            var relative = $"img/docs/{Path.ChangeExtension(shot["file"]!.GetValue<string>(), "." + options.DocsFormat)}";
            var file = Path.Combine(options.SiteDirectory, "static", relative.Replace('/', Path.DirectorySeparatorChar));
            written.Add(Path.GetFullPath(file));

            if (options.CheckMarkers && only is not null && !only.Any(o => name.StartsWith(o, StringComparison.Ordinal))) continue;
            JsonObject entry;
            if (only is not null && !only.Any(o => name.StartsWith(o, StringComparison.Ordinal))
                && existing[name]?[language]?[theme] is JsonObject kept && File.Exists(file))
            {
                entry = (JsonObject)kept.DeepClone();
            }
            else
            {
                var size = Math.Max(1000, (int)Math.Ceiling(shot["height"]!.GetValue<double>()) + 200);
                await page.SetViewportSizeAsync(1200, Math.Min(size, 6000));
                var insets = options.DocsInsets?.Any(o => name.StartsWith(o, StringComparison.Ordinal)) == true ? "&insets=1" : "";
                await page.GotoAsync($"{Composer.Origin}/templates/docs/shot.html?key={Uri.EscapeDataString(key)}&style={options.DocsStyle}{insets}");
                await page.WaitForFunctionAsync("() => document.body.dataset.ready === 'true' || document.body.dataset.error", null,
                    new() { Timeout = 30_000 });
                if (await page.Locator("body").GetAttributeAsync("data-error") is { } error)
                {
                    if (!options.CheckMarkers) throw new InvalidOperationException(error);
                    failures.Add(error);
                    continue;
                }
                // The marker rules (templates/docs/markers.js): near its element or level with its row in the gutter, inside the image,
                // over no text and no other marker. A failing image is never written.
                var check = JsonSerializer.Deserialize<MarkerCheck>(
                    await page.EvaluateAsync<string>("() => JSON.stringify(window.validateDocumentationMarkers())"), CheckJson)!;
                checkedImages++;
                if (check.Problems.Length > 0)
                {
                    if (!options.CheckMarkers) throw new InvalidOperationException("Marker check failed:\n  " + string.Join("\n  ", check.Problems));
                    failures.AddRange(check.Problems);
                    log($"  {relative}: {check.Problems.Length} marker problem(s)");
                    continue;
                }
                if (options.CheckMarkers) continue;
                var png = await page.Locator("#stage").ScreenshotAsync(new LocatorScreenshotOptions
                {
                    OmitBackground = true, Animations = ScreenshotAnimations.Disabled, Type = ScreenshotType.Png,
                });
                // Full colour, encoded as WebP (quality 80) by the same Chromium: smooth backdrops and shadows stay smooth (a palette
                // PNG bands or blotches them). Quality 80 is about 40 % smaller than 92 with no visible difference in UI text, lines or
                // shadows at device scale factor 2; every screenshot is kept, details included.
                var optimized = options.DocsFormat == "png" ? png : Convert.FromBase64String(await page.EvaluateAsync<string>("""
                    async png => {
                        const image = new Image();
                        image.src = 'data:image/png;base64,' + png;
                        await image.decode();
                        const canvas = document.createElement('canvas');
                        canvas.width = image.naturalWidth;
                        canvas.height = image.naturalHeight;
                        canvas.getContext('2d').drawImage(image, 0, 0);
                        const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/webp', 0.80));
                        const bytes = new Uint8Array(await blob.arrayBuffer());
                        let text = '';
                        for (let i = 0; i < bytes.length; i += 0x8000) text += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
                        return btoa(text);
                    }
                    """, Convert.ToBase64String(png)));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllBytesAsync(file, optimized);
                bytes += optimized.Length;
                var width = double.Parse((await page.Locator("body").GetAttributeAsync("data-width"))!, System.Globalization.CultureInfo.InvariantCulture);
                var height = double.Parse((await page.Locator("body").GetAttributeAsync("data-height"))!, System.Globalization.CultureInfo.InvariantCulture);
                entry = new JsonObject
                {
                    ["src"] = relative,
                    ["width"] = width,
                    ["height"] = height,
                    ["kind"] = shot["kind"]!.GetValue<string>(),
                    ["marks"] = shot["marks"]!.DeepClone(),
                };
                log($"  {relative}: {width:0} x {height:0}, {optimized.Length / 1024} KB, {check.Count} markers checked");
            }
            var byName = data[name] as JsonObject ?? new JsonObject();
            data[name] = byName;
            var byLanguage = byName[language] as JsonObject ?? new JsonObject();
            byName[language] = byLanguage;
            byLanguage[theme] = entry;
        }

        if (options.CheckMarkers)
        {
            // Check only: nothing is written; every failing image and marker is listed.
            if (failures.Count > 0)
                throw new InvalidOperationException($"Marker check: {failures.Count} problem(s) in {checkedImages} images:\n  " + string.Join("\n  ", failures));
            log($"Marker check: all {checkedImages} images pass");
            return;
        }

        // Images of screenshots that are no longer captured.
        if (Directory.Exists(imageRoot))
            foreach (var stale in Directory.EnumerateFiles(imageRoot, "*.*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                         .Where(f => !written.Contains(Path.GetFullPath(f))))
            {
                log($"  removing {Path.GetRelativePath(options.SiteDirectory, stale)} (no longer captured)");
                File.Delete(stale);
            }

        Directory.CreateDirectory(Path.GetDirectoryName(dataFile)!);
        await File.WriteAllTextAsync(dataFile, data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        log($"Documentation screenshots: {bytes / 1024} KB written to {imageRoot}");
    }

    private static readonly JsonSerializerOptions CheckJson = new(JsonSerializerDefaults.Web);

    /// <summary>Result of <c>window.validateDocumentationMarkers()</c> (templates/docs/docs.js).</summary>
    private sealed record MarkerCheck(int Count, string[] Problems);
}
