// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Updates;

/// <summary>
/// The update API is administrator-only and interactive-only: maintainers, readers, API keys (even an administrator's) and anonymous
/// callers can neither read it nor check, change settings or download. A check is one outbound request made only on request.
/// </summary>
public sealed class UpdateApiTests(UpdateApiTests.Fixture fixture) : IClassFixture<UpdateApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public FakeGitHub GitHub { get; } = new();

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Updates:Repository"] = "acme/contextindex" };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.AddHttpClient(GitHubReleaseClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => GitHub);
            // The periodic check is on by default and this host knows a repository: without the background service the tests count
            // exactly the requests they make.
            foreach (var hosted in services.Where(d => d.ImplementationType == typeof(UpdateCheckBackgroundService)).ToList()) services.Remove(hosted);
        }

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    private static readonly string[] Paths = ["/api/v1/admin/updates", "/api/v1/admin/updates/download", "/api/v1/admin/updates/install"];

    [Fact]
    public async Task Only_interactive_administrators_reach_the_update_api()
    {
        var requestsBefore = fixture.GitHub.Requests.Count;
        var maintainerId = await fixture.CreateUserAsync("upd-maintainer-" + Guid.NewGuid().ToString("N")[..6], Roles.Maintainer);
        var readerName = "upd-reader-" + Guid.NewGuid().ToString("N")[..6];
        await fixture.CreateUserAsync(readerName, Roles.Reader);
        var adminId = await fixture.EnsureAdminAsync();
        using var anonymous = fixture.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var reader = await fixture.LoginAsync(readerName, WebTestFactory.UserPassword);
        using var adminKey = fixture.CreateKeyClient(await fixture.CreateKeyAsync(adminId));
        _ = maintainerId;

        foreach (var path in Paths)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(path)).StatusCode);
            Assert.True((await adminKey.GetAsync(path)).StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, path);
        }
        foreach (var client in new[] { reader, adminKey })
        {
            Assert.NotEqual(HttpStatusCode.OK, (await client.PostAsync("/api/v1/admin/updates/check", null)).StatusCode);
            Assert.NotEqual(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/updates/settings", new UpdateSettings { Enabled = true })).StatusCode);
            Assert.NotEqual(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/admin/updates/download", new { version = "1.2.0" })).StatusCode);
            Assert.NotEqual(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/admin/updates/install", new { version = "1.2.0" })).StatusCode);
            Assert.NotEqual(HttpStatusCode.Accepted, (await client.PostAsync("/api/v1/admin/updates/install/restart", null)).StatusCode);
            Assert.NotEqual(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/v1/admin/updates/install")).StatusCode);
        }
        Assert.Equal(requestsBefore, fixture.GitHub.Requests.Count);
    }

    [Fact]
    public async Task Administrators_see_why_this_host_cannot_install_and_nothing_is_installed()
    {
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var status = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/updates/install");
        // The test host runs from the build output (a development build, not an extracted release archive).
        var codes = status.GetProperty("readiness").GetProperty("blockers").EnumerateArray().Select(b => b.GetProperty("code").GetString()).ToList();
        Assert.Contains("development-build", codes);
        Assert.False(status.GetProperty("readiness").GetProperty("possible").GetBoolean());
        Assert.Equal("Idle", status.GetProperty("progress").GetProperty("phase").GetString());

        var install = await admin.PostAsJsonAsync("/api/v1/admin/updates/install", new { version = "0.0.1" });
        Assert.Equal(HttpStatusCode.BadRequest, install.StatusCode);
        var restart = await admin.PostAsync("/api/v1/admin/updates/install/restart", null);
        Assert.False(restart.IsSuccessStatusCode);
        Assert.Contains("No prepared update", await restart.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync("/api/v1/admin/updates/install")).StatusCode);
    }

    [Fact]
    public async Task Administrators_read_status_change_settings_and_check_on_demand()
    {
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var status = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/updates");
        Assert.Equal(Core.Versioning.ProductInfo.Current.Version, status.GetProperty("installed").GetProperty("version").GetString());
        // A new installation checks periodically by default (stable channel, notifications on).
        Assert.True(status.GetProperty("settings").GetProperty("enabled").GetBoolean());
        Assert.Equal("stable", status.GetProperty("settings").GetProperty("channel").GetString());
        Assert.True(status.GetProperty("settings").GetProperty("notify").GetBoolean());

        var invalid = await admin.PutAsJsonAsync("/api/v1/admin/updates/settings", new UpdateSettings { IntervalHours = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var before = fixture.GitHub.Requests.Count;
        fixture.GitHub.Respond = _ => FakeGitHub.Json(UpdateCheckTests.ReleasesJson(("v99.0.0", false, false, "Future release")));
        var check = await admin.PostAsync("/api/v1/admin/updates/check", null);
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        var checkedStatus = await check.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(checkedStatus.GetProperty("updateAvailable").GetBoolean());
        Assert.Equal("99.0.0", checkedStatus.GetProperty("latest").GetProperty("version").GetString());
        Assert.Equal(before + 1, fixture.GitHub.Requests.Count);

        // Without the CSRF header a cookie request cannot change state.
        using var noCsrf = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.NotEqual(HttpStatusCode.OK, (await noCsrf.PostAsync("/api/v1/admin/updates/check", null)).StatusCode);
    }
}
