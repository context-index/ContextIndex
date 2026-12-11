// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Media.Screenshots;

namespace ContextIndex.Showcase.Docs;

/// <summary>A language and theme the documentation screenshots are taken in.</summary>
public sealed record DocsVariant(string Language, string Theme)
{
    /// <summary>
    /// The UI languages of the documentation screenshots: the nine languages of the product and of the site (docs-site/docusaurus.config.ts),
    /// English first. Arabic is the only right-to-left one.
    /// </summary>
    public static readonly IReadOnlyList<string> Languages = ["en", "de", "fr", "es", "it", "pt", "tr", "el", "ar"];

    /// <summary>
    /// The themes of the documentation screenshots (owner decision 2026-12-04, <see cref="ScreenshotThemes"/>): every screenshot in the
    /// light theme (ContextIndex's own) and in the dark theme, the Dark Mode plugin's, taken with its documentation stand-in
    /// (<see cref="DocsDarkModePlugin"/>), except the screenshots of ContextIndex without a dark theme (<see cref="ScreenshotThemes.LightOnly"/>).
    /// </summary>
    public static readonly IReadOnlyList<string> Themes = ScreenshotThemes.All;

    /// <summary>Every theme a capture may have (<c>--themes</c> accepts these): the light theme and the Dark Mode plugin's dark theme.</summary>
    public static readonly IReadOnlyList<string> KnownThemes = ScreenshotThemes.All;

    private static IReadOnlyList<string> themes = KnownThemes;

    private static IReadOnlyList<string> languages = Languages;

    /// <summary>The variants of this run: every language (or the <c>--langs</c> of the run) in the light and the dark theme (or the <c>--themes</c> of the run).</summary>
    public static IReadOnlyList<DocsVariant> All => Of(languages, Themes);

    /// <summary>
    /// The variants of the screenshots that show ContextIndex without a dark theme (<see cref="ScreenshotThemes.LightOnly"/>): every language
    /// of the run in the light theme (none with <c>--themes dark</c>).
    /// </summary>
    public static IReadOnlyList<DocsVariant> WithoutDarkTheme => Of(languages, [ScreenshotThemes.Light]);

    /// <summary>Whether the run takes dark variants: the hosts then offer the Dark Mode stand-in to the dark variants' browsers.</summary>
    public static bool AnyDark => themes.Contains(ScreenshotThemes.Dark);

    /// <summary>Whether the screenshot <paramref name="name"/> is taken in this variant's theme (<see cref="ScreenshotThemes.Of"/>).</summary>
    public bool Takes(string name) => ScreenshotThemes.Of(name).Contains(Theme);

    /// <summary>The English light variant: the browser context of actions that type into or click English labels (sign-ins, set-ups).</summary>
    public static DocsVariant English { get; } = new("en", "light");

    /// <summary>Limits the run to some languages (<c>--langs de,fr</c>); the captures of the other languages are kept.</summary>
    public static void Limit(IReadOnlyCollection<string> selected)
    {
        var unknown = selected.Where(l => !Languages.Contains(l)).ToArray();
        if (unknown.Length > 0) throw new ArgumentException($"--langs: unknown language(s) {string.Join(", ", unknown)}; known: {string.Join(", ", Languages)}.");
        languages = Languages.Where(selected.Contains).ToArray();
    }

    /// <summary>Limits the run to some themes (<c>--themes light</c>: the light variants only, as before the dark screenshots; <c>--themes dark</c>:
    /// the dark variants only); the captures of the other theme are kept.</summary>
    public static void LimitThemes(IReadOnlyCollection<string> selected)
    {
        var unknown = selected.Where(t => !KnownThemes.Contains(t)).ToArray();
        if (unknown.Length > 0) throw new ArgumentException($"--themes: unknown theme(s) {string.Join(", ", unknown)}; known: {string.Join(", ", KnownThemes)}.");
        themes = KnownThemes.Where(selected.Contains).ToArray();
    }

    private static DocsVariant[] Of(IEnumerable<string> languages, IEnumerable<string> wanted) =>
        languages.SelectMany(l => wanted.Where(themes.Contains).Select(t => new DocsVariant(l, t))).ToArray();

    /// <summary>Right-to-left (Arabic): the page has <c>dir="rtl"</c>, the composition mirrors the markers.</summary>
    public bool RightToLeft => Language == "ar";

    /// <summary>The browser locale of the variant's contexts (number and date formats of the client, <c>navigator.language</c>).</summary>
    public string Locale => Language switch { "en" => "en-US", "pt" => "pt-PT", _ => Language };

    public override string ToString() => $"{Language}.{Theme}";

    /// <summary>
    /// Prepares a browser context of this variant on the host at <paramref name="baseUrl"/>: the UI language (culture cookie), the theme
    /// the variant chose in this browser (<c>ci-theme</c>, before the first page, as js/theme-init.js reads it; the dark choice moves to the
    /// Dark Mode plugin's theme, which the host offers this browser) and the cookie by which the host tells the variant's theme
    /// (<see cref="DocsDarkModePlugin.VariantCookie"/>).
    /// </summary>
    public async Task PrepareAsync(IBrowserContext context, string baseUrl)
    {
        await context.AddCookiesAsync(
        [
            new Microsoft.Playwright.Cookie { Name = ".AspNetCore.Culture", Value = $"c={Language}|uic={Language}", Url = baseUrl },
            new Microsoft.Playwright.Cookie { Name = DocsDarkModePlugin.VariantCookie, Value = Theme, Url = baseUrl },
        ]);
        await context.AddInitScriptAsync($"try {{ localStorage.setItem('ci-theme', '{Theme}'); }} catch (e) {{}}");
    }
}

/// <summary>
/// The raw captures of the documentation screenshots. Each capture is written to <c>&lt;work&gt;/docs-captures/&lt;name&gt;.&lt;lang&gt;.&lt;theme&gt;.png</c>
/// and described in <c>docs-captures/manifest.json</c>: its kind (page or detail view), CSS size, the boxes of its named regions, the
/// numbered marks (regions in numbering order), and the boxes of every text run and control in it, which the composition uses to keep
/// highlights and number badges off the text. <see cref="DocsComposer"/> turns the captures into the published images.
/// Entries of earlier runs are kept, so a partial run (<c>--docs-steps</c>) updates only its own captures.
/// </summary>
public sealed class DocsShots
{
    /// <summary>Viewport of every documentation capture: a desktop window. Narrower than the README captures, so panels stay readable
    /// in the documentation's text column.</summary>
    public const int ViewportWidth = 1200;
    public const int ViewportHeight = 900;

