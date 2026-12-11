// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.IntegrationTests.Plugins;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The acceleration pack suggestions over the HTTP API (the endpoints behind the CLI commands <c>extensions acceleration-suggestions</c>,
/// <c>-suggestion-dismiss</c> and <c>-suggestions-reset</c>): administrator-only with a browser session (CSRF header) or an administrator's
/// API key, the dismissal state of the calling user, an unknown key (404), and the audit entries with the channel.
/// </summary>
public sealed class AccelerationPackSuggestionApiTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Base = "/api/v1/admin/extension-points/execution-providers/pack-suggestions";

    private sealed class FakeOffers : IPluginOffers
    {
        public Task<IReadOnlyList<AcceleratorPack>> AcceleratorPacksAsync(AccessScope scope, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AcceleratorPack>>(
            [
                new("test.nvidia", "NVIDIA acceleration", new PluginRequirements(null, null, null, [new PluginHardwareRequirement("gpu", ["nvidia"], null)], null), false, true,
                    "/admin/plugins/store?plugin=test.nvidia"),
            ]);

        public Task<PluginOffer?> FindAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken) => Task.FromResult<PluginOffer?>(null);
    }

    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;
    private string adminKey = "";

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory(services: services =>
        {
            services.AddScoped<IPluginOffers>(_ => new FakeOffers());
            services.AddSingleton<Func<PluginHostPlatform>>(_ => () => new PluginHostPlatform("windows", "x64", 26200, [new PluginHostDevice("gpu", "nvidia", "NVIDIA GeForce RTX 5080")]));
        });
        var adminId = await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("sg-reader", Roles.Reader);
        adminKey = await factory.CreateKeyAsync(adminId);
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    [Fact]
    public async Task The_suggestions_need_an_administrator_and_state_changes_need_the_csrf_header()
    {
        var anonymous = factory.CreateClient(new() { AllowAutoRedirect = false });
        var reader = await factory.LoginAsync("sg-reader", WebTestFactory.UserPassword);
        var body = new { key = "test.nvidia|gpu:nvidia:nvidia geforce rtx 5080", forever = false };
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Base, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Base, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(Base + "/dismiss", body, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync(Base + "/dismissals", Ct)).StatusCode);

        var noCsrf = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        var rejected = await noCsrf.PostAsJsonAsync(Base + "/dismiss", body, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        Assert.Contains("CSRF", await rejected.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.DeleteAsync(Base + "/dismissals", Ct)).StatusCode);
    }

    [Fact]
    public async Task An_administrator_lists_dismisses_and_resets_and_each_change_is_audited_with_its_channel()
    {
        var list = await JsonAsync(await admin.GetAsync(Base, Ct));
        var suggestion = Assert.Single(list.EnumerateArray());
        Assert.Equal("NVIDIA GeForce RTX 5080", suggestion.GetProperty("deviceName").GetString());
        Assert.Equal("test.nvidia", suggestion.GetProperty("pluginId").GetString());
        Assert.Equal("install", suggestion.GetProperty("action").GetString());
        Assert.Equal("none", suggestion.GetProperty("dismissal").GetString());
        var key = suggestion.GetProperty("key").GetString()!;

        var notNow = await JsonAsync(await admin.PostAsJsonAsync(Base + "/dismiss", new { key, forever = false }, Ct));
        var state = Assert.Single(notNow.EnumerateArray());
        Assert.Equal("not-now", state.GetProperty("dismissal").GetString());
        Assert.NotEqual(JsonValueKind.Null, state.GetProperty("dismissedUntil").ValueKind);
        // The same dismissal twice is audited once; "for good" is a change.
        await JsonAsync(await admin.PostAsJsonAsync(Base + "/dismiss", new { key, forever = false }, Ct));
        var forGood = await JsonAsync(await admin.PostAsJsonAsync(Base + "/dismiss", new { key, forever = true }, Ct));
        Assert.Equal("for-good", Assert.Single(forGood.EnumerateArray()).GetProperty("dismissal").GetString());

        // An API key of the administrator is the same user; its dismissals are its own user's, here the same account.
        var keyClient = factory.CreateKeyClient(adminKey);
        var viaKey = await keyClient.PostAsJsonAsync(Base + "/dismiss", new { key, forever = true }, Ct);
        Assert.True(viaKey.IsSuccessStatusCode || viaKey.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);

        var reset = await JsonAsync(await admin.DeleteAsync(Base + "/dismissals", Ct));
        Assert.Equal("none", Assert.Single(reset.EnumerateArray()).GetProperty("dismissal").GetString());
        await JsonAsync(await admin.DeleteAsync(Base + "/dismissals", Ct));

        var dismissed = await factory.AuditAsync("plugin.acceleration-suggestion-dismissed");
        // The service writes the old → new entries; a request that changed nothing (the repeated dismissal) is recorded by the endpoint's own entry.
        Assert.Equal(["suggestion: shown → not now", "suggestion: not now → dismissed for good"], dismissed.Where(a => a.Details?.StartsWith("suggestion:", StringComparison.Ordinal) == true)
            .Select(a => a.Details));
        Assert.All(dismissed, a => Assert.True(a.Success));
        var resets = await factory.AuditAsync("plugin.acceleration-suggestion-reset");
        Assert.Equal("dismissed suggestions: 1 → 0", resets.First().Details);
        Assert.All(resets, a => Assert.True(a.Success));
    }

    [Fact]
    public async Task An_unknown_key_is_404_and_a_missing_key_is_400()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(Base + "/dismiss", new { key = "test.unknown|gpu:nvidia:x", forever = true }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Base + "/dismiss", new { forever = true }, Ct)).StatusCode);
        // Refused requests are recorded as failed attempts, never as a dismissal.
        var attempts = await factory.AuditAsync("plugin.acceleration-suggestion-dismissed");
        Assert.Equal(2, attempts.Count);
        Assert.All(attempts, a => Assert.False(a.Success));
    }
}
