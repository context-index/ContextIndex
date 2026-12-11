// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Showcase.Docs;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Fixes of the accessibility audit (docs/ACCESSIBILITY-AUDIT.md) that a component test can hold: the contrast of the design
/// tokens of the light theme and of the dark stand-in (WCAG 1.4.3 text, 1.4.11 non-text: control borders and focus indicators), the ARIA
/// list of <see cref="BarList"/> (WCAG 1.3.1: a list owns list items only) and the underline of links inside running text (WCAG 1.4.1). The browser-level checks are the end-to-end
/// <c>AccessibilityTests</c> (axe-core on every page, in English and Arabic, light and dark).
/// </summary>
public sealed partial class AccessibilityMarkupTests : IAsyncDisposable
{
    private static readonly string CssRoot = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "wwwroot", "css");
    private readonly BunitContext context = TestHost.Create();

    public AccessibilityMarkupTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    /// <summary>The surfaces text and controls sit on in the light theme.</summary>
    public static TheoryData<string> Surfaces => new() { "--ci-surface", "--ci-bg", "--ci-sidebar", "--ci-surface-2", "--ci-surface-3", "--ci-hover", "--ci-selected", "--ci-inset" };

    public static TheoryData<string, string> TextOnSurfaces => Pairs(
        ["--ci-text", "--ci-text-2", "--ci-text-muted", "--ci-text-dim", "--ci-accent-text", "--ci-accent-2-text", "--ci-success-text", "--ci-info-text",
         "--ci-warning-text", "--ci-error-text", "--ci-neutral-text", "--ci-line-number"]);

    public static TheoryData<string, string> NonTextOnSurfaces => Pairs(["--ci-control-border", "--ci-border-focus", "--ci-accent"]);

    private static TheoryData<string, string> Pairs(string[] foregrounds)
    {
        var data = new TheoryData<string, string>();
        foreach (var foreground in foregrounds)
        foreach (var surface in Surfaces)
            data.Add(foreground, surface);
        return data;
    }

    /// <summary>
    /// The drawer of narrow windows is handled by js/ci.js (the page behind it is inert, the focus moves into the menu and back; the browser
    /// check is <c>AccessibilityKeyboardTests</c>): the shell tells it every change, and only a change.
    /// </summary>
    [Fact]
    public void The_app_shell_tells_the_script_when_the_menu_opens_and_closes()
    {
        var cut = context.Render<AppShell>();
        Assert.Empty(context.JSInterop.Invocations["ci.shell.drawer"]);
        cut.Render(p => p.Add(s => s.DrawerOpen, true));
        cut.Render(p => p.Add(s => s.NavCollapsed, true));
        cut.Render(p => p.Add(s => s.DrawerOpen, false));
        Assert.Equal([true, false], context.JSInterop.Invocations["ci.shell.drawer"].Select(i => (bool)i.Arguments[0]!));
    }

    /// <summary>WCAG 2.4.3: when the save bar leaves the page, the focus that was on its button is given back (js/ci.js, form.restoreFocus).</summary>
    [Fact]
    public void A_save_bar_that_leaves_the_page_gives_the_focus_back()
    {
        var cut = context.Render<SettingsSaveBar>(p => p.Add(b => b.UiId, "test.save-bar").Add(b => b.Save, () => { }).Add(b => b.Discard, () => { }));
        Assert.Empty(context.JSInterop.Invocations["ci.form.restoreFocus"]);
        cut.Render(p => p.Add(b => b.Dirty, true));
        Assert.Empty(context.JSInterop.Invocations["ci.form.restoreFocus"]);
        cut.Render(p => p.Add(b => b.Dirty, false));
        Assert.Single(context.JSInterop.Invocations["ci.form.restoreFocus"]);
    }

    [Theory]
    [MemberData(nameof(TextOnSurfaces))]
    public void Text_tokens_reach_4_5_to_1_on_every_surface(string text, string surface)
    {
        var ratio = Contrast(Token(text), Token(surface));
        Assert.True(ratio >= 4.5, $"{text} on {surface}: {ratio:0.00}:1 (WCAG 1.4.3 needs 4.5:1)");
    }

    /// <summary>Form control borders, the focus indicator (--ci-border-focus, 2.57:1 before the audit) and the accent outline: 3:1 (WCAG 1.4.11).</summary>
    [Theory]
    [MemberData(nameof(NonTextOnSurfaces))]
    public void Control_borders_and_focus_indicators_reach_3_to_1_on_every_surface(string token, string surface)
    {
        var ratio = Contrast(Token(token), Token(surface));
        Assert.True(ratio >= 3, $"{token} on {surface}: {ratio:0.00}:1 (WCAG 1.4.11 needs 3:1)");
    }

    /// <summary>Every opaque background of the dark theme a control or a focus indicator can be drawn on.</summary>
    private static readonly string[] DarkSurfaces =
    [
        "--ci-bg", "--ci-sidebar", "--ci-surface", "--ci-surface-2", "--ci-surface-3", "--ci-inset", "--ci-hover", "--ci-selected", "--ci-track",
        "--ci-hero-bg", "--ci-code-bg", "--ci-accent-soft", "--ci-accent-2-soft", "--ci-success-soft", "--ci-info-soft", "--ci-warning-soft",
        "--ci-error-soft", "--ci-neutral-soft",
    ];

    /// <summary>
    /// The dark theme is the Dark Mode plugin's; the in-repository stand-in carries its tokens (the end-to-end audit offers it). Its control
    /// borders and focus indicator reach 3:1 on every dark background (audit finding F-12).
    /// </summary>
    [Theory]
    [InlineData("--ci-border-focus")]
    [InlineData("--ci-control-border")]
    [InlineData("--ci-control-border-hover")]
    public void Dark_theme_control_borders_and_focus_indicators_reach_3_to_1_on_every_surface(string token)
    {
        var dark = DocsDarkModePlugin.Tokens;
        foreach (var surface in DarkSurfaces)
        {
            var ratio = Contrast(dark[token], dark[surface]);
            Assert.True(ratio >= 3, $"{token} on {surface}: {ratio:0.00}:1 (WCAG 1.4.11 needs 3:1)");
        }
    }

    [Fact]
    public void Text_on_the_accent_reaches_4_5_to_1()
    {
        Assert.True(Contrast(Token("--ci-on-accent"), Token("--ci-accent")) >= 4.5);
        Assert.True(Contrast(Token("--ci-on-accent"), Token("--ci-accent-hover")) >= 4.5);
    }

    [Fact]
    public void Bar_list_holds_only_list_items_and_keeps_its_notes_outside_the_list()
    {
        var bars = Enumerable.Range(1, 14).Select(i => new BarList.Bar("tool-" + i, i * 10L)).ToList();
        var cut = context.Render<BarList>(p => p.Add(c => c.Items, bars).Add(c => c.Title, "MCP tool calls").Add(c => c.MaxItems, 12));

        var list = One(cut, "[role=list]");
        Assert.Equal("MCP tool calls", list.GetAttribute("aria-label"));
        Assert.Equal(12, list.Children.Length);
        Assert.All(list.Children, child => Assert.Equal("listitem", child.GetAttribute("role")));
        // "2 more" is a note next to the list, not an element of it.
        var more = One(cut, ".ci-bars > p");
        Assert.Contains("2", more.TextContent, StringComparison.Ordinal);
        Assert.Null(more.Closest("[role=list]"));
    }

    [Fact]
    public void Empty_bar_list_is_a_plain_note_and_no_empty_list()
    {
        var cut = context.Render<BarList>(p => p.Add(c => c.Items, []).Add(c => c.Title, "Status codes"));

        Assert.Empty(All(cut, "[role=list]"));
        Assert.Empty(All(cut, "[aria-label]"));
        Assert.Equal("No data.", One(cut, ".ci-bars > p").TextContent.Trim());
    }

    [Fact]
    public void Links_inside_running_text_are_underlined()
    {
        var css = File.ReadAllText(Path.Combine(CssRoot, "utilities.css"));
        var rule = LinkRule().Match(css);
        Assert.True(rule.Success, "utilities.css underlines .ci-link and links inside paragraphs, hints and callouts.");
        Assert.Contains("text-decoration: underline", rule.Value, StringComparison.Ordinal);
        Assert.Contains(":is(p, .ci-help, .ci-callout-body, .ci-field-error) a", rule.Value, StringComparison.Ordinal);
    }

    /// <summary>WCAG 1.4.10: a status chip's text wraps in a narrow box instead of widening the page (the plugin page at 320 CSS pixels).</summary>
    [Fact]
    public void Status_chip_text_wraps_in_a_narrow_box()
    {
        var css = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "UI", "StatusChip.razor.css"));
        var text = Regex.Match(css, @"\.ci-status-line > span:last-child \{([^}]*)\}");
        Assert.True(text.Success, "StatusChip.razor.css styles the text of the status line.");
        Assert.Contains("white-space: normal", text.Groups[1].Value, StringComparison.Ordinal);
        Assert.Contains("min-width: 0", text.Groups[1].Value, StringComparison.Ordinal);
    }

    private static string Token(string name)
    {
        var tokens = File.ReadAllText(Path.Combine(CssRoot, "tokens.css"));
        var block = tokens[..tokens.IndexOf(":root {", tokens.IndexOf("[data-theme=\"light\"]", StringComparison.Ordinal), StringComparison.Ordinal)];
        var match = Regex.Match(block, Regex.Escape(name) + @":\s*(#[0-9A-Fa-f]{6});");
        Assert.True(match.Success, $"{name} is a hexadecimal colour of the light theme in tokens.css.");
        return match.Groups[1].Value;
    }

    private static double Contrast(string foreground, string background)
    {
        static double Luminance(string hex)
        {
            double Channel(int i)
            {
                var c = Convert.ToInt32(hex.Substring(1 + i * 2, 2), 16) / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(0) + 0.7152 * Channel(1) + 0.0722 * Channel(2);
        }
        var (a, b) = (Luminance(foreground), Luminance(background));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    [GeneratedRegex(@"\.ci-link,\s*\n:is\(p[^{]*\{[^}]*\}")]
    private static partial Regex LinkRule();

    public ValueTask DisposeAsync() => context.DisposeAsync();
}