    private readonly string directory;
    private readonly JsonObject manifest;
    private readonly Action<string> log;
    private readonly string[] forbidden;
    private readonly ShownPaths paths;
    private readonly List<string> problems = [];
    private readonly string[]? only;

    /// <summary>
    /// The screenshot names (prefixes) of <c>--only</c>: the capture calls of other screenshots return without capturing (their entries
    /// stay as they are), so a run of one step re-captures only the screenshots asked for. Null: every screenshot.
    /// </summary>
    public string[]? Only { get => only; init => only = value; }

    /// <summary>Whether this run captures the screenshot <paramref name="name"/> (<see cref="Only"/>).</summary>
    public bool Wanted(string name) => only is null || only.Any(o => MatchesSelection(name, o));

    internal static bool MatchesSelection(string name, string selection) =>
        selection.StartsWith('=') ? name == selection[1..] : name.StartsWith(selection, StringComparison.Ordinal);

    /// <summary>
    /// The capture methods the registry (<paramref name="registryFile"/>, <c>capture.method</c>) records for the selected screenshots of
    /// <paramref name="step"/>. Null: every method (no <c>--only</c>, no registry, a selection that matches no registered screenshot, such
    /// as a new one, or a screenshot without a recorded method).
    /// </summary>
    public HashSet<string>? SelectedMethods(string registryFile, string step)
    {
        if (only is null || !File.Exists(registryFile)) return null;
        var registered = JsonNode.Parse(File.ReadAllText(registryFile))?["shots"]?.AsArray() ?? [];
        var methods = new HashSet<string>(StringComparer.Ordinal);
        foreach (var selection in only)
        {
            var matched = registered.Where(s => MatchesSelection(s?["id"]?.GetValue<string>() ?? "", selection)).ToList();
            if (matched.Count == 0) return null;
            foreach (var shot in matched.Where(s => s?["step"]?.GetValue<string>() == step))
            {
                if (shot?["capture"]?["method"]?.GetValue<string>() is not { Length: > 0 } method) return null;
                methods.Add(method);
            }
        }
        return methods;
    }

    /// <summary>
    /// Captures refused because a marked region is not on the picture (missing, hidden, zero-size, scrolled out of view or outside the
    /// crop) or a table in the crop overflows its box sideways. The scenario fails with this list after saving the manifest.
    /// </summary>
    public IReadOnlyList<string> Problems => problems;

    /// <param name="paths">The local paths every capture replaces before it is taken.</param>
    /// <param name="forbiddenTexts">Texts a capture must not show after that (the user name, the user profile, the work folder).</param>
    public DocsShots(string captureDirectory, Action<string> log, ShownPaths paths, IEnumerable<string> forbiddenTexts)
    {
        directory = captureDirectory;
        this.log = log;
        this.paths = paths;
        forbidden = forbiddenTexts.Where(t => t.Length >= 4).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        manifest = Load(captureDirectory);
    }

    /// <summary>The local paths and run-specific texts every capture replaces (<see cref="ShownPaths.ShowAs"/>).</summary>
    public ShownPaths Paths => paths;

    /// <summary>
    /// A window wide enough that <paramref name="last"/> stays on the row of <paramref name="first"/>, as it does in English: a longer
    /// translation wraps a toolbar or a summary line onto a row of its own, which leaves no free place for a number beside the controls
    /// around it. Widens the window in steps of 40 px (at most 2000 px, like the widening for tables; the composition scales the image
    /// down); a row that does not wrap leaves the window as it is. Returns the original size, for <see cref="RestoreWindowAsync"/>.
    /// </summary>
    public async Task<PageViewportSizeResult?> FitRowAsync(IPage page, string first, string last, string name)
    {
        var original = page.ViewportSize;
        if (original is null || await page.Locator(first).CountAsync() == 0 || await page.Locator(last).CountAsync() == 0) return original;
        async Task<bool> WrappedAsync()
        {
            var a = await MeasureAsync(page.Locator(first).First);
            var b = await MeasureAsync(page.Locator(last).First);
            return b.Y >= a.Bottom - 2;
        }
        var width = original.Width;
        while (await WrappedAsync() && width < 2000)
        {
            width = Math.Min(2000, width + 40);
            await page.SetViewportSizeAsync(width, original.Height);
            await page.WaitForTimeoutAsync(250);
        }
        if (width != original.Width) log($"    {name}: window widened to {width} px to keep a row on one line");
        return original;
    }

    /// <summary>Restores the window size of <see cref="FitRowAsync"/>.</summary>
    public static async Task RestoreWindowAsync(IPage page, PageViewportSizeResult? original)
    {
        if (original is not null && (page.ViewportSize?.Width != original.Width || page.ViewportSize?.Height != original.Height))
            await page.SetViewportSizeAsync(original.Width, original.Height);
    }

    public static string ManifestPath(string captureDirectory) => Path.Combine(captureDirectory, "manifest.json");

    public static JsonObject Load(string captureDirectory) =>
        File.Exists(ManifestPath(captureDirectory)) && JsonNode.Parse(File.ReadAllText(ManifestPath(captureDirectory))) is JsonObject existing
            ? existing
            : new JsonObject();

    /// <summary>
    /// Detail view: one component, floated on the backdrop. The element is always cropped exactly, so nothing of its neighbours shows.
    /// <paramref name="pad"/> 0: the element is its own frame (a card, a dialog: its border and corner radius). A positive value: a part
    /// of a larger surface (a section of the setup card); the composition puts it on a panel of that surface's colour with this much
    /// padding. <paramref name="focus"/>: only the part of a tall element around the marked regions is kept, cut edges fade out.
    /// </summary>
    public async Task DetailAsync(IPage page, DocsVariant variant, string name, string selector, Regions? regions = null, string[]? marks = null,
        double pad = 0, bool focus = false)
    {
        if (!Wanted(name) || !variant.Takes(name)) return;
        var element = page.Locator(selector).First;
        await element.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        // A table in the element wider than its box: a wider window for this capture only (restored afterwards).
        var size = page.ViewportSize;
        var widened = size is not null && await WidenForTablesAsync(page, element, size.Height, name) != size.Width;
        try
        {
            await DetailCoreAsync(page, variant, name, element, regions, marks, pad, focus);
        }
        finally
        {
            await RemoveWideContentAsync(page);
            if (widened) await page.SetViewportSizeAsync(size!.Width, size.Height);
        }
    }

