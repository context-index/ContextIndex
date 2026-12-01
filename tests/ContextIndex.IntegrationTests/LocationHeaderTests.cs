// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Every <c>Location</c> header of a <c>201 Created</c> or <c>202 Accepted</c> response names a URL that answers <c>GET</c> with the
/// created resource (queuing an indexing run used to point to /api/v1/manage/runs/{id}, which did not exist).
/// </summary>
public sealed class LocationHeaderTests(LocationHeaderTests.Fixture fixture) : IClassFixture<LocationHeaderTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateIndexedProjectAsync("located", new Dictionary<string, string> { ["guide.md"] = "# Guide\n\nThe orders guide.\n" });
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<JsonElement> FollowAsync(HttpClient client, HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode}: {body}");
        var location = response.Headers.Location;
        Assert.NotNull(location);
        var followed = await client.GetAsync(location, TestContext.Current.CancellationToken);
        var text = await followed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(followed.StatusCode == HttpStatusCode.OK, $"GET {location}: {(int)followed.StatusCode} {text}");
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    [Fact]
    public async Task The_location_of_a_queued_indexing_run_is_the_run()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var response = await admin.PostAsJsonAsync("/api/v1/manage/projects/located/index", new { fullRebuild = false }, TestContext.Current.CancellationToken);
        var queued = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var detail = await FollowAsync(admin, response, HttpStatusCode.Accepted);
        Assert.Equal($"/api/v1/monitoring/indexing/runs/{queued.GetProperty("id").GetString()}", response.Headers.Location!.OriginalString);
        Assert.Equal(queued.GetProperty("id").GetString(), detail.GetProperty("run").GetProperty("id").GetString());
        Assert.Equal("located", detail.GetProperty("run").GetProperty("projectId").GetString());
    }

    [Fact]
    public async Task The_location_of_a_created_project_is_its_configuration()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var response = await admin.PostAsJsonAsync("/api/v1/manage/projects", new { id = "created-here", name = "Created here", folders = Array.Empty<object>() },
            TestContext.Current.CancellationToken);
        var project = await FollowAsync(admin, response, HttpStatusCode.Created);
        Assert.Equal("created-here", project.GetProperty("id").GetString());
        Assert.Equal("Created here", project.GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/manage/projects/no-such-project", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task The_location_of_a_created_reference_query_is_the_query()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var response = await admin.PostAsJsonAsync("/api/v1/admin/monitoring/reference-queries",
            new { query = "orders guide", expectedPath = "guide.md", projectId = "located", mode = "keyword" }, TestContext.Current.CancellationToken);
        var query = await FollowAsync(admin, response, HttpStatusCode.Created);
        Assert.Equal("orders guide", query.GetProperty("query").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/admin/monitoring/reference-queries/987654", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task The_location_of_a_created_webhook_is_the_webhook()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var current = await admin.GetFromJsonAsync<NotificationAdminView>("/api/v1/admin/notifications", Json, ct);
        current!.Settings.Webhooks.AllowInternalTargets = true;
        current.Settings.Webhooks.AllowHttp = true;
        Assert.True((await admin.PutAsJsonAsync("/api/v1/admin/notifications/settings", new NotificationSettingsUpdate { Settings = current.Settings }, Json, ct)).IsSuccessStatusCode);
        var response = await admin.PostAsJsonAsync("/api/v1/admin/notifications/webhooks",
            new WebhookRequest { Name = "located-hook", Url = "http://127.0.0.1:9/hook", Format = WebhookFormats.Slack }, Json, ct);
        var webhook = await FollowAsync(admin, response, HttpStatusCode.Created);
        Assert.Equal("located-hook", webhook.GetProperty("name").GetString());
        Assert.DoesNotContain("127.0.0.1:9/hook", webhook.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/admin/notifications/webhooks/{Guid.NewGuid()}", ct)).StatusCode);
    }
}
