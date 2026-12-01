// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The motion catalogue in the browser (docs/design-system.md#motion): every animation in the UI kit with its reduced-motion version (the
/// computed animations, and prefers-reduced-motion emulated), the chat's states (answer start, typing, retrieval, thinking, streaming),
/// page and data loading. Each state's animation is recorded as it appears (a MutationObserver collects the <c>data-motion</c> values), so
/// fast states are seen too. With <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> the UI kit and the chat are captured in English and Arabic, light and dark.
/// </summary>
public sealed class MotionTests(AssistantServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AssistantServerFixture>(fixture, playwright), IClassFixture<AssistantServerFixture>
{
    /// <summary>These tests check the full animations (and emulate reduced motion where they check the reduced versions).</summary>
    protected override ReducedMotion Motion => ReducedMotion.NoPreference;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private static readonly string[] Ids = ["A1", "A2", "A3", "A4", "A5", "A6", "B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8", "B9"];

    private const string RecorderScript = """
        () => {
            window.__ciMotions = [];
            const note = n => {
                if (n.nodeType !== 1) return;
                for (const e of [n, ...n.querySelectorAll('[data-motion]')]) {
                    const m = e.getAttribute('data-motion');
                    if (m && !window.__ciMotions.includes(m)) window.__ciMotions.push(m);
                }
            };
            new MutationObserver(records => { for (const r of records) r.addedNodes.forEach(note); })
                .observe(document.body, { childList: true, subtree: true });
        }
        """;

    private Task RecordAsync() => Page.EvaluateAsync(RecorderScript);

    private Task<string[]> RecordedAsync() => Page.EvaluateAsync<string[]>("() => window.__ciMotions");

    private Task<string> AnimationAsync(ILocator element) => element.EvaluateAsync<string>("e => getComputedStyle(e).animationName");

    private async Task ShootAsync(string name, Func<string, ILocator?> element)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        // Everything running (also what was off-screen and paused), the sticky top bar out of the way of tall element shots.
        await Page.EvaluateAsync("""
            () => {
                document.querySelectorAll('[data-offscreen]').forEach(e => e.removeAttribute('data-offscreen'));
                const bar = document.querySelector('.ci-shell-topbar, header');
                if (bar) bar.style.visibility = 'hidden';
            }
            """);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(1500);
            var path = Path.Combine(directory, $"{name}-{theme}.png");
            if (element(theme) is { } locator) await locator.ScreenshotAsync(new() { Path = path, Animations = ScreenshotAnimations.Allow });
            else await Page.ScreenshotAsync(new() { Path = path, Animations = ScreenshotAnimations.Allow });
        }
    }

    private async Task AskAsync(string question)
    {
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
    }

    [Fact]
    public async Task The_ui_kit_shows_every_animation_with_its_meaning_and_its_reduced_version()
    {
        await Page.SetViewportSizeAsync(1300, 1000);
        await GotoAsync("/ui-kit");
        var dark = Page.GetByTestId("ui-kit-pane").GetByTestId("kit-motion");
        await Expect(dark).ToBeVisibleAsync();
        foreach (var id in Ids)
            await Expect(dark.Locator($"[data-motion-id={id}]")).ToHaveCountAsync(2);
        var live = dark.Locator("[data-reduced=false]");
        var reduced = dark.Locator("[data-reduced=true]");

        // Live versions run their animation; reduced ones run the gallery's reduced version or stand still.
        Assert.Equal("ci-scan", await AnimationAsync(live.Locator("[data-motion-id=A1] [data-testid=kit-a1] .k1")));
        Assert.Equal("ci-scan-r", await AnimationAsync(reduced.Locator("[data-motion-id=A1] [data-testid=kit-a1] .k1")));
        Assert.Equal("ci-sweep", await AnimationAsync(live.Locator("[data-motion-id=A2] svg .k").First));
        Assert.Equal("none", await AnimationAsync(reduced.Locator("[data-motion-id=A2] svg .k").First));
        // The busy button in the reduced column follows its reduced wrapper too.
        Assert.Equal("none", await AnimationAsync(reduced.Locator("[data-motion-id=A2] button .k")));
        Assert.Equal("ci-breathe-o", await AnimationAsync(reduced.Locator("[data-motion-id=A3] .ci-mo-d").First));
        Assert.Equal("none", await reduced.Locator("[data-motion-id=A4] .anim").First.EvaluateAsync<string>("e => getComputedStyle(e).display"));
        Assert.Equal("none", await reduced.Locator("[data-motion-id=A5] .anim").First.EvaluateAsync<string>("e => getComputedStyle(e).display"));
        Assert.Equal("ci-thinking", await AnimationAsync(live.Locator("[data-motion-id=B1] .ci-thinking")));
        Assert.Equal("none", await AnimationAsync(reduced.Locator("[data-motion-id=B1] .ci-thinking")));
        Assert.Equal("ci-sheen", await live.Locator("[data-motion-id=B5] .ci-skeleton-line").First.EvaluateAsync<string>("e => getComputedStyle(e, '::after').animationName"));
        Assert.Equal("ci-typing", await AnimationAsync(live.Locator("[data-motion-id=B6] .ln").First));
        Assert.Equal("none", await AnimationAsync(reduced.Locator("[data-motion-id=B6] .ln").First));
        Assert.Contains("ci-aura-spin", await live.Locator("[data-motion-id=B9] .ci-aura").EvaluateAsync<string>("e => getComputedStyle(e, '::before').animationName"));
        // The progress shows the value: the frame is drawn to 64 % of its length.
        Assert.Equal("64px, 200px", await live.Locator("[data-motion-id=B8] [role=progressbar] .k").First.EvaluateAsync<string>("e => getComputedStyle(e).strokeDasharray"));

        await ShootAsync("kit-motion-en", theme => Page.GetByTestId("ui-kit-pane").GetByTestId("kit-motion"));

        // The system asks for reduced motion: the live column turns into the reduced versions as well.
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await Expect(Page.Locator("html")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bci-rm\b"));
        Assert.Equal("ci-scan-r", await AnimationAsync(live.Locator("[data-motion-id=A1] [data-testid=kit-a1] .k1")));
        Assert.Equal("none", await live.Locator("[data-motion-id=A4] .anim").First.EvaluateAsync<string>("e => getComputedStyle(e).display"));
        Assert.Equal("none", await AnimationAsync(live.Locator("[data-motion-id=B1] .ci-thinking")));
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });
        await Expect(Page.Locator("html")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bci-rm\b"));

        // Arabic: right to left; the marks are never mirrored, the graph and the shimmer follow the reading direction.
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fui-kit");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        Assert.Equal("none", await dark.Locator("[data-motion-id=A1] [data-testid=kit-a1] svg").First.EvaluateAsync<string>("e => getComputedStyle(e).transform"));
        Assert.Equal("reverse", await live.Locator("[data-motion-id=B1] .ci-thinking").EvaluateAsync<string>("e => getComputedStyle(e).animationDirection"));
        Assert.StartsWith("matrix(-1", await live.Locator("[data-motion-id=B3] svg").EvaluateAsync<string>("e => getComputedStyle(e).transform"), StringComparison.Ordinal);
        await ShootAsync("kit-motion-ar", theme => Page.GetByTestId("ui-kit-pane").GetByTestId("kit-motion"));
        await Page.SetViewportSizeAsync(390, 844);
        var wide = await Page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll('[data-testid=kit-motion] *')].filter(e => e.getBoundingClientRect().right > window.innerWidth + 1)
                .slice(0, 8).map(e => e.tagName + '.' + String(e.className && e.className.baseVal !== undefined ? e.className.baseVal : e.className).split(' ').slice(0, 3).join('.'))
            """);
        Assert.True(wide.Length == 0, "the motion catalogue is wider than 390 px: " + string.Join(", ", wide));
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Off_screen_animations_pause_and_resume_when_scrolled_into_view()
    {
        await Page.SetViewportSizeAsync(1300, 700);
        await GotoAsync("/ui-kit");
        var scan = Page.GetByTestId("ui-kit-pane").GetByTestId("kit-motion").Locator("[data-reduced=false] [data-testid=kit-a1]");
        await Expect(scan).ToHaveAttributeAsync("data-offscreen", "");
        Assert.Equal("paused", await scan.Locator(".k1").EvaluateAsync<string>("e => getComputedStyle(e).animationPlayState"));
        await scan.ScrollIntoViewIfNeededAsync();
        await Expect(scan).Not.ToHaveAttributeAsync("data-offscreen", "");
        Assert.Equal("running", await scan.Locator(".k1").EvaluateAsync<string>("e => getComputedStyle(e).animationPlayState"));
    }

    [Fact]
    public async Task Each_chat_state_shows_its_animation_with_the_phase_in_words()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/chat");
        await RecordAsync();
        // A general answer streamed slowly: the answer starts (A5), the typing indicator waits for the words (B6), then the caret (B4).
        await AskAsync("A slow question about monads");
        var answer = Page.GetByTestId("chat-answer").Last;
        await Expect(answer.GetByTestId("chat-answer-body").Locator(".ci-caret")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(answer.GetByTestId("chat-answer-start")).ToBeVisibleAsync();
        await ShootAsync("chat-streaming-en", _ => answer);
        await Expect(Page.GetByTestId("chat-model-chip-typing")).ToBeAttachedAsync();
        await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 40_000 });
        // Done: the still assistant mark, no caret.
        await Expect(answer.Locator(".ci-caret")).ToHaveCountAsync(0);
        await Expect(answer.Locator("[data-motion=spark-morph]")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("chat-model-chip-typing")).ToHaveCountAsync(0);
        var seen = await RecordedAsync();
        Assert.Contains("spark-morph", seen);
        Assert.Contains("typing", seen);
        Assert.Contains("stream-caret", seen);

        // With the projects: the search (B2) runs before the answer.
        await Page.GetByTestId("chat-new").ClickAsync();
        await RecordAsync();
        var projects = Page.GetByTestId("chat-toggle-projects");
        if (await projects.GetAttributeAsync("aria-pressed") == "false") await projects.ClickAsync();
        await AskAsync("slow: describe the order tables");
        answer = Page.GetByTestId("chat-answer").Last;
        await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 40_000 });
        Assert.Contains("sources", await RecordedAsync());

        // A thinking model with Think on: "Thinking" shimmers (B1).
        await Page.GetByTestId("chat-new").ClickAsync();
        await ChooseModelAsync(FakeChatBackend.Thinker);
        var think = Page.GetByTestId("chat-toggle-reasoning");
        if (await think.GetAttributeAsync("aria-pressed") == "false") await think.ClickAsync();
        await RecordAsync();
        await AskAsync("How many classes are there?");
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 40_000 });
        Assert.Contains("thinking", await RecordedAsync());
        await think.ClickAsync();
        await ChooseModelAsync("");

        if (Screenshots is not null)
        {
            await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fchat");
            await WaitForInteractiveAsync();
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
            await AskAsync("سؤال slow عن الطلبات");
            answer = Page.GetByTestId("chat-answer").Last;
            await Expect(answer.GetByTestId("chat-answer-body").Locator(".ci-caret")).ToBeVisibleAsync(new() { Timeout = 20_000 });
            await ShootAsync("chat-streaming-ar", _ => answer);
            await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 40_000 });
            await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2Fchat");
            await WaitForInteractiveAsync();
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_logs_live_tail_breathes_and_the_observability_export_says_it_is_live_or_failing()
    {
        await GotoAsync("/admin/logs");
        await Expect(Page.GetByTestId("logs-live")).ToHaveCountAsync(0);
        await Page.GetByTestId("logs-tail").ClickAsync();
        var live = Page.GetByTestId("logs-live");
        await Expect(live).ToHaveAttributeAsync("data-motion", "breathe");
        await Expect(live).ToHaveAttributeAsync("data-state", "live");
        await Expect(live).ToContainTextAsync("Live tail");
        await Page.GetByTestId("logs-tail").ClickAsync();
        await Expect(live).ToHaveCountAsync(0);

        await GotoAsync("/admin/observability");
        var state = Page.GetByTestId("obs-export-state");
        await Expect(state).ToBeVisibleAsync();
        // Not exporting here: a still status chip; while it exports without errors it is the breathing mark (A3).
        var motion = await state.GetAttributeAsync("data-motion");
        Assert.True(motion is null or "breathe", $"unexpected export state {motion}");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_sign_in_form_turns_its_button_busy_until_the_next_page_arrives()
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Page.Locator("#userName").FillAsync(AppServer.AdminUser);
        await Page.Locator("#password").FillAsync("not-the-password");
        // The post is answered with 204 No Content, so the browser stays on this page and shows what the user sees until the next page
        // arrives. (A hidden frame as the form's target raced: when its response arrived before the next navigation, the sign-in page's
        // frame-ancestors 'none' blocked it and the browser reported an error.)
        await Page.RouteAsync("**/account/login", route => route.Request.Method == "POST" ? route.FulfillAsync(new() { Status = 204 }) : route.ContinueAsync());
        var submit = Page.Locator(".ci-auth-card form button[type=submit]").First;
        await Expect(submit).Not.ToHaveAttributeAsync("aria-busy", "true");
        await submit.ClickAsync();
        await Expect(submit).ToHaveAttributeAsync("aria-busy", "true");
        await Expect(submit.Locator("[data-motion=frame-sweep]")).ToBeAttachedAsync();
        Assert.Contains("is-mono", await submit.Locator("[data-motion=frame-sweep]").GetAttributeAsync("class"));
        // The next page has a fresh, idle button.
        await Page.UnrouteAllAsync();
        await Page.GotoAsync("/account/login");
        await Expect(Page.Locator(".ci-auth-card form button[type=submit]").First).Not.ToHaveAttributeAsync("aria-busy", "true");
    }

    [Fact]
    public async Task Pages_show_the_index_scan_and_data_views_the_skeleton_while_they_load()
    {
        await GotoAsync("/");
        await RecordAsync();
        // Client-side navigation (no prerendering): each page renders its loading state first.
        await Page.EvaluateAsync("() => Blazor.navigateTo('/projects/shop')");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Shop system", Level = 1 })).ToBeVisibleAsync();
        await WaitForLoadedAsync();
        Assert.Contains("index-scan", await RecordedAsync());

        await RecordAsync();
        await Page.EvaluateAsync("() => Blazor.navigateTo('/monitoring/search')");
        await Expect(Page.GetByTestId("search-quality-kpis")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await WaitForLoadedAsync();
        var reports = await RecordedAsync();
        Assert.Contains("skeleton", reports);
        Assert.DoesNotContain("index-scan", reports);

        // A project in watch mode would breathe; the System monitor's live view breathes while samples arrive.
        await GotoAsync("/monitoring/system");
        var live = Page.GetByTestId("monitor-live");
        if (await live.CountAsync() > 0) await Expect(live).ToHaveAttributeAsync("data-motion", "breathe");
        await AssertHealthyAsync();
    }
}
