// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The store without an account link (owner order 2026-12-21): downloads need the link, so a store entry that could be downloaded once linked
/// (compatible, with a package, not retired: <see cref="CloudStoreItem.DownloadNeedsLink"/>) shows no download button but one hint that says why,
/// with "Link to an account" (the cloud section's device-flow link) or, while a link waits, the pointer to the code. Nothing when linked, and
/// nothing for an incompatible or retired entry. The same hint in the store's detail view, whose button hands the link to the cloud section.
/// </summary>
public sealed class PluginStoreLinkHintUiTests : IAsyncDisposable
{
    private const string Hint = "[data-ui-id='admin.plugins.cloud.store.needs-link']";
    private const string HintLink = "[data-ui-id='admin.plugins.cloud.store.needs-link.link']";
    private const string DetailHint = "[data-ui-id='admin.plugins.store.detail.needs-link']";

    private readonly BunitContext context = TestHost.Create();
    private readonly FeatureUsageCounters usage = new();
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

    public PluginStoreLinkHintUiTests()
    {
        UseCulture("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(usage);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    /// <summary>A store entry as CloudService builds it: <paramref name="linked"/> decides between Downloadable and DownloadNeedsLink.</summary>
    private static CloudStoreItem Entry(string id, bool linked, bool compatible = true, bool retired = false)
    {
        var compatibility = compatible
            ? new PluginCompatibilityInfo(true, PluginCompatibilityCodes.Compatible, null, "2.0.0", "2.0.0", true)
            : new PluginCompatibilityInfo(false, PluginCompatibilityCodes.Withdrawn, "This plugin version is blocked.", "2.0.0", "2.0.0", true);
        var packaged = !retired && compatible;
        return new CloudStoreItem(id, "Dark Mode", "2.0.0", "The dark theme.", "ContextIndex", null, null, "ui", "all", "device", retired, false, null, false, null, false, [],
            1000, null, null, null, null, false, null)
        {
            FreeLicenseAvailable = !retired,
            Compatibility = compatibility,
            Downloadable = packaged && linked,
            DownloadNeedsLink = packaged && !linked,
        };
    }

    private IRenderedComponent<PluginStoreLinkHint> Render(IEnumerable<CloudStoreItem> items, bool linked, bool canLink = true, bool pending = false, Action? link = null) =>
        context.Render<PluginStoreLinkHint>(p => p.Add(c => c.Items, items).Add(c => c.Linked, linked).Add(c => c.CanLink, canLink).Add(c => c.LinkPending, pending)
            .Add(c => c.OnLink, () => link?.Invoke()).Add(c => c.UiId, "admin.plugins.cloud.store.needs-link").Add(c => c.TestId, "plugin-cloud-store-needs-link"));

    [Fact]
    public void Linked_the_store_shows_no_hint()
    {
        var cut = Render([Entry("contextindex.dark-mode", linked: true)], linked: true);
        Assert.Empty(cut.FindAll(Hint));
        Assert.False(PluginStoreLinkHint.Needed(true, [Entry("contextindex.dark-mode", linked: true)]));
    }

    [Fact]
    public void Not_linked_with_a_downloadable_entry_the_hint_says_why_and_starts_the_link()
    {
        var links = 0;
        var cut = Render([Entry("contextindex.dark-mode", linked: false), Entry("contextindex.old", linked: false, retired: true)], linked: false, link: () => links++);
        var hint = Dom.One(cut, Hint);
        Assert.Equal("not-linked", hint.GetAttribute("data-state"));
        Assert.Equal("Downloading plugins from the store needs a ContextIndex Cloud account: link this server to an account first.",
            hint.QuerySelector(".ci-callout-text")!.TextContent.Trim());
        var button = Dom.One(cut, HintLink);
        Assert.Equal("Link to an account", button.TextContent.Trim());
        button.Click();
        Assert.Equal(1, links);
    }

    [Fact]
    public void Not_linked_with_only_an_incompatible_entry_there_is_no_hint()
    {
        var entry = Entry("contextindex.future", linked: false, compatible: false);
        Assert.False(entry.DownloadNeedsLink);
        Assert.Empty(Render([entry], linked: false).FindAll(Hint));
    }

    [Fact]
    public void Not_linked_with_only_a_retired_entry_there_is_no_hint()
    {
        var entry = Entry("contextindex.old", linked: false, retired: true);
        Assert.False(entry.DownloadNeedsLink);
        Assert.Empty(Render([entry], linked: false).FindAll(Hint));
    }

    [Fact]
    public void While_a_link_waits_the_hint_points_to_the_code_without_a_second_link()
    {
        var cut = Render([Entry("contextindex.dark-mode", linked: false)], linked: false, canLink: false, pending: true);
        var hint = Dom.One(cut, Hint);
        Assert.Equal("pending", hint.GetAttribute("data-state"));
        Assert.Contains("approve the code shown under ContextIndex Cloud", hint.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(HintLink));
    }

    [Fact]
    public void The_hint_is_translated()
    {
        UseCulture("ar");
        var cut = Render([Entry("contextindex.dark-mode", linked: false)], linked: false);
        Assert.Contains("ContextIndex Cloud", Dom.One(cut, Hint).TextContent, StringComparison.Ordinal);
        Assert.Equal("الربط بحساب", Dom.One(cut, HintLink).TextContent.Trim());
        UseCulture("de");
        cut = Render([Entry("contextindex.dark-mode", linked: false)], linked: false);
        Assert.StartsWith("Downloads von Plugins aus dem Store brauchen", Dom.One(cut, Hint).TextContent.Trim(), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ the store's detail view

    private IRenderedComponent<PluginStoreDetail> Detail(PluginStoreListing listing, bool linked, bool canLink = true, Action<PluginStoreCloudRequest>? cloud = null) =>
        context.Render<PluginStoreDetail>(p =>
        {
            p.Add(c => c.Open, true).Add(c => c.Listing, listing).Add(c => c.CatalogEnabled, true).Add(c => c.CloudLinked, linked).Add(c => c.CloudCanLink, canLink);
            p.Add(c => c.OnCloud, (PluginStoreCloudRequest r) => cloud?.Invoke(r));
        });

    [Fact]
    public void The_detail_view_of_an_entry_that_needs_the_link_says_so_and_hands_the_link_to_the_cloud_section()
    {
        var requests = new List<PluginStoreCloudRequest>();
        var item = Entry("contextindex.dark-mode", linked: false);
        var cut = Detail(new PluginStoreListing(item.Id, null, item), linked: false, cloud: requests.Add);
        Assert.Empty(cut.FindAll("[data-testid=plugin-store-detail-download]"));
        Assert.Contains("needs a ContextIndex Cloud account", Dom.One(cut, DetailHint).TextContent, StringComparison.Ordinal);
        Dom.One(cut, "[data-ui-id='admin.plugins.store.detail.needs-link.link']").Click();
        var request = Assert.Single(requests);
        Assert.Equal((PluginStoreCloudActions.Link, item.Id), (request.Action, request.Item.Id));
        // The link is counted by the service (commerce.link.*), not as a store action of its own.
        Assert.DoesNotContain(usage.Snapshot().Keys, k => k.StartsWith("feature:plugin-store.action.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_detail_view_of_a_linked_server_shows_the_download_and_no_hint()
    {
        var item = Entry("contextindex.dark-mode", linked: true);
        var cut = Detail(new PluginStoreListing(item.Id, null, item), linked: true);
        Assert.Empty(cut.FindAll(DetailHint));
        Assert.Single(cut.FindAll("[data-testid=plugin-store-detail-download]"));
        // No list of raw package files: a plugin is only downloaded by installing it.
        Assert.Empty(cut.FindAll("[data-ui-id='admin.plugins.store.detail.downloads']"));
    }

    [Fact]
    public void The_detail_view_of_a_retired_or_incompatible_entry_shows_no_hint()
    {
        foreach (var item in new[] { Entry("contextindex.old", linked: false, retired: true), Entry("contextindex.future", linked: false, compatible: false) })
            Assert.Empty(Detail(new PluginStoreListing(item.Id, null, item), linked: false).FindAll(DetailHint));
    }
}
