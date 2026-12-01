// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Resources;
using System.Text.Json;
using ContextIndex.Web.Components.Layout;
using ContextIndex.Web.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The reconnection dialog (<see cref="ReconnectModal"/>, docs/design-system.md#reconnection): the element blazor.web.js uses
/// instead of its default dialog, with every state's text in the UI language rendered into the page (the dialog must work while the
/// server is down), the countdown as one pattern per plural category, and the host page wiring.
/// </summary>
public sealed class ReconnectModalTests : IAsyncDisposable
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
    private static readonly string WebRoot = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web");
    private readonly BunitContext context = TestHost.Create();

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));

    private static string Text(string key, string code) => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private IRenderedComponent<ReconnectModal> Render(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(code);
        return context.Render<ReconnectModal>();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_state_is_rendered_in_the_ui_language(string code)
    {
        var cut = Render(code);
        var dialog = One(cut, "dialog#components-reconnect-modal");
        Assert.Equal("layout.reconnect-dialog", dialog.GetAttribute("data-ui-id"));
        Assert.Equal("reconnecting", dialog.GetAttribute("data-state"));
        Assert.Equal(code, dialog.GetAttribute("data-plural-lang"));
        Assert.True(dialog.HasAttribute("data-nosnippet"));
        // Named by its title and described by its message; a live region announces each state.
        Assert.Equal("ci-reconnect-title", dialog.GetAttribute("aria-labelledby"));
        Assert.Equal("ci-reconnect-message", dialog.GetAttribute("aria-describedby"));
        Assert.Equal("-1", dialog.GetAttribute("tabindex"));
        One(cut, "#ci-reconnect-title");
        One(cut, "#ci-reconnect-message");
        var live = One(cut, "[data-reconnect-live]");
        Assert.Equal("status", live.GetAttribute("role"));
        Assert.Equal("polite", live.GetAttribute("aria-live"));

        string For(string selector) => One(cut, selector).TextContent.Trim();
        Assert.Equal(Text("ReconnectTitle", code), For("#ci-reconnect-title [data-reconnect-for='reconnecting retrying']"));
        Assert.Equal(Text("ReconnectUnavailableTitle", code), For("#ci-reconnect-title [data-reconnect-for='failed']"));
        Assert.Equal(Text("ReconnectPausedTitle", code), For("#ci-reconnect-title [data-reconnect-for='paused resume-failed']"));
        Assert.Equal(Text("ReconnectReconnecting", code), For("#ci-reconnect-message [data-reconnect-for='reconnecting']"));
        Assert.Equal(Text("ReconnectFailed", code), For("#ci-reconnect-message [data-reconnect-for='failed']"));
        Assert.Equal(Text("ReconnectPaused", code), For("#ci-reconnect-message [data-reconnect-for='paused']"));
        Assert.Equal(Text("ReconnectResumeFailed", code), For("#ci-reconnect-message [data-reconnect-for='resume-failed']"));
        Assert.Equal(Text("ReconnectRetry", code), For("[data-reconnect-action=retry]"));
        Assert.Equal(Text("ReconnectResume", code), For("[data-reconnect-action=resume]"));
        Assert.Equal(Text("ReconnectReloadPage", code), For("[data-reconnect-action=reload]"));

        // Before the first state change only the "reconnecting" texts show; every other text and the actions are hidden.
        foreach (var element in All(cut, "[data-reconnect-for]"))
        {
            var reconnecting = element.GetAttribute("data-reconnect-for")!.Split(' ').Contains("reconnecting");
            Assert.True(reconnecting != element.HasAttribute("hidden"), element.OuterHtml);
        }
        Assert.True(One(cut, ".ci-reconnect-foot").HasAttribute("hidden"));
        // The actions are design-system buttons (not submit buttons).
        foreach (var button in All(cut, "[data-reconnect-action]"))
        {
            Assert.Equal("button", button.TagName, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("button", button.GetAttribute("type"));
            Assert.Contains("ci-btn", button.ClassList);
        }
        if (code == "de") Assert.DoesNotContain("ß", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// The countdown's forms, filled in the way js/reconnect.js does it (the category by <see cref="PluralRules.Select"/>, the number for
    /// "{0}"), read exactly like the server's own formatting of the plural resource for every count the framework can show.
    /// </summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void The_countdown_forms_match_the_server_plural_formatting(string code)
    {
        var cut = Render(code);
        var forms = JsonSerializer.Deserialize<Dictionary<string, string>>(One(cut, "dialog").GetAttribute("data-retrying")!)!;
        Assert.Equal(PluralRules.Categories(code).Order(), forms.Keys.Order());
        var pattern = Text("ReconnectRetrying", code);
        foreach (var seconds in Enumerable.Range(0, 121))
        {
            var client = forms[PluralRules.Select(code, seconds)].Replace("{0}", seconds.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            var server = PluralFormat.Format(UiLanguages.FormattingCulture(code), code, pattern, seconds);
            Assert.Equal(server, client);
        }
    }

    [Theory]
    [InlineData("en", 1, "The connection could not be restored. Trying again in 1 second.")]
    [InlineData("en", 5, "The connection could not be restored. Trying again in 5 seconds.")]
    [InlineData("de", 1, "Die Verbindung konnte nicht wiederhergestellt werden. Neuer Versuch in 1 Sekunde.")]
    [InlineData("fr", 0, "La connexion n'a pas pu être rétablie. Nouvelle tentative dans 0 seconde.")]
    [InlineData("fr", 2, "La connexion n'a pas pu être rétablie. Nouvelle tentative dans 2 secondes.")]
    [InlineData("pt", 1, "Não foi possível restabelecer a ligação. Nova tentativa dentro de 1 segundo.")]
    [InlineData("ar", 1, "تعذّرت استعادة الاتصال. ستُعاد المحاولة بعد ثانية واحدة.")]
    [InlineData("ar", 2, "تعذّرت استعادة الاتصال. ستُعاد المحاولة بعد ثانيتين.")]
    [InlineData("ar", 5, "تعذّرت استعادة الاتصال. ستُعاد المحاولة بعد 5 ثوانٍ.")]
    [InlineData("ar", 30, "تعذّرت استعادة الاتصال. ستُعاد المحاولة بعد 30 ثانيةً.")]
    public void The_countdown_reads_naturally(string code, int seconds, string expected)
    {
        var cut = Render(code);
        var forms = JsonSerializer.Deserialize<Dictionary<string, string>>(One(cut, "dialog").GetAttribute("data-retrying")!)!;
        Assert.Equal(expected, forms[PluralRules.Select(code, seconds)].Replace("{0}", seconds.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public void The_host_page_renders_the_dialog_statically_with_its_script_before_blazor()
    {
        var app = File.ReadAllText(Path.Combine(WebRoot, "Components", "App.razor"));
        var routes = app.IndexOf("<Routes ", StringComparison.Ordinal);
        var dialog = app.IndexOf("<ReconnectModal />", StringComparison.Ordinal);
        var script = app.IndexOf("Assets[\"js/reconnect.js\"]", StringComparison.Ordinal);
        var blazor = app.IndexOf("_framework/blazor.web.js", StringComparison.Ordinal);
        Assert.True(routes >= 0 && dialog > routes && script > dialog && blazor > script, "App.razor: <Routes>, <ReconnectModal />, js/reconnect.js, blazor.web.js");
        // Outside the interactive tree: the dialog has no render mode of its own.
        Assert.DoesNotContain("<ReconnectModal @rendermode", app, StringComparison.Ordinal);

        // The script handles every state blazor.web.js reports, keeps the dialog open on Escape and uses the framework's retry API.
        var js = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "js", "reconnect.js"));
        foreach (var state in new[] { "\"show\"", "\"retrying\"", "\"failed\"", "\"paused\"", "\"resume-failed\"", "\"rejected\"", "\"hide\"" })
            Assert.Contains("case " + state, js, StringComparison.Ordinal);
        Assert.Contains("components-reconnect-state-changed", js, StringComparison.Ordinal);
        Assert.Contains("Blazor.reconnect()", js, StringComparison.Ordinal);
        Assert.Contains("Blazor.resumeCircuit()", js, StringComparison.Ordinal);
        Assert.Contains("\"cancel\"", js, StringComparison.Ordinal);

        // Theme tokens only (no literal colours), so both themes and a theme change while the server is down apply.
        var css = File.ReadAllText(Path.Combine(WebRoot, "Components", "Layout", "ReconnectModal.razor.css"));
        Assert.Contains("background: var(--ci-surface)", css, StringComparison.Ordinal);
        Assert.Contains("color: var(--ci-text)", css, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?<!var\(--ci-scrim, )#[0-9A-Fa-f]{3,8}\b", css);
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();
}
