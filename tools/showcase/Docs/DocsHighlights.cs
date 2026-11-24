using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Explainer-video highlights (<c>--scenario docs --docs-highlights &lt;file.json&gt; --out &lt;dir&gt;</c>): one element of a documentation
/// screenshot emphasised by a spotlight, a ring, pulses, a glow, a clicking cursor, a zoom or its number
/// (<c>templates/docs/highlight.html</c>). The frames are rendered deterministically: the template draws the frame at a given time,
/// the composer steps through the time at a fixed rate and screenshots each frame at 1920 x 1080 (960 x 540 CSS px at 2x). Out of
/// the frames come <c>&lt;name&gt;.mp4</c> (H.264), <c>&lt;name&gt;.webm</c> (VP9) and, when asked, <c>&lt;name&gt;.gif</c> (ffmpeg on the
/// PATH), and the key frames as <c>&lt;name&gt;-&lt;seconds&gt;s.png</c>. The frames themselves are deleted.
/// <para>The file: <c>{ "style": "aurora", "fps": 30, "highlights": [ { "name", "key" (capture key, e.g. projects/list.en.light),
/// "region", "effects": ["zoom", "spotlight", "ring", "pulse", "glow", "cursor", "badge"], "duration" (s), "caption"?, "click"? ([x, y]
/// share of the element), "timing"? ({ start, zoomFrom, zoomTo, cursorFrom, cursorTo }), "keyframes"? ([s, …]), "gif"? } ] }</c>.</para>
/// </summary>
public sealed class DocsHighlights(ShowcaseOptions options, string captureDirectory, Action<string> log)
{
    public async Task RunAsync()
    {
        var file = JsonNode.Parse(await File.ReadAllTextAsync(options.DocsHighlights!))!.AsObject();
        var style = file["style"]?.GetValue<string>() ?? options.DocsStyle;
        var fps = file["fps"]?.GetValue<int>() ?? 30;
        var output = options.OutputDirectory;
        Directory.CreateDirectory(output);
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
            ViewportSize = new ViewportSize { Width = 960, Height = 540 },
            DeviceScaleFactor = 2,
            ReducedMotion = ReducedMotion.Reduce,
        });
        await Composer.ServeAsync(context, roots);
        var page = await context.NewPageAsync();
        page.Console += (_, message) => { if (message.Type is "error" or "warning") log($"  console: {message.Text}"); };
        page.PageError += (_, error) => log($"  page error: {error}");

        var only = options.Only?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var item in file["highlights"]!.AsArray())
        {
            var spec = item!.AsObject();
            var name = spec["name"]!.GetValue<string>();
            if (only is not null && !only.Any(o => name.StartsWith(o, StringComparison.Ordinal))) continue;
            var key = spec["key"]!.GetValue<string>();
            await page.GotoAsync($"{Composer.Origin}/templates/docs/highlight.html?key={Uri.EscapeDataString(key)}&style={Uri.EscapeDataString(style)}");
            await page.WaitForFunctionAsync("() => document.body.dataset.ready === 'true'", null, new() { Timeout = 30_000 });
            var duration = await page.EvaluateAsync<double>("s => window.setupHighlight(JSON.parse(s)).duration", spec.ToJsonString());
            var frames = (int)Math.Round(duration * fps);
            var frameDirectory = Path.Combine(output, $".frames-{name}");
            Directory.CreateDirectory(frameDirectory);
            var keyframes = spec["keyframes"]?.AsArray().Select(k => k!.GetValue<double>()).ToList() ?? [];
            for (var i = 0; i < frames; i++)
            {
                var t = i / (double)fps;
                await page.EvaluateAsync("t => window.renderAt(t)", t);
                var png = await page.ScreenshotAsync(new PageScreenshotOptions { Type = ScreenshotType.Png, Animations = ScreenshotAnimations.Disabled });
                await File.WriteAllBytesAsync(Path.Combine(frameDirectory, $"f{i:0000}.png"), png);
            }
            foreach (var seconds in keyframes)
            {
                var index = Math.Clamp((int)Math.Round(seconds * fps), 0, frames - 1);
                File.Copy(Path.Combine(frameDirectory, $"f{index:0000}.png"),
                    Path.Combine(output, $"{name}-{seconds.ToString("0.0", CultureInfo.InvariantCulture)}s.png"), overwrite: true);
            }
            var input = $"-y -v error -framerate {fps} -i \"{Path.Combine(frameDirectory, "f%04d.png")}\"";
            await FfmpegAsync($"{input} -c:v libx264 -preset slow -crf 16 -pix_fmt yuv420p -movflags +faststart \"{Path.Combine(output, name + ".mp4")}\"");
            await FfmpegAsync($"{input} -c:v libvpx-vp9 -crf 30 -b:v 0 -row-mt 1 -pix_fmt yuv420p \"{Path.Combine(output, name + ".webm")}\"");
            if (spec["gif"]?.GetValue<bool>() == true)
                await FfmpegAsync($"{input} -vf \"fps=15,scale=800:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=192:stats_mode=diff[p];[b][p]paletteuse=dither=sierra2_4a:diff_mode=rectangle\" \"{Path.Combine(output, name + ".gif")}\"");
            Directory.Delete(frameDirectory, recursive: true);
            log($"  {name}: {frames} frames ({duration:0.0} s), {key} / {spec["region"]}");
        }
    }

    private static async Task FfmpegAsync(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("ffmpeg", arguments) { RedirectStandardError = true, UseShellExecute = false })
            ?? throw new InvalidOperationException("ffmpeg could not be started (is it on the PATH?)");
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException($"ffmpeg {arguments} failed: {error}");
    }
}
