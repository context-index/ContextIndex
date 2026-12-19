// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Web.Components.Shared.Embeddings;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The suggestion to install an acceleration pack (<see cref="AccelerationPackSuggestions"/>, shown by <see cref="AcceleratorHints"/> on the
/// Hardware tab and in the AI models settings): the sentence with the device and the pack in English and Arabic, the primary action by case
/// (install, activate, or the guide where installing is off), "Not now" and "Don't suggest again", the hidden line that brings them back, the
/// stable ids of both places and the usage counts.
/// </summary>
public sealed class AccelerationPackSuggestionUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FeatureUsageCounters counters = new() { Enabled = true };
    private readonly FakeSuggestions suggestions = new();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class FakeSuggestions : IAccelerationPackSuggestions
    {
        public List<AccelerationPackSuggestion> All { get; } = [];
        public HashSet<string> Dismissed { get; } = [];
        public List<(string Key, bool Forever)> Dismissals { get; } = [];
        public int Resets { get; private set; }

        public Task<AccelerationPackSuggestionList> ListAsync(AccessScope scope, CancellationToken cancellationToken) =>
            Task.FromResult(new AccelerationPackSuggestionList(All.Where(s => !Dismissed.Contains(s.Key)).ToList(), All.Count(s => Dismissed.Contains(s.Key))));

        public Task<IReadOnlyList<AccelerationPackSuggestionView>> ListAllAsync(AccessScope scope, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AccelerationPackSuggestionView>>([]);

        public Task DismissAsync(AccessScope scope, string key, bool forever, CancellationToken cancellationToken)
        {
            Dismissals.Add((key, forever));
            Dismissed.Add(key);
            return Task.CompletedTask;
        }

        public Task ResetAsync(AccessScope scope, CancellationToken cancellationToken)
        {
            Resets++;
            Dismissed.Clear();
            return Task.CompletedTask;
        }
    }

    public AccelerationPackSuggestionUiTests()
    {
        Use("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(counters);
        context.Services.AddSingleton(new AccelerationPackSuggestionUsage(new ExtensionUsageMeter(counters)));
        context.Services.AddScoped<IAccelerationPackSuggestions>(_ => suggestions);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    private static void Use(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private static AccelerationPackSuggestion Nvidia(string action = AccelerationPackActions.Install) =>
        new("contextindex.nvidia-acceleration|gpu:nvidia:nvidia geforce rtx 5080", "NVIDIA GeForce RTX 5080", "gpu", "nvidia", "contextindex.nvidia-acceleration",
            "NVIDIA acceleration", action, action switch
            {
                AccelerationPackActions.Install => "/admin/plugins/store?plugin=contextindex.nvidia-acceleration",
                AccelerationPackActions.Activate => "/admin/plugins/contextindex.nvidia-acceleration",
                _ => null,
            });

    private IRenderedComponent<AccelerationPackSuggestions> Render(bool chat = false) =>
        context.Render<AccelerationPackSuggestions>(p => p.Add(c => c.Chat, chat));

    [Theory]
    [InlineData(false, "admin.models.hardware-tab.accelerators", "en", "Use your", "Install")]
    [InlineData(true, "admin.ai-models.settings.accelerators", "en", "Use your", "Install")]
    [InlineData(false, "admin.models.hardware-tab.accelerators", "ar", "ثبّت المكوّن", "تثبيت")]
    public void An_install_suggestion_names_the_device_and_the_pack_and_opens_the_store_install_flow(bool chat, string id, string language, string text, string button)
    {
        Use(language);
        suggestions.All.Add(Nvidia());
        var cut = Render(chat);
        var callout = cut.Find($"[data-ui-id='{id}']");
        Assert.Equal("gpu:nvidia:nvidia geforce rtx 5080", callout.GetAttribute("data-ui-key")![(callout.GetAttribute("data-ui-key")!.IndexOf('|') + 1)..]);
        Assert.Contains(text, callout.TextContent, StringComparison.Ordinal);
        Assert.Contains("<bdi>NVIDIA GeForce RTX 5080</bdi>", callout.InnerHtml, StringComparison.Ordinal);
        Assert.Contains("<bdi>NVIDIA acceleration</bdi>", callout.InnerHtml, StringComparison.Ordinal);
        var install = cut.Find($"[data-ui-id='{id}.install']");
        Assert.Equal("/admin/plugins/store?plugin=contextindex.nvidia-acceleration", install.GetAttribute("href"));
        Assert.Equal(button, install.TextContent.Trim());
        Assert.Contains("ci-btn-primary", install.ClassName, StringComparison.Ordinal);
        Assert.Single(cut.FindAll($"[data-ui-id='{id}.not-now']"));
        Assert.Single(cut.FindAll($"[data-ui-id='{id}.never']"));
        Assert.Empty(cut.FindAll($"[data-ui-id='{id}.docs']"));
        Assert.Empty(cut.FindAll($"[data-ui-id='{id}.hidden']"));
    }

    [Fact]
    public void Nothing_is_shown_without_a_suggestion()
    {
        var cut = Render();
        Assert.Empty(cut.FindAll("[data-testid='acceleration-pack-suggestion']"));
        Assert.Empty(cut.FindAll("[data-testid='acceleration-pack-hidden']"));
        Assert.Empty(cut.Markup.Trim());
    }

    [Fact]
    public void An_installed_pack_that_is_not_active_leads_to_its_row()
    {
        suggestions.All.Add(Nvidia(AccelerationPackActions.Activate));
        var cut = Render();
        var activate = cut.Find("[data-ui-id='admin.models.hardware-tab.accelerators.activate']");
        Assert.Equal("/admin/plugins/contextindex.nvidia-acceleration", activate.GetAttribute("href"));
        Assert.Equal("Activate", activate.TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-ui-id='admin.models.hardware-tab.accelerators.install']"));
        Assert.Contains("installed but not active", cut.Find("[data-testid='acceleration-pack-suggestion']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_installing_is_off_the_guide_replaces_the_install_button_and_is_counted()
    {
        suggestions.All.Add(Nvidia(AccelerationPackActions.Docs));
        var cut = Render();
        Assert.Empty(cut.FindAll("[data-ui-id='admin.models.hardware-tab.accelerators.install']"));
        var docs = cut.Find("[data-ui-id='admin.models.hardware-tab.accelerators.docs']");
        Assert.Equal($"https://docs.contextindex.ch/docs/{new DocumentationOptions().ResolveVersion()}/plugins/nvidia-acceleration", docs.GetAttribute("href"));
        Assert.Equal("_blank", docs.GetAttribute("target"));
        await docs.ClickAsync(new());
        Assert.Equal(1, counters.Drain()["feature:accelerators.pack-suggestion.docs-clicked"]);
    }

    [Fact]
    public void Without_a_documentation_address_there_is_no_guide_link_but_the_suggestion_can_still_be_dismissed()
    {
        context.Services.AddSingleton(new ContextIndexOptions { Documentation = { BaseUrl = "" } });
        suggestions.All.Add(Nvidia(AccelerationPackActions.Docs));
        var cut = Render();
        Assert.Empty(cut.FindAll("[data-ui-id='admin.models.hardware-tab.accelerators.docs']"));
        Assert.Single(cut.FindAll("[data-ui-id='admin.models.hardware-tab.accelerators.not-now']"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Dismissing_hides_the_suggestion_and_the_hidden_line_brings_it_back(bool chat, bool forever)
    {
        var id = chat ? "admin.ai-models.settings.accelerators" : "admin.models.hardware-tab.accelerators";
        suggestions.All.Add(Nvidia());
        var cut = Render(chat);
        await cut.Find($"[data-ui-id='{id}.{(forever ? "never" : "not-now")}']").ClickAsync(new());
        Assert.Equal([(Nvidia().Key, forever)], suggestions.Dismissals);
        Assert.Empty(cut.FindAll("[data-testid='acceleration-pack-suggestion']"));
        Assert.Contains("hidden", cut.Find($"[data-ui-id='{id}.hidden']").TextContent, StringComparison.Ordinal);

        await cut.Find($"[data-ui-id='{id}.reset']").ClickAsync(new());
        Assert.Equal(1, suggestions.Resets);
        Assert.Single(cut.FindAll("[data-testid='acceleration-pack-suggestion']"));
        Assert.Empty(cut.FindAll("[data-testid='acceleration-pack-hidden']"));
        var counts = counters.Drain();
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.shown.nvidia"]);
    }

    [Fact]
    public async Task Showing_and_clicking_install_are_counted_without_names()
    {
        suggestions.All.Add(Nvidia());
        var cut = Render();
        cut.Render();
        await cut.Find("[data-ui-id='admin.models.hardware-tab.accelerators.install']").ClickAsync(new());
        var counts = counters.Drain();
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.shown.nvidia"]);
        Assert.Equal(1, counts["feature:accelerators.pack-suggestion.install-clicked.nvidia"]);
        Assert.All(counts.Keys, key => Assert.True(FeatureUsageKeys.IsAllowed(key), key));
        Assert.DoesNotContain(counts.Keys, key => key.Contains("geforce", StringComparison.OrdinalIgnoreCase) || key.Contains("contextindex.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_hint_component_shows_the_suggestions_in_both_places()
    {
        suggestions.All.Add(Nvidia());
        Assert.Single(context.Render<AcceleratorHints>().FindAll("[data-ui-id='admin.models.hardware-tab.accelerators']"));
        Assert.Single(context.Render<AcceleratorHints>(p => p.Add(c => c.Chat, true)).FindAll("[data-ui-id='admin.ai-models.settings.accelerators']"));
    }
}
