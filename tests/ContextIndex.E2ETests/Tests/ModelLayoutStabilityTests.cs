// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The live "Loaded models" panel of Local AI models keeps its layout while a model loads, runs and unloads: the totals tiles, the model's
/// card and its rows do not move or change height when the state text, the badges, the load bar and the live values (speed, uptime, idle,
/// unload countdown, memory) change. Measured in the browser with a PerformanceObserver for <c>layout-shift</c> (the cumulative score of the
/// panel's shifts) and the bounding boxes of the card's rows sampled every 40 ms, on a desktop, at phone width and in Arabic (right to left).
/// </summary>
public sealed class ModelLayoutStabilityTests(ModelRuntimeServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelRuntimeServerFixture>(fixture, playwright), IClassFixture<ModelRuntimeServerFixture>
{
    /// <summary>
    /// Records layout shifts inside the runtime panel and samples the boxes of the tracked elements (top relative to the card or the
    /// panel, height) until <c>window.__ciLayout.stop()</c>.
    /// </summary>
    private const string RecorderScript = """
        (model) => {
            const panel = document.querySelector('[data-testid=runtime-panel]');
            const card = () => document.querySelector(`[data-testid=runtime-model][data-model="${model}"]`);
            const describe = n => {
                if (!n || !n.getAttribute) return String(n && n.nodeName);
                const id = n.getAttribute('data-testid');
                return (n.nodeName.toLowerCase()) + (id ? `[${id}]` : '') + (n.className && typeof n.className === 'string' ? '.' + n.className.trim().split(/\s+/).slice(0, 2).join('.') : '');
            };
            const state = { shifts: [], samples: {}, timer: 0 };
            const observer = new PerformanceObserver(list => {
                for (const e of list.getEntries()) {
                    if (e.hadRecentInput) continue;
                    const sources = (e.sources || []).filter(s => s.node && panel && panel.contains(s.node));
                    if (sources.length === 0) continue;
                    state.shifts.push({ value: e.value, sources: sources.map(s => ({
                        node: describe(s.node),
                        dy: Math.round(s.currentRect.y - s.previousRect.y), dx: Math.round(s.currentRect.x - s.previousRect.x),
                        dh: Math.round(s.currentRect.height - s.previousRect.height) })) });
                }
            });
            observer.observe({ type: 'layout-shift', buffered: false });
            const tracked = {
                'card': c => c,
                'card-head': c => c.querySelector('.ci-rt-card-head'),
                'state-chip': c => c.querySelector('[data-testid=model-state-chip]'),
                'badges': c => c.querySelector('.ci-rt-badges'),
                'activity': c => c.querySelector('[data-testid=runtime-activity]'),
                'device-select': c => c.querySelector('[data-testid=model-device]'),
                'slots': c => c.querySelector('[data-testid=runtime-slots]'),
                'metrics': c => c.querySelector('.ci-rt-metrics'),
                'speed': c => c.querySelector('[data-testid=runtime-speed]'),
                'uptime': c => c.querySelector('[data-testid=runtime-uptime]'),
                'unload': c => c.querySelector('[data-testid=runtime-unload]'),
                'memory': c => c.querySelector('[data-testid=runtime-memory-model]'),
                'instances': c => c.querySelector('[data-testid=runtime-instances]'),
                'instance': c => c.querySelector('[data-testid=runtime-instance]'),
                'events': c => c.querySelector('[data-testid=runtime-events]'),
                'actions': c => c.querySelector('.ci-rt-actions'),
            };
            const sample = () => {
                const c = card();
                const p = panel && panel.getBoundingClientRect();
                const put = (name, el, origin) => {
                    const s = state.samples[name] ??= { present: 0, absent: 0, minTop: 1e9, maxTop: -1e9, minHeight: 1e9, maxHeight: -1e9 };
                    if (!el) { s.absent++; return; }
                    const r = el.getBoundingClientRect();
                    s.present++;
                    const top = r.top - origin;
                    s.minTop = Math.min(s.minTop, top); s.maxTop = Math.max(s.maxTop, top);
                    s.minHeight = Math.min(s.minHeight, r.height); s.maxHeight = Math.max(s.maxHeight, r.height);
                };
                // What is above the panel (the status facts, the GPU status): the panel keeps its place in the section.
                const section = document.querySelector('[data-testid=ai-status]');
                if (section && p) {
                    const top = section.getBoundingClientRect().top;
                    put('panel', panel, top);
                    put('gpu-status', section.querySelector('[data-testid=gpu-status]'), top);
                }
                if (p) {
                    put('totals', panel.querySelector('[data-testid=runtime-totals]'), p.top);
                    panel.querySelectorAll('.ci-rt-total').forEach((t, i) => put('tile-' + i, t, p.top));
                    put('cards', panel.querySelector('.ci-rt-models'), p.top);
                }
                if (c) {
                    const top = c.getBoundingClientRect().top;
                    for (const [name, find] of Object.entries(tracked)) put(name, find(c), name === 'card' && p ? p.top : top);
                }
            };
            sample();
            state.timer = setInterval(sample, 40);
            state.stop = () => { clearInterval(state.timer); observer.disconnect(); sample(); return { shifts: state.shifts, samples: state.samples }; };
            window.__ciLayout = state;
        }
        """;

    private sealed record Shift(double Value, IReadOnlyList<ShiftSource> Sources);

    private sealed record ShiftSource(string Node, int Dy, int Dx, int Dh);

    private sealed record Box(int Present, int Absent, double MinTop, double MaxTop, double MinHeight, double MaxHeight)
    {
        public double TopRange => Present == 0 ? 0 : MaxTop - MinTop;
        public double HeightRange => Present == 0 ? 0 : MaxHeight - MinHeight;
    }

    private sealed record Recording(IReadOnlyList<Shift> Shifts, IReadOnlyDictionary<string, Box> Samples)
    {
        public double Score => Shifts.Sum(s => s.Value);

        public string Describe()
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"layout-shift score {Score:0.0000} in {Shifts.Count} shifts\n");
            foreach (var shift in Shifts.Take(30))
                text.Append(CultureInfo.InvariantCulture, $"  {shift.Value:0.0000}: {string.Join(", ", shift.Sources.Select(s => $"{s.Node} dy={s.Dy} dx={s.Dx} dh={s.Dh}"))}\n");
            foreach (var (name, box) in Samples.OrderBy(s => s.Key, StringComparer.Ordinal))
                text.Append(CultureInfo.InvariantCulture, $"  {name}: present {box.Present}, absent {box.Absent}, top ±{box.TopRange:0.#}, height {box.MinHeight:0.#}–{box.MaxHeight:0.#}\n");
            return text.ToString();
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task ResetAsync()
    {
        Fixture.Backend.Release();
        await Fixture.Runtime.UnloadAllAsync();
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 0, "no running answers");
        // Three chats per model (as on a GPU) and energy saving with a countdown: the values that change every refresh.
        await Fixture.ConfigureAsync(r => r with { DefaultParallelChats = 3, IdleUnloadMinutes = 20 });
    }

    /// <summary>The panel as a screenshot when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set (not part of the recording: no layout change).</summary>
    private static async Task ShootAsync(IPage page, string name)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        await page.GetByTestId("runtime-panel").ScreenshotAsync(new() { Path = Path.Combine(directory, $"runtime-panel-{name}.png") });
    }

    private static ILocator Card(IPage page, string model) => page.GetByTestId("runtime-model").And(page.Locator($"[data-model='{model}']"));

    /// <summary>Loads alpha (slowly, with progress), lets it idle through a few refreshes, then unloads it, recording the panel meanwhile.</summary>
    private async Task<Recording> RecordLoadCycleAsync(IPage page, string name)
    {
        var card = Card(page, FakeResidentChatBackend.Alpha);
        if (await card.CountAsync() == 0)
        {
            // The panel lists a model once the runtime has seen it: load and unload it once, so that the card exists before the recording.
            await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), await Fixture.SettingsAsync(), "e2e", null, CancellationToken.None);
            await Fixture.Runtime.EjectAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), false, "e2e", null);
        }
        await Expect(card).ToHaveAttributeAsync("data-state", "not-loaded", new() { Timeout = 20_000 });
        // Let the first refreshes and fonts settle before recording.
        await page.WaitForTimeoutAsync(1_500);
        await page.EvaluateAsync(RecorderScript, FakeResidentChatBackend.Alpha);

        // Loaded from the server (not by a click: a click right before a shift excludes it from the score).
        var load = Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), await Fixture.SettingsAsync(), "e2e", null, CancellationToken.None);
        await Expect(card).ToHaveAttributeAsync("data-state", "loading", new() { Timeout = 20_000 });
        await Expect(card.GetByTestId("runtime-load-progress")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await ShootAsync(page, $"{name}-loading");
        await load;
        await Expect(card).ToHaveAttributeAsync("data-state", "ready", new() { Timeout = 20_000 });
        await Expect(card.GetByTestId("runtime-unload")).ToContainTextAsync(new System.Text.RegularExpressions.Regex(@"\d"), new() { Timeout = 20_000 });
        // A few live refreshes while idle: uptime, idle time and the countdown tick.
        await page.WaitForTimeoutAsync(5_000);
        await ShootAsync(page, $"{name}-ready");
        await Fixture.Runtime.EjectAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), false, "e2e", null);
        await Expect(card).ToHaveAttributeAsync("data-state", "not-loaded", new() { Timeout = 20_000 });
        await page.WaitForTimeoutAsync(1_500);

        // As a JSON string: Playwright serializes objects with reference ids.
        using var document = JsonDocument.Parse(await page.EvaluateAsync<string>("() => JSON.stringify(window.__ciLayout.stop())"));
        var result = document.RootElement;
        var shifts = result.GetProperty("shifts").Deserialize<List<Shift>>(Json) ?? [];
        var samples = result.GetProperty("samples").Deserialize<Dictionary<string, Box>>(Json) ?? [];
        return new Recording(shifts, samples);
    }

    private static void AssertStable(Recording recording, string where)
    {
        var report = $"{where}:\n{recording.Describe()}";
        // The score of the panel's own shifts during a whole load cycle (a page with CLS below 0.1 counts as good; a stable panel is near 0).
        Assert.True(recording.Score < 0.01, $"The runtime panel shifts while a model loads ({where}).\n{report}");
        foreach (var (name, box) in recording.Samples)
        {
            // Rows of the card and the totals tiles keep their place and height (1 px for sub-pixel rounding).
            Assert.True(box.TopRange <= 1.5, $"'{name}' moves by {box.TopRange:0.#} px ({where}).\n{report}");
            Assert.True(box.HeightRange <= 1.5, $"'{name}' changes its height by {box.HeightRange:0.#} px ({where}).\n{report}");
        }
    }

    private async Task<IPage> OpenAsync(int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        await GotoAsync("/admin/ai-models");
        await Expect(Page.GetByTestId("runtime-panel")).ToBeVisibleAsync();
        return Page;
    }

    [Fact]
    public async Task The_models_panel_keeps_its_layout_while_a_model_loads_idles_and_unloads()
    {
        await ResetAsync();
        Fixture.Backend.LoadDuration = TimeSpan.FromSeconds(3);
        Fixture.Backend.ReportProgress = true;
        try
        {
            var page = await OpenAsync(1440, 1800);
            var desktop = await RecordLoadCycleAsync(page, "desktop");

            await OpenAsync(390, 2400);
            Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways at 390 px");
            var phone = await RecordLoadCycleAsync(Page, "phone");

            await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fai-models");
            await WaitForInteractiveAsync();
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
            await Page.SetViewportSizeAsync(1280, 1800);
            await Expect(Page.GetByTestId("runtime-panel")).ToBeVisibleAsync();
            var arabic = await RecordLoadCycleAsync(Page, "ar");
            await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fai-models");
            await WaitForInteractiveAsync();
            await AssertHealthyAsync();

            // All three are reported before the first failure.
            foreach (var (recording, where) in new[] { (desktop, "desktop"), (phone, "phone"), (arabic, "Arabic") })
                Console.WriteLine($"[layout] {where}:\n{recording.Describe()}");
            AssertStable(desktop, "desktop");
            AssertStable(phone, "phone");
            AssertStable(arabic, "Arabic");
        }
        finally
        {
            Fixture.Backend.LoadDuration = TimeSpan.FromMilliseconds(150);
            Fixture.Backend.ReportProgress = false;
        }
    }
}