    private async Task DetailCoreAsync(IPage page, DocsVariant variant, string name, ILocator element, Regions? regions, string[]? marks,
        double pad, bool focus)
    {
        await paths.ApplyAsync(page);
        await AssertCleanAsync(element, name);
        await element.ScrollIntoViewIfNeededAsync();
        var viewport = await page.EvaluateAsync<double[]>("() => [window.innerWidth, window.innerHeight, document.documentElement.scrollWidth, document.documentElement.scrollHeight]");
        var box = await MeasureAsync(element);
        var fullPage = box.Height > viewport[1];
        if (!fullPage && (box.Y < -0.5 || box.Bottom > viewport[1] + 0.5))
        {
            // Not wholly in the window after scrolling it into view (a longer translation makes the element taller than the room below
            // the page header): its top at the window's top; a full-page clip when it still does not fit.
            await element.EvaluateAsync("e => e.scrollIntoView({ block: 'start', inline: 'nearest' })");
            await page.WaitForTimeoutAsync(150);
            box = await MeasureAsync(element);
            fullPage = box.Y < -0.5 || box.Bottom > viewport[1] + 0.5;
        }
        if (fullPage)
        {
            // Taller than the viewport: measure at scroll position 0 and clip a full-page screenshot in page coordinates.
            await page.EvaluateAsync("() => window.scrollTo(0, 0)");
            await page.WaitForTimeoutAsync(150);
            box = await MeasureAsync(element);
        }
        double top = box.Y, bottom = box.Bottom;
        var border4 = await element.EvaluateAsync<double[]>(
            "e => { const s = getComputedStyle(e); return [s.borderTopWidth, s.borderRightWidth, s.borderBottomWidth, s.borderLeftWidth].map(parseFloat); }");
        if (focus)
        {
            // From a little above the first marked region to a little below the last one.
            var marked = new List<Crop>();
            foreach (var (region, regionSelector) in regions ?? [])
            {
                var union = IsUnion(regionSelector, out var selector);
                if (!(marks ?? [region]).Contains(region) || await element.Locator(selector).CountAsync() == 0) continue;
                // A region is its first match; a union all of them.
                foreach (var part in union ? await element.Locator(selector).AllAsync() : [element.Locator(selector).First])
                    marked.Add(await MeasureAsync(part));
            }
            if (marked.Count > 0)
            {
                top = Math.Max(box.Y, marked.Min(m => m.Y) - FocusMargin);
                bottom = Math.Min(box.Bottom, marked.Max(m => m.Bottom) + FocusMargin);
            }
        }
        if (pad > 0 && border4.Any(b => b <= 0))
        {
            // A part of a larger surface with a rule on some sides (a line above a panel): inside the composed panel it would read as
            // a second frame. A border on all four sides is the element's own frame and stays.
            var border = border4;
            // Whole pixels, one more than the line itself: a clip on a fractional edge would keep half of it at 2x.
            double Inner(double edge, double line, int direction) => line > 0 ? (direction > 0 ? Math.Ceiling(edge + line) + 1 : Math.Floor(edge - line) - 1) : edge;
            var left = Inner(box.X, border[3], 1);
            var upper = Inner(box.Y, border[0], 1);
            var right = Inner(box.Right, border[1], -1);
            var lower = Inner(box.Bottom, border[2], -1);
            box = new Crop(left, upper, right - left, lower - upper);
            top = Math.Max(top, box.Y);
            bottom = Math.Min(bottom, box.Bottom);
        }
        var x = Math.Max(0, box.X);
        var width = Math.Min((fullPage ? viewport[2] : viewport[0]) - x, box.Right - x);
        var height = Math.Min((fullPage ? viewport[3] : viewport[1]) - top, bottom - top);
        var radius = await element.EvaluateAsync<double>("e => parseFloat(getComputedStyle(e).borderTopLeftRadius) || 0");
        // The colour of the surface the element sits on (the first ancestor with a background).
        var surface = await element.EvaluateAsync<string>("""
            e => {
                for (let p = e.parentElement; p; p = p.parentElement) {
                    const c = getComputedStyle(p).backgroundColor;
                    if (c && c !== 'transparent' && !/rgba\(.*,\s*0\)$/.test(c)) return c;
                }
                return getComputedStyle(document.body).backgroundColor;
            }
            """);
        await SaveAsync(page, variant, name, new Crop(x, top, width, height), fullPage, regions, marks, new JsonObject
        {
            ["kind"] = "detail",
            ["radius"] = Round(pad > 0 ? 0 : radius),
            ["pad"] = pad,
            ["surface"] = surface,
            ["fadeTop"] = top > box.Y + 0.5,
            ["fadeBottom"] = bottom < box.Bottom - 0.5,
        }, element);
    }

    /// <summary>Space kept above the first and below the last marked region of a focused detail view.</summary>
    private const double FocusMargin = 96;

