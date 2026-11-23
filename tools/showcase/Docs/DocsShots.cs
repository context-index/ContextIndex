using System.Text.Json.Nodes;

namespace ContextIndex.Showcase.Docs;

/// <summary>A language and theme the documentation screenshots are taken in.</summary>
public sealed record DocsVariant(string Language, string Theme)
{
    public static readonly IReadOnlyList<DocsVariant> All = [new("en", "light"), new("en", "dark"), new("ar", "light"), new("ar", "dark")];
    public override string ToString() => $"{Language}.{Theme}";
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
        var element = page.Locator(selector).First;
        await element.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await paths.ApplyAsync(page);
        await AssertCleanAsync(element, name);
        await element.ScrollIntoViewIfNeededAsync();
        var viewport = await page.EvaluateAsync<double[]>("() => [window.innerWidth, window.innerHeight, document.documentElement.scrollWidth, document.documentElement.scrollHeight]");
        var box = await MeasureAsync(element);
        var fullPage = box.Height > viewport[1];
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
                if ((marks ?? [region]).Contains(region) && await element.Locator(regionSelector).CountAsync() > 0)
                    marked.Add(await MeasureAsync(element.Locator(regionSelector).First));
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
        await page.SetViewportSizeAsync(ViewportWidth, (int)height);
        await page.WaitForTimeoutAsync(400);
        if (until is null)
        {
            // The page may have grown with the window (min-height: 100vh): take all of it.
            var grown = await page.EvaluateAsync<double>("() => document.documentElement.scrollHeight");
            if (grown > height)
            {
                height = Math.Ceiling(grown);
                await page.SetViewportSizeAsync(ViewportWidth, (int)height);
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
                    if (r.bottom > 0 && r.top < h) out.push(i.value);
                }
                return out.join('\n');
            }
            """, height);
        AssertClean(visible, name);
        try
        {
            await SaveAsync(page, variant, name, new Crop(0, 0, ViewportWidth, height), false, regions, marks, new JsonObject
            {
                ["kind"] = "page",
                ["url"] = url,
                ["fade"] = fade,
            }, null);
        }
        finally
        {
            await page.SetViewportSizeAsync(ViewportWidth, ViewportHeight);
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(directory);
        var sorted = new JsonObject();
        foreach (var key in manifest.Select(p => p.Key).Order(StringComparer.Ordinal)) sorted[key] = manifest[key]!.DeepClone();
        File.WriteAllText(ManifestPath(directory), sorted.ToJsonString() + "\n");
    }

    private async Task SaveAsync(IPage page, DocsVariant variant, string name, Crop crop, bool fullPage, Regions? regions, string[]? marks,
        JsonObject entry, ILocator? scope)
    {
        var boxes = new JsonObject();
        var framed = new JsonArray();
        foreach (var (region, regionSelector) in regions ?? [])
        {
            var target = scope is null ? page.Locator(regionSelector).First : scope.Locator(regionSelector).First;
            if (await target.CountAsync() == 0)
            {
                log($"    {name} [{variant}]: region {region} ({regionSelector}) not found");
                continue;
            }
            var r = await MeasureAsync(target);
            boxes[region] = new JsonArray(Round(r.X - crop.X), Round(r.Y - crop.Y), Round(r.Width), Round(r.Height));
            // A region with a frame of its own (a border, or a background unlike its surroundings: a tile, a callout, a field, a
            // button): its highlight follows that frame; its padding keeps the highlight off the text.
            if (await target.EvaluateAsync<bool>("""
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
        var numbered = marks ?? (regions ?? []).Select(r => r.Key).ToArray();
        foreach (var mark in numbered)
            if (!boxes.ContainsKey(mark)) throw new InvalidOperationException($"{name} [{variant}]: the marked region {mark} was not found.");

