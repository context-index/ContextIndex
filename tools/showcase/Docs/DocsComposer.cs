// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Turns the raw documentation captures (<see cref="DocsShots"/>) into the published images: renders <c>templates/docs/shot.html</c>
/// for every capture (page view, detail view, numbered highlights; see the template) with Chromium at device scale factor 2, encodes
/// the full-colour result as WebP and writes it to <c>&lt;screenshots&gt;/img/docs/&lt;name&gt;.&lt;lang&gt;.&lt;theme&gt;.webp</c>, the
/// checkout of the screenshot branch <c>docs-screenshots</c> (default <c>docs-site/screenshots</c>; the images are not in main). The site's
/// metadata, <c>docs-site/src/data/screenshots.json</c>, gets the CSS size of every image and its numbered marks (region names in
/// numbering order), which the site's &lt;Screenshot&gt; component checks against the numbers of the page. Images of screenshots that
/// are no longer captured are removed.
/// <para>
/// Only the languages of the run are touched (<c>--langs</c>, else the languages of the captures): the images and the metadata of the
/// other languages stay as they are. Several generator processes (one per language, each with its own work folder) can compose at the
/// same time: each writes its own images, and the metadata file is merged under a lock file.
/// </para>
/// </summary>
public sealed class DocsComposer(ShowcaseOptions options, string captureDirectory, Action<string> log)
{
    public async Task RunAsync()
    {
        var manifest = DocsShots.Load(captureDirectory);
        if (manifest.Count == 0) throw new InvalidOperationException($"No documentation captures in {captureDirectory}: run without --compose-only first.");
        var imageRoot = Path.Combine(options.ScreenshotsDirectory, "img", "docs");
        if (!options.CheckMarkers && !File.Exists(Path.Combine(options.ScreenshotsDirectory, ".git")) && !Directory.Exists(Path.Combine(options.ScreenshotsDirectory, ".git")))
            log($"  warning: {options.ScreenshotsDirectory} is not a checkout of the screenshot branch (docs-site/scripts/fetch-screenshots.mjs --worktree); the images cannot be committed from there");
        var languages = (options.Languages ?? manifest.Select(p => p.Value!["language"]!.GetValue<string>()).Distinct().ToList())
            .ToHashSet(StringComparer.Ordinal);
        log($"  languages: {string.Join(", ", languages.Order(StringComparer.Ordinal))}");
        var dataFile = Path.Combine(options.SiteDirectory, "src", "data", "screenshots.json");
        var only = options.Only?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Selected(string name) => only is null || only.Any(o => DocsShots.MatchesSelection(name, o));
        var partial = only is not null || options.Themes is not null;

        var roots = new Dictionary<string, string>
        {
            ["templates"] = Path.Combine(options.ToolDirectory, "templates"),
            ["captures"] = captureDirectory,
            ["fonts"] = Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web", "wwwroot", "fonts"),
            ["brand"] = Path.Combine(options.RepositoryRoot, "docs", "brand"),
        };
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(Capture.LaunchOptions());
        await Capture.ReportRendererAsync(browser, log);
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1200, Height = 1000 },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        await Composer.ServeAsync(context, roots);
        // docs.js reads only the entry of its own key: served alone instead of the whole manifest (about 40 MB, fetched and parsed
        // once per composed image). Registered after ServeAsync, so it wins (Playwright runs the last matching route first).
        string? composing = null;
        await context.RouteAsync($"{Composer.Origin}/captures/manifest.json", route => route.FulfillAsync(new()
        {
            Status = 200, ContentType = "application/json", Headers = new Dictionary<string, string> { ["Cache-Control"] = "no-store" },
            Body =new JsonObject { [composing!] = manifest[composing!]?.DeepClone() }.ToJsonString(),
        }));
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type is "error" or "warning") log($"  console: {message.Text}"); };
        page.PageError += (_, error) => log($"  page error: {error}");

        var data = new JsonObject();
        var comparisons = new SortedDictionary<string, Comparison>(StringComparer.Ordinal);
        long bytes = 0;
        var failures = new List<string>();
        var rejected = new List<(string Name, string Language, string Theme)>();
        var checkedImages = 0;
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        log($"Composing {manifest.Count} documentation screenshots");
        foreach (var (key, node) in manifest.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var shot = node!.AsObject();
            var name = shot["name"]!.GetValue<string>();
            var language = shot["language"]!.GetValue<string>();
            var theme = shot["theme"]!.GetValue<string>();
            if (!languages.Contains(language)) continue;
            var relative = $"img/docs/{Path.ChangeExtension(shot["file"]!.GetValue<string>(), "." + options.DocsFormat)}";
            var file = Path.Combine(options.ScreenshotsDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            written.Add(Path.GetFullPath(file));

            if (!Selected(name)) continue;
            if (options.Themes is { } themes && !themes.Contains(theme)) continue;
            // A manifest entry outlives its capture (a run that did not reach the capture, a capture removed after its commit):
            // composed anyway, the window shows a broken image under the old marks. Such an image is never written.
            if (!File.Exists(Path.Combine(captureDirectory, shot["file"]!.GetValue<string>().Replace('/', Path.DirectorySeparatorChar))))
            {
                failures.Add($"{relative}: its capture is missing (not taken in this run)");
                rejected.Add((name, language, theme));
                log($"    FAILED compose {relative}: its capture is missing (not taken in this run)");
                continue;
            }
            var size =Math.Max(1000, (int)Math.Ceiling(shot["height"]!.GetValue<double>()) + 200);
            await page.SetViewportSizeAsync(1200, Math.Min(size, 6000));
            var insets = options.DocsInsets?.Any(o => name.StartsWith(o, StringComparison.Ordinal)) == true ? "&insets=1" : "";
            composing = key;
            // On a busy machine an image can take longer than the wait: loaded once more, then it fails alone.
            var loaded = false;
            for (var attempt = 1; attempt <= 2 && !loaded; attempt++)
                try
                {
                    await page.GotoAsync($"{Composer.Origin}/templates/docs/shot.html?key={Uri.EscapeDataString(key)}&style={options.DocsStyle}{insets}");
                    await page.WaitForFunctionAsync("() => document.body.dataset.ready === 'true' || document.body.dataset.error", null,
                        new() { Timeout = 60_000 });
                    loaded = true;
                }
                catch (TimeoutException) { }
            if (!loaded)
            {
                failures.Add($"{relative}: the composition page did not finish");
                rejected.Add((name, language, theme));
                log($"    FAILED compose {relative}: the composition page did not finish");
                continue;
            }
            if (await page.Locator("body").GetAttributeAsync("data-error") is { } error)
            {
                failures.Add(error);
                rejected.Add((name, language, theme));
                log($"    FAILED compose {relative}: {error}");
                continue;
            }
            // The marker rules (templates/docs/markers.js): near its element or level with its row in the gutter, inside the image,
            // over no text and no other marker. A failing image is never written.
            var check = JsonSerializer.Deserialize<MarkerCheck>(
                await page.EvaluateAsync<string>("() => JSON.stringify(window.validateDocumentationMarkers())"), CheckJson)!;
            checkedImages++;
            if (check.Problems.Length > 0)
            {
                failures.AddRange(check.Problems);
                rejected.Add((name, language, theme));
                log($"    FAILED compose {relative}: {string.Join(' ', check.Problems)}");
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
            if (options.CompareWith is { } compareRoot)
                comparisons[relative] = await CompareAsync(page, optimized, Path.Combine(compareRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            await File.WriteAllBytesAsync(file, optimized);
            bytes += optimized.Length;
            var width = double.Parse((await page.Locator("body").GetAttributeAsync("data-width"))!, System.Globalization.CultureInfo.InvariantCulture);
            var height = double.Parse((await page.Locator("body").GetAttributeAsync("data-height"))!, System.Globalization.CultureInfo.InvariantCulture);
            var entry = new JsonObject
            {
                ["src"] = relative,
                ["width"] = width,
                ["height"] = height,
                ["kind"] = shot["kind"]!.GetValue<string>(),
                ["marks"] = shot["marks"]!.DeepClone(),
            };
            log($"  {relative}: {width:0} x {height:0}, {optimized.Length / 1024} KB, {check.Count} markers checked");
            var byName = data[name] as JsonObject ?? new JsonObject();
            data[name] = byName;
            var byLanguage = byName[language] as JsonObject ?? new JsonObject();
            byName[language] = byLanguage;
            byLanguage[theme] = entry;
        }

        if (options.CompareWith is not null)
        {
            // A run that composed no image has not created the folder yet.
            Directory.CreateDirectory(options.ScreenshotsDirectory);
            await File.WriteAllTextAsync(Path.Combine(options.ScreenshotsDirectory, "compare.json"),
                JsonSerializer.Serialize(comparisons, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }) + "\n");
        }

        if (options.CheckMarkers)
        {
            // Check only: nothing is written; every failing image and marker is listed.
            if (failures.Count > 0)
                throw new InvalidOperationException($"Marker check: {failures.Count} problem(s) in {checkedImages} images:\n  " + string.Join("\n  ", failures));
            log($"Marker check: all {checkedImages} images pass");
            return;
        }

        // Images of screenshots that are no longer captured, in the languages of this run (<name>.<lang>.<theme>.<ext>).
        if (!partial && Directory.Exists(imageRoot))
            foreach (var stale in Directory.EnumerateFiles(imageRoot, "*.*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                         .Where(f => Path.GetFileName(f).Split('.') is { Length: >= 4 } parts && languages.Contains(parts[^3]))
                         .Where(f => !written.Contains(Path.GetFullPath(f))))
            {
                log($"  removing {Path.GetRelativePath(options.ScreenshotsDirectory, stale)} (no longer captured)");
                File.Delete(stale);
            }

        // The metadata: this run's languages replaced, the others kept; merged under a lock (other processes may write theirs now).
        Directory.CreateDirectory(Path.GetDirectoryName(dataFile)!);
        await using (await LockAsync(dataFile + ".lock"))
        {
            var current = File.Exists(dataFile) && JsonNode.Parse(await File.ReadAllTextAsync(dataFile)) is JsonObject read ? read : new JsonObject();
            var merged = new JsonObject();
            foreach (var name in current.Select(p => p.Key).Concat(data.Select(p => p.Key)).Distinct().Order(StringComparer.Ordinal).ToList())
            {
                var byLanguage = new JsonObject();
                var kept = current[name] as JsonObject;
                var fresh = data[name] as JsonObject;
                var keys = (kept?.Select(p => p.Key) ?? []).Concat(fresh?.Select(p => p.Key) ?? []).Distinct().Order(StringComparer.Ordinal).ToList();
                foreach (var language in keys)
                {
                    var source = languages.Contains(language) ? fresh?[language] : kept?[language];
                    if (partial)
                    {
                        // A selective capture manifest can omit other names, themes or languages entirely.
                        var combined = kept?[language]?.DeepClone() as JsonObject ?? new JsonObject();
                        if (fresh?[language] is JsonObject changed)
                            foreach (var (theme, entry) in changed) combined[theme] = entry?.DeepClone();
                        source = combined.Count > 0 ? combined : null;
                    }
                    // A screenshot that failed in this run keeps the entry of the image it already had.
                    foreach (var failed in rejected.Where(r => r.Name == name && r.Language == language))
                    {
                        if (kept?[language]?[failed.Theme] is not { } previous) continue;
                        var restored = source?.DeepClone() as JsonObject ?? new JsonObject();
                        restored[failed.Theme] = previous.DeepClone();
                        source = restored;
                    }
                    if (source is JsonObject themes)
                        byLanguage[language] = new JsonObject(themes.OrderBy(t => t.Key, StringComparer.Ordinal)
                            .Select(t => KeyValuePair.Create(t.Key, t.Value?.DeepClone())).ToList());
                }
                if (byLanguage.Count > 0) merged[name] = byLanguage;
            }
            await File.WriteAllTextAsync(dataFile, merged.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
        log($"Documentation screenshots: {bytes / 1024} KB written to {imageRoot}");
    }

    /// <summary>How a newly composed image differs from the previous one (tools/media keeps the previous file when nothing visible changed).</summary>
    public sealed record Comparison(bool Previous, bool SameSize, long Different, long Pixels);

    /// <summary>
    /// Compares a new image with the previous one in the browser (both decoded by Chromium, which reads WebP): the number of pixels whose
    /// colour differs by more than 10 of 255 in a channel (encoder and anti-aliasing noise stays below).
    /// </summary>
    private static async Task<Comparison> CompareAsync(IPage page, byte[] image, string previous)
    {
        if (!File.Exists(previous)) return new Comparison(false, false, 0, 0);
        var mime = previous.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/webp";
        var result = await page.EvaluateAsync<double[]>("""
            async ([a, b, mime]) => {
                const load = async data => { const i = new Image(); i.src = `data:${mime};base64,` + data; await i.decode(); return i; };
                const [x, y] = [await load(a), await load(b)];
                if (x.naturalWidth !== y.naturalWidth || x.naturalHeight !== y.naturalHeight) return [0, 0, x.naturalWidth * x.naturalHeight];
                const pixels = c => { const k = document.createElement('canvas'); k.width = c.naturalWidth; k.height = c.naturalHeight;
                    const g = k.getContext('2d'); g.drawImage(c, 0, 0); return g.getImageData(0, 0, k.width, k.height).data; };
                const [p, q] = [pixels(x), pixels(y)];
                let different = 0;
                for (let i = 0; i < p.length; i += 4)
                    if (Math.abs(p[i] - q[i]) > 10 || Math.abs(p[i + 1] - q[i + 1]) > 10 || Math.abs(p[i + 2] - q[i + 2]) > 10 || Math.abs(p[i + 3] - q[i + 3]) > 10) different++;
                return [1, different, p.length / 4];
            }
            """, new object[] { Convert.ToBase64String(image), Convert.ToBase64String(await File.ReadAllBytesAsync(previous)), mime });
        return new Comparison(true, result[0] > 0, (long)result[1], (long)result[2]);
    }

    /// <summary>A lock between generator processes: the file is held open exclusively (and deleted when closed).</summary>
    private static async Task<FileStream> LockAsync(string path)
    {
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(200);
            }
        }
    }

    private static readonly JsonSerializerOptions CheckJson = new(JsonSerializerDefaults.Web);

    /// <summary>Result of <c>window.validateDocumentationMarkers()</c> (templates/docs/docs.js).</summary>
    private sealed record MarkerCheck(int Count, string[] Problems);
}
