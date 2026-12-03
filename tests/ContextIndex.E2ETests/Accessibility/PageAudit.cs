// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Showcase.Docs;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Accessibility;

/// <summary>
/// Everything the audit checks on one view of a page: axe in the light and the dark theme, reflow at 200 % and 400 % zoom, and that nothing
/// keeps moving while reduced motion is asked for (the browser tests ask for it). The dark theme is the Dark Mode plugin's; the host sees
/// the in-repository documentation stand-in with the same colour tokens (<see cref="DocsDarkModePlugin"/>), and the browser asks for a dark
/// colour scheme, which switches to it as on a user's machine.
/// </summary>
public static class PageAudit
{
    public static readonly IReadOnlyList<string> Themes = ["light", "dark"];

    /// <summary>A 1280 x 1024 window at 200 % (WCAG 1.4.4) and at 400 % zoom (WCAG 1.4.10), in CSS pixels.</summary>
    private static readonly (string Zoom, int Width, int Height)[] Zooms = [("200 %", 640, 512), ("400 %", 320, 640)];

    /// <summary>Offers the stand-ins to a host: the Dark Mode theme and an example plugin with a page, cards and settings.</summary>
    public static void OfferPluginUi(IServiceCollection services)
    {
        DocsUiPlugin.Register(services);
        DocsUiPlugin.Enabled = true;
        DocsDarkModePlugin.Enabled = true;
    }

    /// <summary>
    /// Audits what the page shows now under <paramref name="name"/> (a route template, a tab or a popup) and adds every problem to
    /// <paramref name="problems"/>. The page is left in the light theme at its former size.
    /// </summary>
    public static async Task CheckAsync(IPage page, string name, string language, List<string> problems, bool reflow = true)
    {
        foreach (var theme in Themes)
        {
            await SetThemeAsync(page, theme);
            var findings = await AxeAudit.RunAsync(page);
            AxeAudit.Save(name, language, theme, findings);
            var fresh = AxeAudit.NewBlocking(findings, name, language, theme);
            if (fresh.Count > 0) problems.Add(AxeAudit.Describe(name, language, theme, fresh));
        }
        await SetThemeAsync(page, "light");

        var moving = await page.EvaluateAsync<string[]>(EndlessMovement);
        if (moving.Length > 0) problems.Add($"{name} ({language}): moves although reduced motion is asked for: {string.Join(", ", moving)}");

        if (!reflow || page.ViewportSize is not { } size) return;
        foreach (var (zoom, width, height) in Zooms)
        {
            await page.SetViewportSizeAsync(width, height);
            await SettleAsync(page);
            var overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
            if (overflow > 1)
                problems.Add($"{name} ({language}) scrolls sideways at {zoom} zoom (+{overflow} px: {await page.EvaluateAsync<string>(WidestElement)})");
        }
        await page.SetViewportSizeAsync(size.Width, size.Height);
        await SettleAsync(page);
    }

    private static async Task SetThemeAsync(IPage page, string theme)
    {
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = theme == "dark" ? ColorScheme.Dark : ColorScheme.Light });
        await Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", theme);
        await SettleAsync(page);
    }

    /// <summary>Two animation frames: styles and layout have followed the change.</summary>
    private static Task SettleAsync(IPage page) => page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(true))))");

    /// <summary>Endless animations that move or scale a box (opacity-only pulses are the reduced versions of css/motion.css).</summary>
    private const string EndlessMovement = """
        () => document.getAnimations()
            .filter(a => a.playState === 'running' && a.effect && a.effect.getTiming().iterations === Infinity && a.effect.getComputedTiming().duration > 100)
            .filter(a => a.effect.getKeyframes().some(k => ['transform', 'translate', 'rotate', 'scale', 'left', 'top', 'insetInlineStart'].some(p => p in k)))
            .map(a => `${a.animationName || 'animation'} on ${a.effect.target?.tagName?.toLowerCase()}.${[...(a.effect.target?.classList || [])].slice(0, 2).join('.')}`)
        """;

    /// <summary>The innermost elements that reach past the window's edge (for the failure message of the reflow checks).</summary>
    public const string WidestElement = """
        () => {
          const width = window.innerWidth, rtl = document.documentElement.dir === 'rtl';
          const beyond = e => { const r = e.getBoundingClientRect(); return r.width > 0 && (rtl ? r.left < -1 : r.right > width + 1); };
          // Inside a box that scrolls or clips sideways (a table's scroll box) an element may reach past the edge without widening the page.
          const clipped = e => { for (let n = e.parentElement; n && n !== document.body; n = n.parentElement) {
              if (['auto', 'scroll', 'hidden', 'clip'].includes(getComputedStyle(n).overflowX)) return true; } return false; };
          const out = [...document.querySelectorAll('body *')].filter(e => beyond(e) && !clipped(e) && ![...e.children].some(beyond));
          return out.slice(0, 3).map(e => {
            const named = e.closest('[data-ui-id], [data-testid]');
            const where = named ? ` in [${named.getAttribute('data-ui-id') || named.getAttribute('data-testid')}]` : '';
            return e.tagName.toLowerCase() + (e.classList.length ? '.' + [...e.classList].slice(0, 2).join('.') : '') + where;
          }).join(', ');
        }
        """;
}