        // Every text run and control in the crop: the composition keeps highlights and badges off them. A detail view looks only inside
        // its element (the page behind a dialog is not on the picture).
        var obstacles = await (scope ?? page.Locator("body")).EvaluateAsync<double[][]>("""
            (root, crop) => {
                const out = [];
                // Is this box of the element really on the picture: not hidden, not transparent (itself or an ancestor), not clipped
                // away by an ancestor that hides its overflow (collapsed panels, popovers, scrolled lists)?
                const shown = (el, r) => {
                    if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return false;
                    for (let p = el.parentElement; p && p !== document.body; p = p.parentElement) {
                        const s = getComputedStyle(p);
                        if (s.overflowX === 'visible' && s.overflowY === 'visible' && s.clipPath === 'none') continue;
                        const c = p.getBoundingClientRect();
                        if (r.right <= c.left || r.left >= c.right || r.bottom <= c.top || r.top >= c.bottom) return false;
                    }
                    return true;
                };
                const add = (r, el) => {
                    if (r.width < 2 || r.height < 2) return; // visually hidden text (1 px, clipped) is not on the picture
                    const x = r.left - crop[0], y = r.top - crop[1];
                    if (x + r.width < 0 || y + r.height < 0 || x > crop[2] || y > crop[3]) return;
                    if (!shown(el, r)) return;
                    out.push([x, y, r.width, r.height].map(v => Math.round(v * 10) / 10));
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
        entry["rtl"] = variant.Language == "ar";
        entry["boxes"] = boxes;
        entry["framed"] = framed;
        entry["marks"] = new JsonArray(numbered.Select(m => (JsonNode)m).ToArray());
        entry["obstacles"] = new JsonArray(obstacles.Select(o => (JsonNode)new JsonArray(o.Select(v => (JsonNode)v).ToArray())).ToArray());
        entry["texts"] = new JsonArray(texts.Select(o => (JsonNode)new JsonArray(o.Select(v => (JsonNode)v).ToArray())).ToArray());
        manifest[$"{name}.{variant.Language}.{variant.Theme}"] = entry;
        log($"    captured {file} ({crop.Width:0} x {crop.Height:0}, {numbered.Length} marks)");
    }

    /// <summary>
    /// The boxes of the text on the picture (crop coordinates): <c>Range.getClientRects()</c> of every non-empty text node, and the
    /// value or placeholder of every field (its content box, as wide as the text, aligned as the field aligns it; a text area: all of
    /// its content box). Hidden, transparent and clipped-away text is left out, as for the obstacles.
    /// </summary>
    internal const string TextBoxesScript = """
        (root, crop) => {
            const out = [];
            const shown = (el, r) => {
                if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return false;
                for (let p = el; p && p !== document.body; p = p.parentElement) {
                    const s = getComputedStyle(p);
                    if (s.overflowX === 'visible' && s.overflowY === 'visible' && s.clipPath === 'none') continue;
                    const c = p.getBoundingClientRect();
                    if (r.right <= c.left || r.left >= c.right || r.bottom <= c.top || r.top >= c.bottom) return false;
                }
                return true;
            };
            const add = (l, t, w, h, el) => {
                if (w < 1 || h < 1) return;
                const x = l - crop[0], y = t - crop[1];
                if (x + w < 0 || y + h < 0 || x > crop[2] || y > crop[3]) return;
                if (!shown(el, { left: l, top: t, right: l + w, bottom: t + h })) return;
                out.push([x, y, w, h].map(v => Math.round(v * 10) / 10));
            };
            const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
            const range = document.createRange();
            while (walker.nextNode()) {
                const node = walker.currentNode;
                if (!node.textContent.trim() || !node.parentElement) continue;
                range.selectNodeContents(node);
                for (const r of range.getClientRects()) add(r.left, r.top, r.width, r.height, node.parentElement);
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
            "e => e.innerText + '\\n' + [...e.querySelectorAll('input, textarea, select')].map(i => i.value).join('\\n')"), name);
    }

    private void AssertClean(string text, string name)
    {
        foreach (var value in forbidden)
            if (text.Contains(value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Screenshot {name} would show '{value}' (a local path or the user name).");
    }

    private static double Round(double value) => Math.Round(value, 1);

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
