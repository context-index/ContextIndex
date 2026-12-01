// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The settings dialog of a plugin's top-bar figures (extension point top-bar-indicators) with a fake contribution: the plugin's form is
/// rendered (a choice and a multiple choice shown only for one value of the choice), saving sends the chosen values, a contribution that is
/// not in use shows that nothing can be changed, and the System monitor's button exists only while a contribution is in use.
/// </summary>
public sealed class TopBarIndicatorUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeTopBar topBar = new();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    /// <summary>One contribution with a "show" choice and a "devices" multiple choice; records the saved requests.</summary>
    private sealed class FakeTopBar : ITopBarIndicators
    {
        public const string Key = "test.plugin/gpu";
        public bool InUse { get; set; } = true;
        public List<TopBarSettingsRequest> Saved { get; } = [];

        private static TopBarSettingsForm Form(string show, IReadOnlyList<string> devices) => new("GPU usage in the top bar", "Choose the GPUs.",
        [
            new TopBarSettingField("show", "Show", TopBarSettingKinds.Choice,
                [new("default", "The default GPU"), new("all", "All GPUs"), new("selected", "The GPUs I choose"), new("none", "None")], [show]),
            new TopBarSettingField("devices", "GPUs", TopBarSettingKinds.MultiSelect,
                [new("aaaaaaaaaaa1", "NVIDIA GeForce RTX 4090", "Discrete"), new("bbbbbbbbbbb2", "Intel(R) UHD Graphics 770", "Integrated")], devices,
                "Hover for the memory.", "show", "selected"),
        ]);

        public Task<TopBarIndicatorsView> GetAsync(AccessScope scope, CancellationToken cancellationToken) => Task.FromResult(InUse
            ? new TopBarIndicatorsView([new TopBarContributionView(Key, "test.plugin", "GPU usage in the top bar", [])], [TopBarBuiltInFigures.Gpu])
            : TopBarIndicatorsView.Empty);

        public Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken) => InUse
            ? Task.FromResult(new TopBarSettingsView(key, "GPU usage in the top bar", Form("default", ["aaaaaaaaaaa1"])))
            : throw new NotFoundException("No top-bar contribution with this key is in use.");

        public Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken)
        {
            Saved.Add(request);
            return Task.FromResult(new TopBarSettingsView(request.Key, "GPU usage in the top bar", Form(request.Values!["show"][0], request.Values["devices"])));
        }
    }

    public TopBarIndicatorUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton<ITopBarIndicators>(topBar);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private IRenderedComponent<TopBarSettingsDialog> Dialog() => context.Render<TopBarSettingsDialog>(p => p.Add(c => c.Key, FakeTopBar.Key).Add(c => c.Open, true));

    [Fact]
    public void The_plugins_form_is_rendered_and_the_multiple_choice_appears_for_its_value_only()
    {
        var cut = Dialog();
        cut.WaitForAssertion(() => Assert.Single(All(cut, "[data-ui-id='layout.top-bar.resource-indicator.contribution.settings.field']")), TestHost.Wait);
        Assert.Contains("The default GPU", cut.Markup);
        Assert.Contains("GPU usage in the top bar", cut.Markup);
        Assert.Empty(All(cut, "[data-testid=top-bar-settings-option]"));

        One(cut, "input[type=radio][id$='-selected']").Change(true);
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=top-bar-settings-option]").Count), TestHost.Wait);
        var options = All(cut, "[data-testid=top-bar-settings-option]");
        Assert.True(options[0].HasAttribute("checked"));
        Assert.Contains("Intel(R) UHD Graphics 770", cut.Markup);
    }

    [Fact]
    public void Saving_sends_the_chosen_values_of_every_field()
    {
        var cut = Dialog();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "input[type=radio]")), TestHost.Wait);
        One(cut, "input[type=radio][id$='-selected']").Change(true);
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=top-bar-settings-option]").Count), TestHost.Wait);
        All(cut, "[data-testid=top-bar-settings-option]")[1].Change(true);
        One(cut, "[data-testid=top-bar-settings-save]").Click();
        cut.WaitForAssertion(() => Assert.Single(topBar.Saved), TestHost.Wait);
        var saved = topBar.Saved[0];
        Assert.Equal(FakeTopBar.Key, saved.Key);
        Assert.Equal(["selected"], saved.Values!["show"]);
        Assert.Equal(["aaaaaaaaaaa1", "bbbbbbbbbbb2"], saved.Values["devices"]);
    }

    [Fact]
    public void A_contribution_that_is_not_in_use_shows_that_its_settings_are_kept_and_offers_no_button()
    {
        topBar.InUse = false;
        var cut = Dialog();
        cut.WaitForAssertion(() => One(cut, "[data-testid=top-bar-settings-unavailable]"), TestHost.Wait);
        Assert.Contains("Your settings are kept", cut.Markup);
        Assert.True(One(cut, "[data-testid=top-bar-settings-save]").HasAttribute("disabled"));

        var button = context.Render<TopBarSettingsButton>();
        Assert.Empty(All(button, "[data-testid=top-bar-settings-open]"));
    }

    [Fact]
    public void The_system_monitor_offers_the_settings_of_every_contribution_in_use()
    {
        var button = context.Render<TopBarSettingsButton>();
        button.WaitForAssertion(() => Assert.Single(All(button, "[data-testid=top-bar-settings-open]")), TestHost.Wait);
        var open = One(button, "[data-testid=top-bar-settings-open]");
        Assert.Equal(FakeTopBar.Key, open.GetAttribute("data-ui-key"));
        Assert.Contains("GPU usage in the top bar", open.TextContent);
        open.Click();
        button.WaitForAssertion(() => Assert.Contains("The GPUs I choose", button.Markup), TestHost.Wait);
    }

    [Theory]
    [InlineData(42.4, null, "42 %")]
    [InlineData(null, null, "–")]
    [InlineData(null, "3.2 GB", "3.2 GB")]
    public void A_figure_shows_its_text_or_its_percentage_like_the_cpu(double? percent, string? value, string expected) =>
        Assert.Equal(expected, SystemIndicator.FigureValue(new TopBarFigure("k", "RTX 4090", percent, value)));
}
