using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Showcase.Docs;

/// <summary>A language and theme the documentation screenshots are taken in.</summary>
public sealed record DocsVariant(string Language, string Theme)
{
    public static readonly IReadOnlyList<DocsVariant> All = [new("en", "light"), new("en", "dark"), new("ar", "light"), new("ar", "dark")];
    public override string ToString() => $"{Language}.{Theme}";
}

/// <summary>
/// Writes the documentation screenshots to the site: <c>website/static/img/docs/&lt;name&gt;.&lt;lang&gt;.&lt;theme&gt;.png</c> (palette PNG)
/// and their metadata to <c>website/src/data/screenshots.json</c> (CSS size and the boxes of named regions in CSS pixels of the image),
/// which the site's &lt;Screenshot&gt; component uses for theme switching and numbered callouts. Entries of earlier runs are kept, so
/// a partial run (<c>--docs-steps</c>) updates only its own screenshots.
/// </summary>
public sealed class DocsShots
{
    private readonly string imageRoot;
    private readonly string dataFile;
    private readonly JsonObject data;
    private readonly Action<string> log;
    private readonly string[] forbidden;

    public DocsShots(string siteDirectory, Action<string> log, IEnumerable<string> forbiddenTexts)
    {
        imageRoot = Path.Combine(siteDirectory, "static", "img", "docs");
        dataFile = Path.Combine(siteDirectory, "src", "data", "screenshots.json");
        this.log = log;
        forbidden = forbiddenTexts.Where(t => t.Length >= 4).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        data = File.Exists(dataFile) && JsonNode.Parse(File.ReadAllText(dataFile)) is JsonObject existing ? existing : new JsonObject();
    }

    public long BytesWritten { get; private set; }

    /// <summary>
    /// Screenshot of an element (with <paramref name="pad"/> CSS pixels of its surroundings), plus the boxes of named regions inside it.
    /// Region selectors are evaluated inside the element; a missing region is skipped with a log line.
    /// </summary>
    public async Task ElementAsync(IPage page, DocsVariant variant, string name, string selector, IReadOnlyDictionary<string, string>? regions = null,
        double pad = 0, double? maxHeight = null)
    {
        var element = page.Locator(selector).First;
        await element.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await AssertCleanAsync(element, name);
        await element.ScrollIntoViewIfNeededAsync();
        var viewport = await page.EvaluateAsync<double[]>("() => [window.innerWidth, window.innerHeight, document.documentElement.scrollWidth, document.documentElement.scrollHeight]");
        var box = await element.BoundingBoxAsync() ?? throw new InvalidOperationException($"{name}: {selector} has no box");
        var fullPage = box.Height + 2 * pad > viewport[1];
        if (fullPage)
        {
            // Taller than the viewport: measure at scroll position 0 and clip a full-page screenshot in page coordinates.
            await page.EvaluateAsync("() => window.scrollTo(0, 0)");
            await page.WaitForTimeoutAsync(150);
            box = await element.BoundingBoxAsync() ?? box;
        }
        var x = Math.Max(0, box.X - pad);
        var y = Math.Max(0, box.Y - pad);
        var width = Math.Min((fullPage ? viewport[2] : viewport[0]) - x, box.Width + (box.X - x) + pad);
        var height = Math.Min(fullPage ? viewport[3] - y : viewport[1] - y, box.Height + (box.Y - y) + pad);
        if (maxHeight is { } limit) height = Math.Min(height, limit);

        var boxes = new JsonObject();
        foreach (var (region, regionSelector) in regions ?? new Dictionary<string, string>())
        {
            var target = element.Locator(regionSelector).First;
            if (await target.CountAsync() == 0 || await target.BoundingBoxAsync() is not { } r)
            {
                log($"    {name} [{variant}]: region {region} ({regionSelector}) not found");
                continue;
            }
            boxes[region] = new JsonArray(Round(r.X - x), Round(r.Y - y), Round(r.Width), Round(r.Height));
        }

        var png = await page.ScreenshotAsync(new PageScreenshotOptions
        {
            FullPage = fullPage, Animations = ScreenshotAnimations.Disabled, Type = ScreenshotType.Png,
            Clip = new Clip { X = (float)x, Y = (float)y, Width = (float)width, Height = (float)height },
        });
        Save(variant, name, png, width, height, boxes);
    }

    /// <summary>Screenshot of the viewport (or the whole page) with named regions in page coordinates.</summary>
    public async Task PageAsync(IPage page, DocsVariant variant, string name, IReadOnlyDictionary<string, string>? regions = null, bool fullPage = false)
    {
        await AssertCleanAsync(page.Locator("body"), name);
        await page.EvaluateAsync("() => window.scrollTo(0, 0)");
        var size = await page.EvaluateAsync<double[]>(fullPage
            ? "() => [document.documentElement.scrollWidth, document.documentElement.scrollHeight]"
            : "() => [window.innerWidth, window.innerHeight]");
        var boxes = new JsonObject();
        foreach (var (region, selector) in regions ?? new Dictionary<string, string>())
            if (await page.Locator(selector).First.BoundingBoxAsync() is { } r)
                boxes[region] = new JsonArray(Round(r.X), Round(r.Y), Round(r.Width), Round(r.Height));
        var png = await page.ScreenshotAsync(new PageScreenshotOptions { FullPage = fullPage, Animations = ScreenshotAnimations.Disabled, Type = ScreenshotType.Png });
        Save(variant, name, png, size[0], size[1], boxes);
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dataFile)!);
        var sorted = new JsonObject();
        foreach (var key in data.Select(p => p.Key).Order(StringComparer.Ordinal)) sorted[key] = data[key]!.DeepClone();
        File.WriteAllText(dataFile, sorted.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private void Save(DocsVariant variant, string name, byte[] png, double width, double height, JsonObject boxes)
    {
        var relative = $"img/docs/{name}.{variant.Language}.{variant.Theme}.png";
        var file = Path.Combine(imageRoot, $"{name}.{variant.Language}.{variant.Theme}.png".Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var optimized = PngOptimizer.Optimize(png, dither: false);
        File.WriteAllBytes(file, optimized);
        BytesWritten += optimized.Length;

        var shot = data[name] as JsonObject ?? new JsonObject();
        data[name] = shot;
        var language = shot[variant.Language] as JsonObject ?? new JsonObject();
        shot[variant.Language] = language;
        language[variant.Theme] = new JsonObject
        {
            ["src"] = relative,
            ["width"] = Round(width),
            ["height"] = Round(height),
            ["boxes"] = boxes,
        };
        log($"    {relative}: {optimized.Length / 1024} KB");
    }

    /// <summary>Refuses screenshots that show the Windows user name, the user profile or the work folder (local paths).</summary>
    private async Task AssertCleanAsync(ILocator element, string name)
    {
        var text = await element.EvaluateAsync<string>(
            "e => e.innerText + '\\n' + [...e.querySelectorAll('input, textarea, select')].map(i => i.value).join('\\n')");
        foreach (var value in forbidden)
            if (text.Contains(value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Screenshot {name} would show '{value}' (a local path or the user name).");
    }

    private static double Round(double value) => Math.Round(value, 1);
}
