// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The "not compatible" dialog that Download, Install, Trial or Buy of an incompatible plugin opens: the reason with what to do (plugin API
/// missing, or a first-party version revoked, withdrawn or below the minimum version of the signed catalog), this ContextIndex's version, the
/// version (or plugin API) the plugin requires and the version for this ContextIndex, in every language (Arabic right to left).
/// </summary>
public sealed class PluginIncompatibleUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginIncompatibleUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private IRenderedComponent<PluginIncompatibleDialog> Render(PluginCompatibilityInfo verdict) =>
        context.Render<PluginIncompatibleDialog>(p => p.Add(c => c.Open, true).Add(c => c.PluginName, "Lines pack").Add(c => c.Compatibility, verdict));

    private static PluginReleaseInfo Revoked(string version) => new("contextindex.lines", null, [new PluginVersionRecord(version, null, PluginVersionStatuses.Revoked)]);

    [Fact]
    public void The_dialog_names_the_reason_the_versions_and_what_to_do()
    {
        var cut = Render(PluginCompatibility.FirstParty("1.9.0", "1.9.0", PluginSdk.ApiVersionText, Revoked("1.9.0"), matchingVersion: "2.0.0", hostVersion: "2.0.0"));
        Assert.Equal("revoked", Dom.One(cut, "[data-ui-id='admin.plugins.incompatible']").GetAttribute("data-code"));
        Assert.Equal("This plugin version is blocked: version 1.9.0 of the plugin was revoked by ContextIndex because of a security problem. Update the plugin to a newer version.",
            Dom.One(cut, "[data-testid=plugin-incompatible-message]").TextContent.Trim());
        Assert.Equal("2.0.0", Dom.One(cut, "[data-testid=plugin-incompatible-host]").TextContent.Trim());
        Assert.Equal("1.9.0", Dom.One(cut, "[data-testid=plugin-incompatible-required]").TextContent.Trim());
        Assert.Equal("2.0.0", Dom.One(cut, "[data-testid=plugin-incompatible-matching]").TextContent.Trim());
        Assert.Contains("Required ContextIndex version", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Downloads stay blocked for this version.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plugin_below_the_minimum_version_names_the_minimum()
    {
        var cut = Render(PluginCompatibility.FirstParty("1.9.0", "1.9.0", null, new PluginReleaseInfo("contextindex.lines", "1.9.5", []), hostVersion: "2.0.0"));
        Assert.Equal("below-minimum", Dom.One(cut, "[data-ui-id='admin.plugins.incompatible']").GetAttribute("data-code"));
        Assert.Contains("older than the minimum version 1.9.5", Dom.One(cut, "[data-testid=plugin-incompatible-message]").TextContent, StringComparison.Ordinal);
        Assert.Equal("1.9.5", Dom.One(cut, "[data-testid=plugin-incompatible-required]").TextContent.Trim());
    }

    [Fact]
    public void A_third_party_plugin_shows_the_plugin_api_it_needs()
    {
        var cut = Render(PluginCompatibility.Evaluate(false, "1.0.0", "1.99", new Core.Plugins.PluginPlatformVerdict(true, [], true)));
        Assert.Equal("1.99", Dom.One(cut, "[data-testid=plugin-incompatible-required]").TextContent.Trim());
        Assert.Contains("Required plugin API", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-incompatible-matching]"));
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("de")]
    [InlineData("el")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt")]
    [InlineData("tr")]
    public void The_reason_is_shown_in_the_language_with_the_versions_unchanged(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        var cut = Render(PluginCompatibility.FirstParty("1.9.0", "1.9.0", null, new PluginReleaseInfo("contextindex.lines", "1.9.5", []), hostVersion: "2.0.0-beta.1"));
        var message = Dom.One(cut, "[data-testid=plugin-incompatible-message]").TextContent.Trim();
        Assert.DoesNotContain("This plugin version is blocked", message, StringComparison.Ordinal);
        Assert.Contains("1.9.5", message, StringComparison.Ordinal);
        Assert.Contains("1.9.0", message, StringComparison.Ordinal);
        Assert.Equal("2.0.0-beta.1", Dom.One(cut, "[data-testid=plugin-incompatible-host]").TextContent.Trim());
        Assert.DoesNotContain("Your ContextIndex version", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("stay blocked", cut.Markup, StringComparison.Ordinal);
        // The versions are code: rtl.css keeps .ci-mono left to right on a right-to-left page.
        Assert.Contains("ci-mono", Dom.One(cut, "[data-testid=plugin-incompatible-host]").ClassName, StringComparison.Ordinal);
        if (code == "ar") Assert.Contains(message, c => c is >= '؀' and <= 'ۿ');
    }
}
