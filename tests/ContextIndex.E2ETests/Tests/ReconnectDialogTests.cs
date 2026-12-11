// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Web;
using ContextIndex.Web.Localization;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The reconnection dialog (ReconnectModal, docs/design-system.md#reconnection) with the server out of reach: the browser's route
/// drops the circuit's WebSocket and refuses every new connection (negotiation and WebSocket), as when the server is stopped. The
/// dialog opens, is readable in the dark and the light theme (also after a theme change while the server is unreachable, which needs
/// no server), speaks the UI language (English and Arabic, right to left) with the countdown in the right plural form, shows the
/// actions of a failed reconnection, and goes away once the server can be reached again.
/// </summary>
public sealed class ReconnectDialogTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private volatile bool serverUnreachable;
    private IWebSocketRoute? circuit;

    private static string Text(string key, string code) => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private ILocator Modal => Page.Locator("#components-reconnect-modal");

    /// <summary>Routes the circuit's connections through the test: passed to the server, or refused while it is "unreachable".</summary>
    private async Task RouteCircuitAsync()
    {
        await Page.RouteWebSocketAsync(new Regex("/_blazor"), async ws =>
        {
            if (serverUnreachable)
            {
                await ws.CloseAsync(new() { Code = 1011, Reason = "test: server unreachable" });
                return;
            }
            circuit = ws;
            ws.ConnectToServer();
        });
        await Page.RouteAsync(new Regex("/_blazor/negotiate"), route => serverUnreachable ? route.AbortAsync("connectionrefused") : route.ContinueAsync());
        // The dropped and refused connections are reported by Blazor on the console and as failed requests.
        AllowConsoleError("WebSocket|connection|reconnect|negotiat|Failed to (start|complete)|ERR_CONNECTION_REFUSED|Error: ");
        AllowFailedRequest("_blazor");
    }

    private async Task OpenAsync(string culture)
    {
        await RouteCircuitAsync();
        await Page.GotoAsync($"/culture/set?culture={culture}&returnUrl={Uri.EscapeDataString("/")}");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", culture);
        await EventuallyAsync(() => Task.FromResult(circuit is not null), found => found, "the circuit's WebSocket");
        // Not shown while connected.
        await Expect(Modal).Not.ToHaveAttributeAsync("open", new Regex(".*"));
        await Expect(Modal).ToBeHiddenAsync();
    }

    private async Task LoseConnectionAsync()
    {
        serverUnreachable = true;
        await circuit!.CloseAsync(new() { Code = 1011, Reason = "test: connection lost" });
        await Expect(Modal).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(Modal).ToHaveAttributeAsync("open", "");
    }

    private async Task SetThemeAsync(string theme)
    {
        // The toggle's own function (js/ci.js): no server round trip, so it works while the connection is down.
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
    }

    /// <summary>WCAG contrast of the title, the message and every visible button against what they are drawn on.</summary>
    private async Task<JsonElement> ContrastAsync() => await Modal.EvaluateAsync<JsonElement>("""
        d => {
            const rgb = c => (c.match(/[\d.]+/g) || []).slice(0, 3).map(Number);
            const lum = c => { const [r, g, b] = rgb(c).map(v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
            const ratio = (a, b) => { const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); };
            const bg = getComputedStyle(d).backgroundColor;
            const buttons = [...d.querySelectorAll('[data-reconnect-action]')].filter(b => !b.hidden)
                .map(b => ratio(getComputedStyle(b).color, getComputedStyle(b).backgroundColor === 'rgba(0, 0, 0, 0)' ? bg : getComputedStyle(b).backgroundColor));
            return {
                background: bg,
                backgroundLuminance: lum(bg),
                title: ratio(getComputedStyle(d.querySelector('.ci-reconnect-title')).color, bg),
                message: ratio(getComputedStyle(d.querySelector('.ci-reconnect-message')).color, bg),
                buttons: buttons.length ? Math.min(...buttons) : 21,
                direction: getComputedStyle(d).direction,
            };
        }
        """);

    private async Task AssertReadableAsync(string theme, string direction)
    {
        var contrast = await ContrastAsync();
        var luminance = contrast.GetProperty("backgroundLuminance").GetDouble();
        // The dialog is drawn in the theme in effect (never white on dark): without the Dark Mode plugin a dark request shows the light theme.
        Assert.True(Themes.Effective(theme) == "dark" ? luminance < 0.05 : luminance > 0.8, $"{theme}: background {contrast}");
        Assert.True(contrast.GetProperty("title").GetDouble() >= 4.5, $"{theme}: title contrast {contrast}");
        Assert.True(contrast.GetProperty("message").GetDouble() >= 4.5, $"{theme}: message contrast {contrast}");
        Assert.True(contrast.GetProperty("buttons").GetDouble() >= 4.5, $"{theme}: button contrast {contrast}");
        Assert.Equal(direction, contrast.GetProperty("direction").GetString());
    }

    private async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, name + ".png") });
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task The_dialog_is_readable_in_both_themes_localized_and_goes_away_when_the_server_is_back(string code, string direction)
    {
        await OpenAsync(code);
        await SetThemeAsync("dark");
        await LoseConnectionAsync();

        // Named by its title, in the UI language.
        await Expect(Page.GetByRole(AriaRole.Dialog, new() { Name = Text("ReconnectTitle", code) })).ToBeVisibleAsync();
        await Expect(Modal.Locator("#ci-reconnect-title")).ToHaveTextAsync(Text("ReconnectTitle", code), new() { UseInnerText = true });
        // The framework retries at once ten times, then every 5 seconds: the countdown in the plural form of the number.
        var countdowns = Enumerable.Range(1, 5)
            .Select(n => PluralFormat.Format(UiLanguages.FormattingCulture(code), code, Text("ReconnectRetrying", code), n)).ToList();
        var message = Modal.Locator("#ci-reconnect-message");
        await Expect(message).ToHaveTextAsync(new Regex("^(" + string.Join("|", countdowns.Select(Regex.Escape)) + ")$"), new() { Timeout = 30_000, UseInnerText = true });
        await Expect(Modal).ToHaveAttributeAsync("data-state", "retrying");
        await Expect(Modal.Locator("[data-reconnect-action]:visible")).ToHaveCountAsync(0);
        // Escape does not close it: the connection is not back.
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Modal).ToHaveAttributeAsync("open", "");

        await AssertReadableAsync("dark", direction);
        await ShootAsync($"reconnect-{code}-dark");
        // A theme change while the server is unreachable applies to the dialog at once.
        await SetThemeAsync("light");
        await AssertReadableAsync("light", direction);
        await ShootAsync($"reconnect-{code}-light");

        // The server is back: the next attempt reconnects, the dialog closes and the page works again.
        serverUnreachable = false;
        await Expect(Modal).ToBeHiddenAsync(new() { Timeout = 20_000 });
        await Expect(Modal).Not.ToHaveAttributeAsync("open", new Regex(".*"));
        await Expect(Page.Locator("#ci-interactive")).ToHaveAttributeAsync("data-interactive", "true");
        await Page.GetByTestId("side-nav").Locator("a[href='/projects']").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("Projects", code), Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    /// <summary>
    /// The framework gives up after 30 attempts (about six minutes: ten at once, ten 5 seconds apart, ten 30 seconds apart) and reports
    /// "failed". The page's clock is fast-forwarded over the waits between the attempts (the attempts themselves are real and refused);
    /// the Retry button then uses the framework's real reconnection.
    /// </summary>
    [Theory]
    [InlineData("en", "ltr", "dark")]
    [InlineData("ar", "rtl", "light")]
    public async Task A_failed_reconnection_offers_retry_and_reload_and_retry_reconnects(string code, string direction, string theme)
    {
        await Page.Clock.InstallAsync();
        await OpenAsync(code);
        await SetThemeAsync(theme);
        await LoseConnectionAsync();
        await EventuallyAsync(async () =>
        {
            await Page.Clock.RunForAsync(31_000);
            return await Modal.GetAttributeAsync("data-state");
        }, state => state == "failed", "the framework to give up reconnecting", 90_000);

        await Expect(Modal).ToHaveAttributeAsync("data-state", "failed");
        await Expect(Page.GetByRole(AriaRole.Dialog, new() { Name = Text("ReconnectUnavailableTitle", code) })).ToBeVisibleAsync();
        await Expect(Modal.Locator("#ci-reconnect-message")).ToHaveTextAsync(Text("ReconnectFailed", code), new() { UseInnerText = true });
        var retry = Modal.GetByRole(AriaRole.Button, new() { Name = Text("ReconnectRetry", code), Exact = true });
        var reload = Modal.GetByRole(AriaRole.Button, new() { Name = Text("ReconnectReloadPage", code), Exact = true });
        await Expect(retry).ToBeVisibleAsync();
        await Expect(reload).ToBeVisibleAsync();
        await Expect(Modal.GetByRole(AriaRole.Button, new() { Name = Text("ReconnectResume", code), Exact = true })).ToBeHiddenAsync();
        // The focus moves to the main action, and the new state is announced.
        await Expect(retry).ToBeFocusedAsync();
        await Expect(Modal.GetByTestId("reconnect-live")).ToContainTextAsync(Text("ReconnectFailed", code));
        await AssertReadableAsync(theme, direction);
        // In right-to-left pages the main action is on the left end (the start of the row is on the right).
        var order = await Modal.Locator(".ci-reconnect-foot").EvaluateAsync<double[]>(
            "f => [...f.querySelectorAll('[data-reconnect-action]')].filter(b => !b.hidden).map(b => b.getBoundingClientRect().left)");
        Assert.Equal(2, order.Length);
        Assert.True(direction == "rtl" ? order[1] < order[0] : order[1] > order[0], string.Join(", ", order));
        await ShootAsync($"reconnect-failed-{code}-{theme}");

        // Retry while the server is still unreachable: back to "failed".
        await retry.ClickAsync();
        await Expect(Modal).ToHaveAttributeAsync("data-state", "failed", new() { Timeout = 20_000 });
        // Retry once it is reachable: reconnected, the dialog closes.
        serverUnreachable = false;
        await retry.ClickAsync();
        await Expect(Modal).ToBeHiddenAsync(new() { Timeout = 20_000 });
        await Expect(Page.Locator("#ci-interactive")).ToHaveAttributeAsync("data-interactive", "true");
        await Page.GetByTestId("side-nav").Locator("a[href='/projects']").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("Projects", code), Level = 1 })).ToBeVisibleAsync();
    }
}
