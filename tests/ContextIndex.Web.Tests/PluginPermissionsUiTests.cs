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
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The permission panel of a plugin card (plugin API 1.6): each declared network host, network endpoint (address entered by the administrator),
/// credential and capability with its state and actions, the address dialog of an endpoint, the stable UI ids, and the Arabic (right-to-left)
/// rendering with host names and addresses kept left-to-right.
/// </summary>
public sealed class PluginPermissionsUiTests : IAsyncDisposable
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

    public PluginPermissionsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static readonly DateTimeOffset Decided = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<PluginPermissionInfo> Permissions(bool endpointGranted) =>
    [
        new("network:api.qdrant.tech", "network", "api.qdrant.tech", null, "Checks for updates.", true, "granted", "https:443", "admin", Decided),
        new("network:@qdrant", "network", "qdrant", "Qdrant server", "Stores and searches the vectors.", false, endpointGranted ? "granted" : "pending",
            "http,https", endpointGranted ? "admin" : null, endpointGranted ? Decided : null, Endpoint: true,
            Address: endpointGranted ? "http://qdrant.internal:6333" : null, ExampleAddress: "http://localhost:6333"),
        new("credential:qdrant-api-key", "credential", "qdrant-api-key", "Qdrant API key", null, true, "granted", "", "admin", Decided,
            CredentialSet: true, CredentialUpdatedBy: "admin", CredentialUpdatedAt: Decided),
        new("capability:process.start", "capability", "process.start", null, "Starts a local Qdrant.", true, "denied", "", "admin", Decided),
    ];

    private IRenderedComponent<PluginPermissionsPanel> Render(bool endpointGranted, string summary) =>
        context.Render<PluginPermissionsPanel>(p => p.Add(c => c.PluginId, "acme.qdrant").Add(c => c.Permissions, Permissions(endpointGranted)).Add(c => c.Summary, summary));

    [Fact]
    public void Every_declared_permission_shows_its_state_and_the_actions_that_fit()
    {
        var cut = Render(endpointGranted: false, PluginPermissionSummaries.Pending);
        var panel = One(cut, "[data-ui-id='admin.plugins.assemblies.card.permissions']");
        Assert.Equal("acme.qdrant", panel.GetAttribute("data-ui-key"));
        Assert.Equal("Decision needed", One(cut, "[data-testid=plugin-permissions-summary]").TextContent.Trim());
        Assert.Contains("not a sandbox", cut.Markup, StringComparison.Ordinal);

        var items = All(cut, "[data-testid=plugin-permission]");
        Assert.Equal(["network:api.qdrant.tech", "network:@qdrant", "credential:qdrant-api-key", "capability:process.start"], items.Select(i => i.GetAttribute("data-permission-id")));
        Assert.All(items, i => Assert.Equal("admin.plugins.assemblies.card.permissions.item", i.GetAttribute("data-ui-id")));

        // A granted host offers deny only; the pending endpoint grant and deny; the denied capability grant only.
        var host = items[0];
        Assert.Empty(host.QuerySelectorAll("[data-testid=plugin-permission-grant]"));
        Assert.NotNull(host.QuerySelector("[data-testid=plugin-permission-deny]"));
        Assert.Contains("https:443", host.TextContent, StringComparison.Ordinal);
        var endpoint = items[1];
        Assert.Equal("pending", endpoint.GetAttribute("data-state"));
        Assert.Contains("Endpoint", endpoint.TextContent, StringComparison.Ordinal);
        Assert.Contains("Qdrant server", endpoint.TextContent, StringComparison.Ordinal);
        Assert.Equal("No address entered yet", endpoint.QuerySelector("[data-testid=plugin-endpoint-address]")!.TextContent.Trim());
        Assert.NotNull(endpoint.QuerySelector("[data-testid=plugin-permission-grant]"));
        Assert.Empty(endpoint.QuerySelectorAll("[data-testid=plugin-endpoint-change]"));
        var capability = items[3];
        Assert.NotNull(capability.QuerySelector("[data-testid=plugin-permission-grant]"));
        Assert.Empty(capability.QuerySelectorAll("[data-testid=plugin-permission-deny]"));

        // Credentials: only whether a value is stored, never the value; replace and remove.
        var credential = items[2];
        Assert.Equal("true", credential.QuerySelector("[data-testid=plugin-credential-state]")!.GetAttribute("data-set"));
        Assert.Equal("Replace value", credential.QuerySelector("[data-testid=plugin-credential-set]")!.TextContent.Trim());
        Assert.NotNull(credential.QuerySelector("[data-ui-id='admin.plugins.assemblies.card.permissions.credential-remove']"));
    }

    [Fact]
    public void Granting_an_endpoint_asks_for_its_address_with_the_example_and_what_is_allowed()
    {
        var cut = Render(endpointGranted: false, PluginPermissionSummaries.Pending);
        cut.Find("[data-permission-id='network:@qdrant'] [data-testid=plugin-permission-grant]").Click();
        var dialog = One(cut, "[data-ui-id='admin.plugins.assemblies.card.permissions.endpoint-dialog']");
        Assert.Contains("Its HTTP client reaches exactly the scheme, host and port of this address", dialog.TextContent, StringComparison.Ordinal);
        var input = One(cut, "[data-testid=plugin-endpoint-address-input]");
        Assert.Equal("ltr", input.GetAttribute("dir"));
        Assert.Contains("For example http://localhost:6333 (allowed: http,https)", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Address of Qdrant server", cut.Markup, StringComparison.Ordinal);
        Assert.True(One(cut, "[data-testid=plugin-endpoint-save]").HasAttribute("disabled"));
    }

    [Fact]
    public void A_granted_endpoint_shows_its_address_and_offers_to_change_it()
    {
        var cut = Render(endpointGranted: true, PluginPermissionSummaries.Limited);
        Assert.Equal("Limited", One(cut, "[data-testid=plugin-permissions-summary]").TextContent.Trim());
        var endpoint = cut.Find("[data-permission-id='network:@qdrant']");
        var address = endpoint.QuerySelector("[data-testid=plugin-endpoint-address]")!;
        Assert.Equal("true", address.GetAttribute("data-set"));
        Assert.Equal("ltr", address.QuerySelector("span")!.GetAttribute("dir"));
        Assert.Equal("http://qdrant.internal:6333", address.QuerySelector("span")!.TextContent.Trim());
        Assert.NotNull(endpoint.QuerySelector("[data-ui-id='admin.plugins.assemblies.card.permissions.endpoint-change']"));
        Assert.Empty(endpoint.QuerySelectorAll("[data-testid=plugin-permission-grant]"));
    }

    [Fact]
    public void The_panel_is_shown_in_arabic_with_host_names_and_addresses_left_to_right()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = Render(endpointGranted: true, PluginPermissionSummaries.Granted);
        Assert.Contains("الأذونات", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("كلها مسموح بها", One(cut, "[data-testid=plugin-permissions-summary]").TextContent.Trim());
        var endpoint = cut.Find("[data-permission-id='network:@qdrant']");
        Assert.Contains("نقطة اتصال", endpoint.TextContent, StringComparison.Ordinal);
        Assert.Contains("العنوان:", endpoint.TextContent, StringComparison.Ordinal);
        Assert.Equal("تغيير العنوان", endpoint.QuerySelector("[data-testid=plugin-endpoint-change]")!.TextContent.Trim());
        // Host names, ids and addresses stay left-to-right inside the right-to-left page.
        Assert.All(cut.FindAll(".ci-mono"), e => Assert.Equal("ltr", e.GetAttribute("dir")));
    }

    [Theory]
    [InlineData("de", "Adresse ändern")]
    [InlineData("el", "Αλλαγή διεύθυνσης")]
    [InlineData("es", "Cambiar dirección")]
    [InlineData("fr", "Modifier l’adresse")]
    [InlineData("it", "Cambia indirizzo")]
    [InlineData("pt", "Alterar endereço")]
    [InlineData("tr", "Adresi değiştir")]
    public void Changing_an_endpoint_address_is_translated(string language, string label)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = Render(endpointGranted: true, PluginPermissionSummaries.Granted);
        Assert.Equal(label, One(cut, "[data-testid=plugin-endpoint-change]").TextContent.Trim());
    }
}
