// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Install or update a plugin": the package upload (ContextIndex:Plugins:PackageInstallAvailable on, the default) and the "turned off"
/// state with the release page link once an administrator has turned the switch off.
/// </summary>
public sealed class PluginInstallSectionTests : IAsyncDisposable
{
    private const string InstanceId = "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab";
    private readonly BunitContext context = TestHost.Create();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginInstallSectionTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private IRenderedComponent<PluginInstallSection> Render(bool installAvailable = false, bool supportLinks = true, string? repository = "acme/contextindex",
        bool hasPlugins = false)
    {
        var options = new ContextIndexOptions();
        options.Plugins.PackageInstallAvailable = installAvailable;
        options.Support.Enabled = supportLinks;
        options.Updates.Repository = repository;
        context.Services.AddSingleton(options);
        return context.Render<PluginInstallSection>(p => p.Add(c => c.MaxMegabytes, 8).Add(c => c.InstanceId, InstanceId).Add(c => c.HasPlugins, hasPlugins));
    }

    [Fact]
    public void Turned_off_the_section_says_so_and_links_the_release_page_in_a_new_tab()
    {
        var cut = Render();
        var state = Dom.One(cut, "[data-testid=plugin-install-unavailable]");
        Assert.Contains("Installing plugins is turned off", state.TextContent, StringComparison.Ordinal);
        Assert.Contains("Installing plugin packages is turned off on this server", state.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("yet", state.TextContent, StringComparison.Ordinal);
        var link = Dom.One(cut, "a[data-testid=plugin-releases-link]");
        Assert.Equal("https://github.com/acme/contextindex/releases", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Contains("noopener", link.GetAttribute("rel") ?? "", StringComparison.Ordinal);
        Assert.Equal("Release page", link.TextContent.Trim());
        Assert.Equal("Release page (opens in a new tab)", link.GetAttribute("aria-label"));

        // No upload control, and no installation id while nothing can be installed and no plugin is present.
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-upload]"));
        Assert.Empty(Dom.All(cut, "input[type=file]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-instance]"));
    }

    [Fact]
    public void Without_support_links_the_text_stays_and_the_link_is_hidden()
    {
        var cut = Render(supportLinks: false);
        Assert.Contains("New plugins are announced on the release page.", Dom.One(cut, "[data-testid=plugin-install-unavailable]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-releases-link]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-upload]"));
    }

    [Fact]
    public void Without_a_known_repository_no_link_is_rendered()
    {
        var cut = Render(repository: null);
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-install-unavailable]"));
        // Development builds carry no repository; a configured one would be used (ContextIndex:Updates:Repository).
        if (ContextIndex.Core.Versioning.ProductInfo.Current.Repository is null) Assert.Empty(Dom.All(cut, "[data-testid=plugin-releases-link]"));
    }

    [Fact]
    public void Installed_plugins_keep_the_installation_id_their_licenses_are_bound_to()
    {
        var cut = Render(hasPlugins: true);
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-install-unavailable]"));
        Assert.Equal(InstanceId, Dom.One(cut, "[data-testid=plugin-instance-id]").TextContent.Trim());
    }

    [Fact]
    public void The_switch_is_on_by_default() => Assert.True(new ContextIndexOptions().Plugins.PackageInstallAvailable);

    [Fact]
    public void With_the_switch_on_the_package_upload_is_shown()
    {
        var cut = Render(installAvailable: true);
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-upload]"));
        Assert.Equal(".cipkg,.zip", Dom.One(cut, "[data-testid=plugin-upload-input]").GetAttribute("accept"));
        Assert.Contains("Packages up to 8 MB.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(InstanceId, Dom.One(cut, "[data-testid=plugin-instance-id]").TextContent.Trim());
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-install-unavailable]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-releases-link]"));
    }

    [Theory]
    [InlineData("ar", "تثبيت المكوّنات الإضافية متوقف", "صفحة الإصدارات")]
    [InlineData("de", "Die Installation von Plugins ist ausgeschaltet", "Release-Seite")]
    public void The_turned_off_state_is_localized(string culture, string title, string link)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var cut = Render();
        Assert.Contains(title, Dom.One(cut, "[data-testid=plugin-install-unavailable]").TextContent, StringComparison.Ordinal);
        Assert.Equal(link, Dom.One(cut, "[data-testid=plugin-releases-link]").TextContent.Trim());
    }

    [Theory]
    [InlineData("acme/contextindex", "https://api.github.com", "https://github.com/acme/contextindex/releases")]
    [InlineData(" acme/contextindex ", null, "https://github.com/acme/contextindex/releases")]
    [InlineData("acme/contextindex", "https://ghe.example.org/api/v3", "https://ghe.example.org/acme/contextindex/releases")]
    [InlineData("acme/contextindex", "https://ghe.example.org:8443/api/v3/", "https://ghe.example.org:8443/acme/contextindex/releases")]
    [InlineData("acme", "https://api.github.com", null)]
    [InlineData("acme/../x", "https://api.github.com", null)]
    [InlineData("acme/contextindex", "http://api.github.com", null)]
    [InlineData(null, "https://api.github.com", null)]
    public void The_release_page_is_derived_from_the_update_repository(string? repository, string? apiBaseUrl, string? expected) =>
        Assert.Equal(expected, ReleasesPage.For(repository, apiBaseUrl)?.AbsoluteUri);
}