    /// <summary>
    /// Page view: the whole browser window, from the top of the page. The window is made as tall as the page down to the bottom of
    /// <paramref name="until"/> (plus <paramref name="below"/> CSS pixels), at least <see cref="ViewportHeight"/>; without it, the whole
    /// page. <paramref name="fade"/>: the crop ends inside the content (the composition fades it out).
    /// </summary>
    public async Task PageAsync(IPage page, DocsVariant variant, string name, string url, Regions? regions = null, string[]? marks = null,
        string? until = null, double below = 0, bool fade = false)
    {
        if (!Wanted(name) || !variant.Takes(name)) return;
        // A table wider than the page at 1200 px would scroll sideways and hide its last columns: a window just wide enough for it.
        // The composition scales every window to the same 1100 px.
        var width = await WidenForTablesAsync(page, page.Locator("body"), ViewportHeight, name, until is null ? null : page.Locator(until).First, below);
        // Before measuring: a long local path wraps and makes the page taller than with the shown one.
        await paths.ApplyAsync(page);
        await page.EvaluateAsync("() => window.scrollTo(0, 0)");
        double height;
        if (until is null)
        {
            height = await page.EvaluateAsync<double>("() => document.documentElement.scrollHeight");
        }
        else
        {
            var target = await MeasureAsync(page.Locator(until).First);
            height = target.Bottom + below;
        }
        height = Math.Ceiling(Math.Max(ViewportHeight, height));
        await page.SetViewportSizeAsync(width, (int)height);
        await page.WaitForTimeoutAsync(400);
        if (until is not null)
        {
            // The taller window may move the element down (a canvas that grows with the window): measure again until it fits.
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var again = Math.Ceiling((await MeasureAsync(page.Locator(until).First)).Bottom + below);
                if (again <= height + 0.5) break;
                height = again;
                await page.SetViewportSizeAsync(width, (int)height);
                await page.WaitForTimeoutAsync(400);
            }
        }
        else
        {
            // The page may have grown with the window (min-height: 100vh): take all of it.
            var grown = await page.EvaluateAsync<double>("() => document.documentElement.scrollHeight");
            if (grown > height)
            {
                height = Math.Ceiling(grown);
                await page.SetViewportSizeAsync(width, (int)height);
                await page.WaitForTimeoutAsync(300);
            }
        }
        // Again after resizing the window (a re-render may have restored a path).
        await paths.ApplyAsync(page);
        // Only what the window shows: the page may hold local paths further down (the model folder), outside the picture.
        var visible = await page.EvaluateAsync<string>("""
            h => {
                const out = [];
                const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
                const range = document.createRange();
                while (walker.nextNode()) {
                    range.selectNodeContents(walker.currentNode);
                    if ([...range.getClientRects()].some(r => r.bottom > 0 && r.top < h && r.width > 0)) out.push(walker.currentNode.textContent);
                }
                for (const i of document.querySelectorAll('input, textarea, select')) {
                    const r = i.getBoundingClientRect();
                    if (r.bottom > 0 && r.top < h) out.push(i.value, i.placeholder ?? '');
                }
                return out.join('\n');
            }
            """, height);
        AssertClean(visible, name);
        try
        {
            await SaveAsync(page, variant, name, new Crop(0, 0, width, height), false, regions, marks, new JsonObject
            {
                ["kind"] = "page",
                ["url"] = url,
                ["fade"] = fade,
            }, null);
        }
        finally
        {
            await RemoveWideContentAsync(page);
            await page.SetViewportSizeAsync(ViewportWidth, ViewportHeight);
        }
    }

    /// <summary>
    /// Widens the window until no table in <paramref name="root"/> overflows sideways (at most <see cref="MaxViewportWidth"/>); returns
    /// the window's width. The caller restores the width.
    /// </summary>
    private async Task<int> WidenForTablesAsync(IPage page, ILocator root, int height, string name, ILocator? until = null, double below = 0)
    {
        var start = page.ViewportSize?.Width ?? ViewportWidth;
        var width = start;
        var unbounded = false;
        double missing = 0, previous = double.MaxValue, widenedBy = 0;
        var table = "";
        for (var attempt = 0; attempt < 8; attempt++)
        {
            double? limit = until is null ? null : (await MeasureAsync(until)).Bottom + below;
            var shortfall = await root.EvaluateAsync<JsonElement>(TableShortfallScript, limit);
            missing = shortfall[0].GetDouble();
            table = shortfall[1].GetString() ?? "";
            if (missing < 1) break;
            // The last widening hardly helped (less than half of it), or the window is at its widest: the content stops at its
            // maximum width. For this capture only, the content takes the whole window (removed again by RemoveWideContentAsync).
            if (!unbounded && (width >= MaxViewportWidth || previous != double.MaxValue && previous - missing < widenedBy / 2))
            {
                await PageStyles.AddAsync(page, WideContentStyle);
                await page.WaitForTimeoutAsync(300);
                unbounded = true;
                previous = double.MaxValue;
                continue;
            }
            if (width >= MaxViewportWidth) break;
            previous = missing;
            var wider = Math.Min(MaxViewportWidth, width + (int)Math.Ceiling(missing) + 8);
            widenedBy = wider - width;
            width = wider;
            await page.SetViewportSizeAsync(width, height);
            await page.WaitForTimeoutAsync(400);
        }
        if (width != start || unbounded)
            log($"    {name}: window widened to {width} px for a wide table{(unbounded ? ", content without its maximum width" : "")}{(missing >= 1 ? $" (table {table} still {missing:0} px short)" : "")}");
        return width;
    }

    /// <summary>The capture style that lets the page's content use the whole window (a table wider than the content's maximum width).</summary>
    private const string WideContentStyle = "/* docs-wide-table */ .ci-shell-content { max-width: none !important; }";

    private static Task RemoveWideContentAsync(IPage page) =>
        page.EvaluateAsync("() => document.querySelectorAll('style').forEach(s => { if (s.textContent.startsWith('/* docs-wide-table */')) s.remove(); })");

    /// <summary>The widest window a capture may get for a wide table.</summary>
    public const int MaxViewportWidth = 2000;

    public void Save()
    {
        Directory.CreateDirectory(directory);
        var sorted = new JsonObject();
        // Captures of several variants run at once (one page per variant): the manifest is shared.
        lock (manifest)
            foreach (var key in manifest.Select(p => p.Key).Order(StringComparer.Ordinal)) sorted[key] = manifest[key]!.DeepClone();
        File.WriteAllText(ManifestPath(directory), sorted.ToJsonString() + "\n");
    }

    private async Task SaveAsync(IPage page, DocsVariant variant, string name, Crop crop, bool fullPage, Regions? regions, string[]? marks,
        JsonObject entry, ILocator? scope)
    {
        var boxes = new JsonObject();
        var framed = new JsonArray();
        var numbered = marks ?? (regions ?? []).Select(r => r.Key).ToArray();
        var image = $"{name}.{variant.Language}.{variant.Theme}";
        var refused = new List<string>();
        foreach (var (region, regionSelector) in regions ?? [])
        {
            var mark = Array.IndexOf(numbered, region);
            var union = IsUnion(regionSelector, out var selector);
            var all = scope is null ? page.Locator(selector) : scope.Locator(selector);
            var target = all.First;
            if (await target.CountAsync() == 0)
            {
                if (mark >= 0) refused.Add($"{image}: marker {mark + 1} (region {region}, {regionSelector}): not found");
                else log($"    {name} [{variant}]: region {region} ({regionSelector}) not found");
                continue;
            }
            // A marked region must be on the picture: shown, not zero-size, not scrolled away inside an overflowing box, in the crop
            // (a union: every one of its elements).
            var parts = union ? await all.AllAsync() : [target];
            string? why = null;
            if (mark >= 0)
                foreach (var part in parts)
                    if ((why = await part.EvaluateAsync<string?>(RegionShownScript, new[] { crop.X, crop.Y, crop.Width, crop.Height })) is not null) break;
            if (why is not null)
            {
                refused.Add($"{image}: marker {mark + 1} (region {region}, {regionSelector}): {why}");
                continue;
            }
            // The part of the region that is on the picture: a long answer scrolled inside the chat ends where its scroll box ends.
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            foreach (var part in parts)
            {
                var v = await part.EvaluateAsync<double[]>(VisibleBoxScript);
                (left, top, right, bottom) = (Math.Min(left, v[0]), Math.Min(top, v[1]), Math.Max(right, v[0] + v[2]), Math.Max(bottom, v[1] + v[3]));
            }
            var r = new Crop(left, top, right - left, bottom - top);
            boxes[region] = new JsonArray(Round(r.X - crop.X), Round(r.Y - crop.Y), Round(r.Width), Round(r.Height));
            // A region with a frame of its own (a border, or a background unlike its surroundings: a tile, a callout, a field, a
            // button): its highlight follows that frame; its padding keeps the highlight off the text. A union has no frame.
            if (!union && await target.EvaluateAsync<bool>("""
                e => {
                    // A faint tint (alpha below 0.2) is not a frame.
                    const visible = c => { const m = /rgba?\(([^)]*)\)/.exec(c || ''); if (!m) return false; const v = m[1].split(',').map(Number); return v.length < 4 || v[3] >= 0.2; };
                    const s = getComputedStyle(e);
                    if (parseFloat(s.borderTopWidth) > 0 && parseFloat(s.borderBottomWidth) > 0 && visible(s.borderTopColor)) return true;
                    if (!visible(s.backgroundColor)) return false;
                    let p = e.parentElement;
                    while (p && !visible(getComputedStyle(p).backgroundColor)) p = p.parentElement;
                    return !p || getComputedStyle(p).backgroundColor !== s.backgroundColor;
                }
                """))
                framed.Add(region);
        }
        foreach (var (mark, i) in numbered.Select((m, i) => (m, i)))
            if (!boxes.ContainsKey(mark) && !refused.Any(r => r.Contains($"(region {mark},", StringComparison.Ordinal)))
                refused.Add($"{image}: marker {i + 1} (region {mark}): not among the regions");
        // A table cut off at the side (its box scrolls sideways): columns and their controls would be missing from the picture.
        foreach (var table in await (scope ?? page.Locator("body")).EvaluateAsync<string[]>(OverflowingTablesScript, new[] { crop.X, crop.Y, crop.Width, crop.Height }))
            refused.Add($"{image}: {table}");
        if (refused.Count > 0)
        {
            lock (problems) problems.AddRange(refused);
            throw new InvalidOperationException(string.Join("; ", refused));
        }

        // Every text run and control in the crop: the composition keeps highlights and badges off them. A detail view looks only inside
        // its element (the page behind a dialog is not on the picture).
        var obstacles = await (scope ?? page.Locator("body")).EvaluateAsync<double[][]>("""
            (root, crop) => {
                const out = [];
                // Is this box of the element really on the picture: not hidden, not transparent (itself or an ancestor), not clipped
                // away by an ancestor that hides its overflow (collapsed panels, popovers, scrolled lists)? Returns the part that is
                // on the picture (clipped by those ancestors: the visible part of a text cut off with an ellipsis), or null.
                const shown = (el, r) => {
                    if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return null;
                    let l = r.left, t = r.top, right = r.right, b = r.bottom;
                    // From the element itself: a text's own box may clip it (a name cut off with an ellipsis, a visually hidden label).
                    for (let p = el; p && p !== document.body; p = p.parentElement) {
                        const s = getComputedStyle(p);
                        if (s.overflowX === 'visible' && s.overflowY === 'visible' && s.clipPath === 'none') continue;
                        const c = p.getBoundingClientRect();
                        if (right <= c.left || l >= c.right || b <= c.top || t >= c.bottom) return null;
                        if (s.overflowX !== 'visible') { l = Math.max(l, c.left); right = Math.min(right, c.right); }
                        if (s.overflowY !== 'visible') { t = Math.max(t, c.top); b = Math.min(b, c.bottom); }
                    }
                    return { left: l, top: t, width: right - l, height: b - t };
                };
                const add = (r, el) => {
                    if (r.width < 2 || r.height < 2) return; // visually hidden text (1 px, clipped) is not on the picture
                    const x = r.left - crop[0], y = r.top - crop[1];
                    if (x + r.width < 0 || y + r.height < 0 || x > crop[2] || y > crop[3]) return;
                    const v = shown(el, r);
                    if (!v || v.width < 2 || v.height < 2) return;
                    out.push([v.left - crop[0], v.top - crop[1], v.width, v.height].map(n => Math.round(n * 10) / 10));
                };
                const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
                const range = document.createRange();
                while (walker.nextNode()) {
                    const node = walker.currentNode;
                    if (!node.textContent.trim() || !node.parentElement) continue;
                    range.selectNodeContents(node);
                    for (const r of range.getClientRects()) add(r, node.parentElement);
                }
                for (const el of root.querySelectorAll('input:not([type=hidden]), select, textarea, button, svg, img, progress, [role=switch], [role=progressbar], summary')) {
                    // A field drawn by a wrapper around the native control (border, padding, unit, spinner): the wrapper's box.
                    let box = el.getBoundingClientRect();
                    if (el.matches('input, select, textarea')) {
                        for (let p = el.parentElement, k = 0; p && k < 2; p = p.parentElement, k++) {
                            const s = getComputedStyle(p);
                            if (!(parseFloat(s.borderTopWidth) > 0 && parseFloat(s.borderBottomWidth) > 0)) continue;
                            const outer = p.getBoundingClientRect();
                            if (outer.width - box.width < 64 && outer.height - box.height < 24) box = outer;
                            break;
                        }
                    }
                    add(box, el);
                }
                // The numbers and bullets of lists that hang outside their box.
                for (const li of root.querySelectorAll('li')) {
                    const s = getComputedStyle(li);
                    if (s.display !== 'list-item' || s.listStyleType === 'none' || s.listStylePosition !== 'outside') continue;
                    const b = li.getBoundingClientRect(), w = 1.6 * parseFloat(s.fontSize), h = parseFloat(s.lineHeight) || parseFloat(s.fontSize) * 1.4;
                    add(new DOMRect(s.direction === 'rtl' ? b.right : b.left - w, b.top, w, h), li);
                }
                // Small drawn shapes without text: chips, slot squares, bars, dots (a border or a background of their own).
                for (const el of root.querySelectorAll('*')) {
                    if (el.childElementCount > 0) continue;
                    const r = el.getBoundingClientRect();
                    if (r.width > 400 || r.height > 80) continue;
                    const style = getComputedStyle(el);
                    const drawn = parseFloat(style.borderTopWidth) > 0 || parseFloat(style.borderLeftWidth) > 0
                        || (style.backgroundColor && style.backgroundColor !== 'transparent' && !/rgba\(.*,\s*0\)$/.test(style.backgroundColor));
                    if (drawn) add(r, el);
                }
                return out;
            }
            """, new[] { crop.X, crop.Y, crop.Width, crop.Height });

        // The text alone, for the marker check of the composition (templates/docs/markers.js): no badge may cover any of it.
        var texts = await (scope ?? page.Locator("body")).EvaluateAsync<double[][]>(TextBoxesScript, new[] { crop.X, crop.Y, crop.Width, crop.Height });

        // Runtime evidence for the dependency tracking of tools/media: what is really in the picture (test ids, classes, data attributes,
        // the visible texts, which `media ingest` maps to resource keys of the language).
        var evidence = await (scope ?? page.Locator("body")).EvaluateAsync<JsonElement>(EvidenceScript, new[] { crop.X, crop.Y, crop.Width, crop.Height });

        var png = await page.ScreenshotAsync(new PageScreenshotOptions
        {
            FullPage = fullPage, Animations = ScreenshotAnimations.Disabled, Type = ScreenshotType.Png,
            Clip = new Clip { X = (float)crop.X, Y = (float)crop.Y, Width = (float)crop.Width, Height = (float)crop.Height },
        });
        var file = $"{name}.{variant.Language}.{variant.Theme}.png";
        var path = Path.Combine(directory, file.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, png);

        entry["name"] = name;
        entry["language"] = variant.Language;
        entry["theme"] = variant.Theme;
        entry["file"] = file;
        entry["width"] = Round(crop.Width);
        entry["height"] = Round(crop.Height);
        entry["rtl"] = variant.RightToLeft;
        entry["boxes"] = boxes;
        entry["framed"] = framed;
        entry["marks"] = new JsonArray(numbered.Select(m => (JsonNode)m).ToArray());
        entry["obstacles"] = new JsonArray(obstacles.Select(o => (JsonNode)new JsonArray(o.Select(v => (JsonNode)v).ToArray())).ToArray());
        entry["texts"] = new JsonArray(texts.Select(o => (JsonNode)new JsonArray(o.Select(v => (JsonNode)v).ToArray())).ToArray());
        entry["evidence"] = JsonNode.Parse(evidence.GetRawText());
        lock (manifest) manifest[$"{name}.{variant.Language}.{variant.Theme}"] = entry;
        log($"    captured {file} ({crop.Width:0} x {crop.Height:0}, {numbered.Length} marks)");
    }

    /// <summary>
    /// Why a marked region is not on the picture (null: it is): missing size, hidden, outside the crop, or clipped away by an ancestor
    /// that hides or scrolls its overflow (a table column scrolled out of view).
    /// </summary>
    internal const string RegionShownScript = """
        (e, crop) => {
            if (!e.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return 'hidden';
            const r = e.getBoundingClientRect();
            if (r.width < 1 || r.height < 1) return `zero size (${r.width.toFixed(1)} x ${r.height.toFixed(1)})`;
            let l = Math.max(r.left, crop[0]), t = Math.max(r.top, crop[1]);
            let rt = Math.min(r.right, crop[0] + crop[2]), b = Math.min(r.bottom, crop[1] + crop[3]);
            if (rt - l < 4 || b - t < 4) return `outside the crop (box ${[r.left - crop[0], r.top - crop[1], r.width, r.height].map(v => v.toFixed(1)).join(', ')})`;
            for (let p = e.parentElement; p && p !== document.documentElement; p = p.parentElement) {
                const s = getComputedStyle(p);
                if (s.overflowX === 'visible' && s.overflowY === 'visible') continue;
                const c = p.getBoundingClientRect();
                l = Math.max(l, c.left); t = Math.max(t, c.top); rt = Math.min(rt, c.right); b = Math.min(b, c.bottom);
                if (rt - l < 4 || b - t < 4) return 'scrolled out of view (clipped by an overflowing ancestor)';
            }
            return null;
        }
        """;

    /// <summary>The box of an element clipped by its ancestors that hide or scroll their overflow: [x, y, width, height].</summary>
    internal const string VisibleBoxScript = """
        e => {
            const r = e.getBoundingClientRect();
            let l = r.left, t = r.top, rt = r.right, b = r.bottom;
            // A list whose numbers or bullets hang outside its box: the region includes them (a ring must not cut through them).
            const ls = getComputedStyle(e);
            if (e.matches('ol, ul') && ls.listStylePosition === 'outside' && ls.listStyleType !== 'none') {
                const hang = Math.max(0, 1.8 * parseFloat(ls.fontSize) - parseFloat(ls.paddingInlineStart || '0'));
                if (ls.direction === 'rtl') rt += hang; else l -= hang;
            }
            for (let p = e.parentElement; p && p !== document.body && p !== document.documentElement; p = p.parentElement) {
                const s = getComputedStyle(p);
                if (s.overflowX === 'visible' && s.overflowY === 'visible') continue;
                const c = p.getBoundingClientRect();
                if (c.width < 4 || c.height < 4) continue;
                if (s.overflowX !== 'visible') { l = Math.max(l, c.left); rt = Math.min(rt, c.right); }
                if (s.overflowY !== 'visible') { t = Math.max(t, c.top); b = Math.min(b, c.bottom); }
            }
            return rt - l >= 1 && b - t >= 1 ? [l, t, rt - l, b - t] : [r.left, r.top, r.width, r.height];
        }
        """;

    /// <summary>How many CSS pixels the widest table in the element lacks (its scroll box's hidden width, or how far it runs past the window).</summary>
    internal const string TableShortfallScript = """
        (root, limit) => {
            let missing = 0, widest = '';
            const box = root.getBoundingClientRect();
            for (const table of [...(root.matches('table') ? [root] : []), ...root.querySelectorAll('table')]) {
                if (!table.checkVisibility()) continue;
                const t = table.getBoundingClientRect();
                // Only tables on the picture (not one in a closed drawer beside the window).
                if (t.width < 1 || t.left >= box.right || t.right <= box.left || t.top >= box.bottom || t.bottom <= box.top) continue;
                if (t.left >= document.documentElement.clientWidth || t.right <= 0) continue;
                // Below the end of a page view (its `until` element): not on the picture.
                if (limit !== null && t.top >= limit) continue;
                const before = missing;
                // Past the window, or past the element that is cropped (a table wider than its card).
                missing = Math.max(missing, t.right - document.documentElement.clientWidth, -t.left, t.right - box.right, box.left - t.left);
                // Past the box that scrolls it sideways.
                for (let p = table.parentElement; p && p !== document.documentElement; p = p.parentElement) {
                    if (getComputedStyle(p).overflowX === 'visible') continue;
                    const c = p.getBoundingClientRect();
                    // A visually hidden table (the data of a chart for screen readers, clipped to 1 px) is not on the picture.
                    if (c.width >= 4 && c.height >= 4) missing = Math.max(missing, t.right - c.right, c.left - t.left);
                    break;
                }
                if (missing > before) widest = table.closest('[data-testid]')?.getAttribute('data-testid') || table.className || 'table';
            }
            return [missing, widest];
        }
        """;

    /// <summary>Tables in the crop that are wider than the box that scrolls them, or than the crop.</summary>
    internal const string OverflowingTablesScript = """
        (root, crop) => {
            const out = [];
            for (const table of [...(root.matches('table') ? [root] : []), ...root.querySelectorAll('table')]) {
                const t = table.getBoundingClientRect();
                if (t.width < 1 || t.right <= crop[0] || t.left >= crop[0] + crop[2] || t.bottom <= crop[1] || t.top >= crop[1] + crop[3]) continue;
                if (!table.checkVisibility()) continue;
                const name = table.closest('[data-testid]')?.getAttribute('data-testid') || table.className || 'table';
                let hidden = false;
                for (let p = table.parentElement; p && p !== document.documentElement; p = p.parentElement) {
                    if (getComputedStyle(p).overflowX === 'visible') continue;
                    const c = p.getBoundingClientRect();
                    if (c.width < 4 || c.height < 4) { hidden = true; break; }
                    if (t.right > c.right + 1 || t.left < c.left - 1)
                        out.push(`table ${name} overflows sideways (${Math.round(t.width)} px wide in a box of ${Math.round(c.width)} px)`);
                    break;
                }
                if (!hidden && (t.right > crop[0] + crop[2] + 1 || t.left < crop[0] - 1))
                    out.push(`table ${name} runs past the crop (${Math.round(t.left - crop[0])} to ${Math.round(t.right - crop[0])} in ${Math.round(crop[2])} px)`);
            }
            return out;
        }
        """;

    /// <summary>
    /// The boxes of the text on the picture (crop coordinates): <c>Range.getClientRects()</c> of every non-empty text node, and the
    /// value or placeholder of every field (its content box, as wide as the text, aligned as the field aligns it; a text area: all of
    /// its content box). Hidden, transparent and clipped-away text is left out, as for the obstacles.
    /// </summary>
    internal const string TextBoxesScript = """
        (root, crop) => {
            const out = [];
            // The part of a text box that is on the picture: clipped by every ancestor that hides its overflow (a name cut off with
            // an ellipsis ends where the ellipsis is drawn, not where the whole text would end), or null.
            const shown = (el, r) => {
                if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return null;
                let l = r.left, t = r.top, right = r.right, b = r.bottom;
                for (let p = el; p && p !== document.body; p = p.parentElement) {
                    const s = getComputedStyle(p);
                    if (s.overflowX === 'visible' && s.overflowY === 'visible' && s.clipPath === 'none') continue;
                    const c = p.getBoundingClientRect();
                    if (right <= c.left || l >= c.right || b <= c.top || t >= c.bottom) return null;
                    if (s.overflowX !== 'visible') { l = Math.max(l, c.left); right = Math.min(right, c.right); }
                    if (s.overflowY !== 'visible') { t = Math.max(t, c.top); b = Math.min(b, c.bottom); }
                }
                return { left: l, top: t, width: right - l, height: b - t };
            };
            const add = (l, t, w, h, el) => {
                if (w < 1 || h < 1) return;
                const x = l - crop[0], y = t - crop[1];
                if (x + w < 0 || y + h < 0 || x > crop[2] || y > crop[3]) return;
                const v = shown(el, { left: l, top: t, right: l + w, bottom: t + h });
                if (!v || v.width < 1 || v.height < 1) return;
                out.push([v.left - crop[0], v.top - crop[1], v.width, v.height].map(n => Math.round(n * 10) / 10));
            };
            const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
            const range = document.createRange();
            while (walker.nextNode()) {
                const node = walker.currentNode;
                if (!node.textContent.trim() || !node.parentElement) continue;
                range.selectNodeContents(node);
                for (const r of range.getClientRects()) add(r.left, r.top, r.width, r.height, node.parentElement);
            }
            // The numbers and bullets of lists that hang outside their box (::marker is not a text node).
            for (const li of root.querySelectorAll('li')) {
                const s = getComputedStyle(li);
                if (s.display !== 'list-item' || s.listStyleType === 'none' || s.listStylePosition !== 'outside') continue;
                const b = li.getBoundingClientRect(), w = 1.6 * parseFloat(s.fontSize), h = parseFloat(s.lineHeight) || parseFloat(s.fontSize) * 1.4;
                add(s.direction === 'rtl' ? b.right : b.left - w, b.top, w, h, li);
            }
            const measure = document.createElement('canvas').getContext('2d');
            const px = v => parseFloat(v) || 0;
            for (const el of root.querySelectorAll('input, textarea, select')) {
                if (el.matches('[type=hidden], [type=checkbox], [type=radio], [type=range], [type=color]')) continue;
                const text = el.matches('select') ? (el.selectedOptions[0]?.text ?? '') : (el.value || el.placeholder || '');
                if (!text.trim()) continue;
                const s = getComputedStyle(el), b = el.getBoundingClientRect();
                const l = b.left + px(s.borderLeftWidth) + px(s.paddingLeft), r = b.right - px(s.borderRightWidth) - px(s.paddingRight);
                const t = b.top + px(s.borderTopWidth) + px(s.paddingTop), bottom = b.bottom - px(s.borderBottomWidth) - px(s.paddingBottom);
                if (el.matches('textarea')) { add(l, t, r - l, bottom - t, el); continue; }
                measure.font = `${s.fontStyle} ${s.fontWeight} ${s.fontSize} ${s.fontFamily}`;
                const shownText = el.matches('[type=password]') && el.value ? '\u2022'.repeat(el.value.length) : text;
                const w = Math.min(r - l, measure.measureText(shownText).width);
                const h = Math.min(bottom - t, px(s.lineHeight) || px(s.fontSize) * 1.3);
                const rtl = s.direction === 'rtl';
                const toRight = s.textAlign === 'right' || (s.textAlign === 'end' && !rtl) || ((s.textAlign === 'start' || s.textAlign === '') && rtl);
                const x = s.textAlign === 'center' ? (l + r - w) / 2 : toRight ? r - w : l;
                add(x, (t + bottom - h) / 2, w, h, el);
            }
            return out;
        }
        """;

    /// <summary>
    /// What is in the picture, for the dependency tracking of tools/media (<c>media ingest</c>): the test ids, classes and data attribute
    /// names of the elements in the crop, and the visible texts (text runs, field values and placeholders), sorted and de-duplicated.
    /// </summary>
    internal const string EvidenceScript = """
        (root, crop) => {
            const inCrop = r => r.width > 0 && r.height > 0 && r.right > crop[0] && r.left < crop[0] + crop[2] && r.bottom > crop[1] && r.top < crop[1] + crop[3];
            const testIds = new Set(), uiIds = new Set(), classes = new Set(), data = new Set(), texts = new Set();
            const all = [...(root.matches('*') ? [root] : []), ...root.querySelectorAll('*')];
            for (const el of all) {
                if (!el.checkVisibility || !el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
                if (!inCrop(el.getBoundingClientRect())) continue;
                const id = el.getAttribute('data-testid');
                if (id) testIds.add(id);
                const ui = el.getAttribute('data-ui-id');
                if (ui) uiIds.add(ui);
                for (const c of el.classList) classes.add(c);
                for (const a of el.getAttributeNames()) if (a.startsWith('data-') && a !== 'data-testid') data.add(a);
                if (el.matches('input, textarea')) { if (el.value) texts.add(el.value.trim()); if (el.placeholder) texts.add(el.placeholder.trim()); }
                if (el.matches('select') && el.selectedOptions[0]) texts.add(el.selectedOptions[0].text.trim());
            }
            const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
            const range = document.createRange();
            while (walker.nextNode()) {
                const node = walker.currentNode, text = node.textContent.trim();
                if (!text || !node.parentElement || !node.parentElement.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
                range.selectNodeContents(node);
                if ([...range.getClientRects()].some(inCrop)) texts.add(text.replace(/\s+/g, ' '));
                // The whole text of a parent with several runs (a string with a link or emphasis inside it).
                const parent = node.parentElement.closest('p, li, label, span, button, a, h1, h2, h3, h4, td, th, dt, dd, div');
                if (parent && parent.childElementCount <= 3) { const whole = parent.innerText?.trim(); if (whole && whole.length < 400) texts.add(whole.replace(/\s+/g, ' ')); }
            }
            const sorted = s => [...s].sort();
            return { testIds: sorted(testIds), uiIds: sorted(uiIds), classes: sorted(classes), dataAttributes: sorted(data), texts: sorted(texts) };
        }
        """;

    /// <summary>The box of an element in viewport coordinates (at scroll position 0 these are page coordinates, for full-page clips).</summary>
    private static async Task<Crop> MeasureAsync(ILocator element)
    {
        var r = await element.EvaluateAsync<double[]>("e => { const r = e.getBoundingClientRect(); return [r.left, r.top, r.width, r.height]; }");
        return new Crop(r[0], r[1], r[2], r[3]);
    }

    /// <summary>Refuses screenshots that show the Windows user name, the user profile or the work folder (local paths).</summary>
    private async Task AssertCleanAsync(ILocator element, string name)
    {
        AssertClean(await element.EvaluateAsync<string>(
            "e => e.innerText + '\\n' + [...e.querySelectorAll('input, textarea, select')].map(i => i.value + '\\n' + (i.placeholder ?? '')).join('\\n')"), name);
    }

    private void AssertClean(string text, string name)
    {
        // The licence page prints the licensor's public name (LICENSE.md), which can also be the user name of the generating machine.
        if (name == "license/page") text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Replace("Husam Ebish", "", StringComparison.OrdinalIgnoreCase).Replace("husam-ebish", "", StringComparison.OrdinalIgnoreCase);
        foreach (var value in forbidden)
            if (text.Contains(value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Screenshot {name} would show '{value}' (a local path or the user name).");
    }

    private static double Round(double value) => Math.Round(value, 1);

    /// <summary>
    /// A region selector that starts with <c>union:</c> stands for all the elements it matches, as one region (the box around them, never
    /// framed): fields that belong together, such as server, port and security of a mail server. Otherwise a region is its first match.
    /// </summary>
    public const string UnionPrefix = "union:";

    public static bool IsUnion(string regionSelector, out string selector)
    {
        var union = regionSelector.StartsWith(UnionPrefix, StringComparison.Ordinal);
        selector = union ? regionSelector[UnionPrefix.Length..] : regionSelector;
        return union;
    }

    private readonly record struct Crop(double X, double Y, double Width, double Height)
    {
        public double Right => X + Width;
        public double Bottom => Y + Height;
    }
}

/// <summary>Named regions of a screenshot (name, CSS selector), in a fixed order.</summary>
public sealed class Regions : List<KeyValuePair<string, string>>
{
    public void Add(string name, string selector) => Add(new KeyValuePair<string, string>(name, selector));
}
