// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The web host end to end: real HTTP API, MCP and search calls end up in the hourly buckets (through the existing request analytics and
/// usage events, no second instrumentation), the preview names no project, file, query or user, the administration API (status, preview,
/// on/off, send now, delete; RFC 7807 problems; audited), and the setup form's choice.
/// </summary>
public sealed class UsageStatisticsWebTests(UsageStatisticsWebTests.Fixture fixture) : IClassFixture<UsageStatisticsWebTests.Fixture>
{
    private const string SentinelProject = "sentinel-web-4c1d";
    private const string SentinelFile = "sentinel-payroll-notes.md";
    private const string SentinelQuery = "sentinelzebra quarterly payroll";

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public FakeUsageReceiver Receiver { get; } = new();
        public string AdminKey { get; private set; } = "";

        protected override IReadOnlyDictionary<string, string?> Settings =>
            new Dictionary<string, string?> { ["ContextIndex:UsageStatistics:Endpoint"] = FakeUsageReceiver.Endpoint };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddHttpClient(UsageReceiverClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Receiver);

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            await CreateIndexedProjectAsync(SentinelProject, new Dictionary<string, string>
            {
                [SentinelFile] = "# Payroll\n\nThe sentinelzebra quarterly payroll notes.\n",
            });
            AdminKey = await CreateKeyAsync(admin);
        }
    }

    [Fact]
    public async Task Real_api_mcp_and_search_calls_become_hourly_counters_without_any_name()
    {
        var service = fixture.Services.GetRequiredService<UsageStatisticsService>();
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        service.Clock = clock;
        await service.SetEnabledAsync(true, "test", null, TestContext.Current.CancellationToken);
        await service.DeleteLocalDataAsync("test", null, TestContext.Current.CancellationToken);

        var key = fixture.CreateKeyClient(fixture.AdminKey);
        var search = await key.GetAsync("/api/v1/search?q=" + Uri.EscapeDataString(SentinelQuery) + "&mode=keyword&project=" + SentinelProject,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.Contains(SentinelFile, await search.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await key.GetAsync("/api/v1/projects/" + SentinelProject + "-missing", TestContext.Current.CancellationToken)).StatusCode);
        WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(key, "search_knowledge", new { query = SentinelQuery, projectIds = new[] { SentinelProject } }), out var mcpError);
        Assert.False(mcpError);

        // The request analytics flush every 30 s and the usage events every 2 s; flush/wait instead of sleeping.
        await fixture.Services.GetRequiredService<TelemetryFlushService>().FlushAsync(TestContext.Current.CancellationToken);
        for (var i = 0; i < 100; i++)
        {
            using var scope = fixture.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            if (await db.UsageEvents.CountAsync(u => u.Operation == "search" && u.Channel == "mcp", TestContext.Current.CancellationToken) > 0
                && await db.UsageEvents.CountAsync(u => u.Operation == "search" && u.Channel == "api", TestContext.Current.CancellationToken) > 0) break;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        clock.Advance(TimeSpan.FromHours(2));
        var json = await service.PreviewJsonAsync(TestContext.Current.CancellationToken);
        foreach (var sentinel in new[] { SentinelProject, SentinelFile, SentinelQuery, "sentinel", "payroll", fixture.DataDirectory })
            Assert.DoesNotContain(sentinel, json, StringComparison.OrdinalIgnoreCase);
        using var report = JsonDocument.Parse(json);
        var counters = new Dictionary<string, long>();
        foreach (var bucket in report.RootElement.GetProperty("buckets").EnumerateArray())
            foreach (var counter in bucket.GetProperty("counters").EnumerateObject())
                counters[counter.Name] = counters.GetValueOrDefault(counter.Name) + counter.Value.GetInt64();
        Assert.True(counters.GetValueOrDefault("api.requests{group=search,status=2xx}") >= 1, json);
        Assert.True(counters.GetValueOrDefault("api.requests{group=projects,status=4xx}") >= 1, json);
        Assert.True(counters.GetValueOrDefault("mcp.tool_calls{tool=search_knowledge,transport=http}") >= 1, json);
        Assert.True(counters.GetValueOrDefault("mcp.http_requests{status=2xx}") >= 1, json);
        Assert.True(counters.GetValueOrDefault("search.requests{channel=api,mode=keyword}") >= 1, json);
        Assert.True(counters.Where(c => c.Key.StartsWith("search.requests{channel=mcp,", StringComparison.Ordinal)).Sum(c => c.Value) >= 1, json);
        Assert.True(report.RootElement.GetProperty("state").GetProperty("projects").GetInt32() >= 1);
        // The index totals are exact numbers, not ranges.
        var statistics = await fixture.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync([SentinelProject], TestContext.Current.CancellationToken);
        var state = report.RootElement.GetProperty("state");
        Assert.Equal("1", state.GetProperty("files").GetString());
        Assert.True(statistics.Sum(s => s.Chunks) > 0);
        Assert.Equal(statistics.Sum(s => s.Chunks).ToString(CultureInfo.InvariantCulture), state.GetProperty("chunks").GetString());
        Assert.Equal(statistics.Sum(s => s.Entities).ToString(CultureInfo.InvariantCulture), state.GetProperty("entities").GetString());
        Assert.Equal(statistics.Sum(s => s.Relations).ToString(CultureInfo.InvariantCulture), state.GetProperty("relations").GetString());
        Assert.Equal(1, report.RootElement.GetProperty("installation").GetProperty("uiLanguages").EnumerateObject().Sum(p => p.Value.GetInt32()));
        Assert.True(report.RootElement.GetProperty("state").GetProperty("requestAnalytics").GetBoolean());
    }

    [Fact]
    public async Task The_administration_api_shows_previews_switches_sends_and_deletes_with_problems_and_audit()
    {
        var service = fixture.Services.GetRequiredService<UsageStatisticsService>();
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        service.Clock = clock;
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var key = fixture.CreateKeyClient(fixture.AdminKey);
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/admin/usage-statistics", TestContext.Current.CancellationToken)).StatusCode);
        Assert.True((await key.GetAsync("/api/v1/admin/usage-statistics", TestContext.Current.CancellationToken)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var put = await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/enabled", new { enabled = false }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.False((await put.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("enabled").GetBoolean());
        var disabled = await admin.PostAsync("/api/v1/admin/usage-statistics/send", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, disabled.StatusCode);
        Assert.Equal("application/problem+json", disabled.Content.Headers.ContentType?.MediaType);
        Assert.Equal("usage-statistics-disabled", (await disabled.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/enabled", new { enabled = true }, TestContext.Current.CancellationToken)).StatusCode);
        clock.Advance(TimeSpan.FromHours(2));
        var preview = await admin.GetAsync("/api/v1/admin/usage-statistics/preview", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal("application/json", preview.Content.Headers.ContentType?.MediaType);
        Assert.Equal(2, (await preview.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("schema").GetInt32());

        var before = fixture.Receiver.Reports;
        var send = await admin.PostAsync("/api/v1/admin/usage-statistics/send", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
        var status = await send.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(UsageSendResults.Sent, status.GetProperty("lastResult").GetString());
        Assert.Equal("usage.example.test", status.GetProperty("endpointHost").GetString());
        Assert.True(fixture.Receiver.Reports > before);

        // State changes need the CSRF header.
        using var noCsrf = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.DeleteAsync("/api/v1/admin/usage-statistics/data", TestContext.Current.CancellationToken)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/admin/usage-statistics/data", TestContext.Current.CancellationToken)).StatusCode);
        var after = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/usage-statistics", TestContext.Current.CancellationToken);
        Assert.Equal(0, after.GetProperty("pendingBuckets").GetInt32() + after.GetProperty("sentBuckets").GetInt32());

        using var scope = fixture.Services.CreateScope();
        var actions = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("usage-statistics.")).Select(a => a.Action).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains("usage-statistics.disabled", actions);
        Assert.Contains("usage-statistics.enabled", actions);
        Assert.Contains("usage-statistics.sent", actions);
        Assert.Contains("usage-statistics.deleted", actions);
    }

    [Fact]
    public async Task The_feature_usage_switch_is_an_audited_api_and_api_calls_and_searches_are_counted()
    {
        var service = fixture.Services.GetRequiredService<UsageStatisticsService>();
        service.Clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        await service.SetEnabledAsync(true, "test", null, TestContext.Current.CancellationToken);
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var off = await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/feature-usage", new { enabled = false }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await off.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("featureUsage").GetBoolean());
        var counters = fixture.Services.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>();
        Assert.False(counters.Enabled);
        using var noCsrf = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await noCsrf.PutAsJsonAsync("/api/v1/admin/usage-statistics/feature-usage", new { enabled = true }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/feature-usage", new { enabled = true }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.True(counters.Enabled);

        var key = fixture.CreateKeyClient(fixture.AdminKey);
        Assert.Equal(HttpStatusCode.OK, (await key.GetAsync("/api/v1/search?q=" + Uri.EscapeDataString(SentinelQuery) + "&mode=keyword&project=" + SentinelProject,
            TestContext.Current.CancellationToken)).StatusCode);
        var snapshot = counters.Snapshot();
        Assert.True(snapshot.GetValueOrDefault("api:search") >= 1, string.Join(", ", snapshot.Keys));
        Assert.True(snapshot.GetValueOrDefault("feature:search.keyword") >= 1, string.Join(", ", snapshot.Keys));
        var json = await service.PreviewJsonAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"api:search\"", json, StringComparison.Ordinal);
        foreach (var sentinel in new[] { SentinelProject, SentinelFile, SentinelQuery, "sentinel", "payroll" })
            Assert.DoesNotContain(sentinel, json, StringComparison.OrdinalIgnoreCase);

        using var scope = fixture.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("usage-statistics.feature-usage-")).OrderBy(a => a.Id).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains(audit, a => a.Action == "usage-statistics.feature-usage-disabled" && a.Actor == "admin"
                                    && a.Details!.StartsWith("channel: api; FeatureUsage: true → false", StringComparison.Ordinal));
        Assert.Contains(audit, a => a.Action == "usage-statistics.feature-usage-enabled" && a.Details!.StartsWith("channel: api; FeatureUsage: false → true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_plugin_sharing_switch_is_read_and_set_through_an_audited_api()
    {
        var service = fixture.Services.GetRequiredService<UsageStatisticsService>();
        service.Clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        await service.SetEnabledAsync(true, "test", null, TestContext.Current.CancellationToken);
        // A plugin that was excluded and is not installed (the web host here has no plugins): it stays listed so that it can be switched on again.
        await service.SetPluginSharingAsync("acme.sentinel-plugin", share: false, "test", null, TestContext.Current.CancellationToken);
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);

        var list = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/usage-statistics/plugins", TestContext.Current.CancellationToken);
        Assert.True(list.GetProperty("usageStatistics").GetBoolean());
        Assert.True(list.GetProperty("featureUsage").GetBoolean());
        var entry = Assert.Single(list.GetProperty("plugins").EnumerateArray());
        Assert.Equal("acme.sentinel-plugin", entry.GetProperty("pluginId").GetString());
        Assert.False(entry.GetProperty("share").GetBoolean());
        Assert.False(entry.GetProperty("installed").GetBoolean());
        Assert.False(entry.GetProperty("reported").GetBoolean());
        Assert.Equal("totals", entry.GetProperty("reporting").GetString());

        // Unknown and malformed plugins are refused with a problem, a missing CSRF header with 403; nothing is audited for them.
        var missing = await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/plugins/acme.not-installed", new { enabled = false }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/plugins/" + Uri.EscapeDataString("bad id"), new { enabled = false }, TestContext.Current.CancellationToken)).StatusCode);
        using var noCsrf = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await noCsrf.PutAsJsonAsync("/api/v1/admin/usage-statistics/plugins/acme.sentinel-plugin", new { enabled = true }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Contains("acme.sentinel-plugin", (await service.GetSettingsAsync(TestContext.Current.CancellationToken)).ExcludedPlugins);

        var on = await admin.PutAsJsonAsync("/api/v1/admin/usage-statistics/plugins/acme.sentinel-plugin", new { enabled = true }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.True((await on.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("share").GetBoolean());
        Assert.Empty((await service.GetSettingsAsync(TestContext.Current.CancellationToken)).ExcludedPlugins);

        using var scope = fixture.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("usage-statistics.plugin-usage-") && a.Target == "acme.sentinel-plugin").OrderBy(a => a.Id).ToListAsync(TestContext.Current.CancellationToken);
        var api = Assert.Single(audit, a => a.Details!.StartsWith("channel: api; ", StringComparison.Ordinal));
        Assert.Equal("usage-statistics.plugin-usage-enabled", api.Action);
        Assert.Equal("admin", api.Actor);
        Assert.Equal("channel: api; Share usage statistics: false → true", api.Details);
        Assert.DoesNotContain(audit, a => a.Target == "acme.not-installed");
    }

    [Fact]
    public void Every_http_api_route_group_is_allow_listed()
    {
        var groups = fixture.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>().Select(e => e.RoutePattern.RawText ?? "")
            .Where(t => t.TrimStart('/').StartsWith("api/v1", StringComparison.OrdinalIgnoreCase))
            .Select(UsageClasses.RouteGroup).ToHashSet(StringComparer.Ordinal);
        var allowed = ContextIndex.Core.Usage.FeatureUsageKeys.Allowed[ContextIndex.Core.Usage.FeatureUsageKeys.Api];
        var missing = groups.Except(allowed, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Add to the api list of feature-usage-keys.json: " + string.Join(", ", missing.Select(m => "\"" + m + "\"")));
        Assert.Empty(allowed.Except(groups, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task The_setup_form_stores_the_usage_statistics_choice(bool share, bool features)
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("127.0.0.1");
        // The setup page's own step for the usage statistics opens once the setup token was accepted (the token step).
        var setupToken = factory.IssueSetupToken();
        var verify = await client.PostAsync("/account/setup/token/verify", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup"), ["setupToken"] = setupToken,
        }), TestContext.Current.CancellationToken);
        Assert.Equal("/account/setup?step=database", verify.Headers.Location?.ToString());
        var page = await (await client.GetAsync("/account/setup?step=usage", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        // Pre-selected, explained, with the link to the real preview.
        Assert.Contains("name=\"usageStatistics\"", page, StringComparison.Ordinal);
        Assert.Matches("data-testid=\"setup-usage-statistics-option\"[^>]*checked|checked[^>]*data-testid=\"setup-usage-statistics-option\"", page);
        Assert.Contains("/account/setup/usage-statistics", page, StringComparison.Ordinal);
        var previewPage = await client.GetAsync("/account/setup/usage-statistics", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, previewPage.StatusCode);
        var previewText = await previewPage.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("&quot;schema&quot;: 2", previewText, StringComparison.Ordinal);
        Assert.Contains("&quot;features&quot;", previewText, StringComparison.Ordinal);
        Assert.Matches("data-testid=\"setup-usage-feature-usage-option\"[^>]*checked|checked[^>]*data-testid=\"setup-usage-feature-usage-option\"", page);

        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup?step=token");
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["userName"] = "owner", ["displayName"] = "Owner",
            ["password"] = WebTestFactory.AdminPassword, ["confirmPassword"] = WebTestFactory.AdminPassword, ["setupToken"] = setupToken,
        };
        if (share) form["usageStatistics"] = "true";
        if (features) form["usageFeatureUsage"] = "true";
        var response = await client.PostAsync("/account/setup", new FormUrlEncodedContent(form), TestContext.Current.CancellationToken);
        Assert.Equal(WebTestFactory.AfterSetupLocation, response.Headers.Location?.ToString());
        var settings = await factory.Services.GetRequiredService<UsageStatisticsService>().GetSettingsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(share, settings.Enabled);
        Assert.Equal(features, settings.FeatureUsage);
        Assert.Equal("owner", settings.ChangedBy);
        using (var scope = factory.Services.CreateScope())
        {
            var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                .Where(a => a.Action.StartsWith("usage-statistics.")).OrderBy(a => a.Id).ToListAsync(TestContext.Current.CancellationToken);
            Assert.All(audit, a => Assert.StartsWith("channel: setup; ", a.Details, StringComparison.Ordinal));
            Assert.Equal(share ? "usage-statistics.enabled" : "usage-statistics.disabled", audit[0].Action);
            Assert.Equal(features ? "usage-statistics.feature-usage-enabled" : "usage-statistics.feature-usage-disabled", audit[1].Action);
        }
        // After the setup the anonymous preview is gone (administrators use Administration → Usage statistics).
        var later = await factory.CreateClientFrom("127.0.0.1").GetAsync("/account/setup/usage-statistics", TestContext.Current.CancellationToken);
        Assert.NotEqual(HttpStatusCode.OK, later.StatusCode);
    }
}
