// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// The monitoring HTTP API end to end: authorization of every endpoint (system analytics for administrators with a browser
/// session only, project data by project read permission), privacy (no query texts, URLs or key secrets), path redaction,
/// exports and concurrency of request analytics with indexing.
/// </summary>
public sealed class MonitoringApiTests(MonitoringApiTests.Fixture fixture) : IClassFixture<MonitoringApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";
        public string ReaderName { get; } = "mon-reader";
        public string MaintainerName { get; } = "mon-maintainer";
        public string BetaReaderName { get; } = "mon-beta-reader";
        public string AdminKey { get; private set; } = "";
        public string ReaderKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string>
            {
                ["guide.md"] = "# Guide\n\nThe orders guide. See [missing](missing-page.md).\n\n## 1 Orders\n\nThe dbo.Orders table stores orders.\n",
                ["schema.sql"] = "CREATE TABLE dbo.Orders (Id int NOT NULL PRIMARY KEY);\n",
            });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string> { ["beta.md"] = "# Beta\n\nBeta content.\n" });
            var reader = await CreateUserAsync(ReaderName, Roles.Reader);
            await GrantAsync("alpha", PrincipalType.User, reader, AccessLevel.Read);
            var maintainer = await CreateUserAsync(MaintainerName, Roles.Maintainer);
            await GrantAsync("alpha", PrincipalType.User, maintainer, AccessLevel.Manage);
            var betaReader = await CreateUserAsync(BetaReaderName, Roles.Reader);
            await GrantAsync("beta", PrincipalType.User, betaReader, AccessLevel.Read);
            AdminKey = await CreateKeyAsync(AdminId);
            ReaderKey = await CreateKeyAsync(reader);
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);

        public async Task<IndexRun> LastRunAsync(string projectId)
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IMonitoringDb>().IndexRuns.AsNoTracking()
                .Where(r => r.ProjectId == projectId && r.FinishedAt != null).OrderByDescending(r => r.QueuedAt).FirstAsync();
        }

        public async Task AddDiagnosticAsync(IndexRun run, DiagnosticSeverity severity, string stage, string? path, string message)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            db.IndexDiagnostics.Add(new IndexDiagnostic { RunId = run.Id, ProjectId = run.ProjectId, Severity = severity, Stage = stage, Path = path, Message = message });
            await db.SaveChangesAsync();
        }
    }

    private static readonly string[] AdminGets =
    [
        "/api/v1/admin/monitoring/settings",
        "/api/v1/admin/monitoring/dashboard",
        "/api/v1/admin/monitoring/resource-indicator",
        "/api/v1/admin/monitoring/resources",
        "/api/v1/admin/monitoring/resources/history?range=1h",
        "/api/v1/admin/monitoring/resources/gpus",
        "/api/v1/admin/monitoring/resources/limits",
        "/api/v1/admin/monitoring/requests?range=1h",
        "/api/v1/admin/monitoring/requests/export?range=1h&format=csv",
        "/api/v1/admin/monitoring/mcp?range=1h",
        "/api/v1/admin/monitoring/indexing",
        "/api/v1/admin/monitoring/search-quality",
        "/api/v1/admin/monitoring/reference-queries",
        "/api/v1/admin/monitoring/models",
        "/api/v1/admin/monitoring/budgets",
        "/api/v1/admin/monitoring/diagnostics-package",
    ];

    private static readonly string[] AdminPosts =
    [
        "/api/v1/admin/monitoring/alerts/evaluate",
        "/api/v1/admin/monitoring/retention/run",
        "/api/v1/admin/monitoring/reference-queries/evaluate",
    ];

    [Fact]
    public async Task System_analytics_require_an_administrator_browser_session()
    {
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var adminKey = fixture.CreateKeyClient(fixture.AdminKey);
        var reader = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        var maintainer = await fixture.LoginAsync(fixture.MaintainerName, WebTestFactory.UserPassword);
        var admin = await fixture.AdminAsync();
        foreach (var path in AdminGets)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode);
            Assert.True((await adminKey.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "API key: " + path);
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode);
            var response = await admin.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        }
        foreach (var path in AdminPosts)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(path, null, TestContext.Current.CancellationToken)).StatusCode);
            Assert.True((await adminKey.PostAsync(path, null, TestContext.Current.CancellationToken)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync(path, null, TestContext.Current.CancellationToken)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.PostAsync(path, null, TestContext.Current.CancellationToken)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync("/api/v1/admin/monitoring/settings", new MonitoringSettings(), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.PostAsJsonAsync("/api/v1/admin/monitoring/reference-queries",
            new { query = "x", expectedPath = "y" }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync("/api/v1/admin/monitoring/reference-queries/1", TestContext.Current.CancellationToken)).StatusCode);
        Assert.True((await adminKey.DeleteAsync("/api/v1/admin/monitoring/reference-queries/1", TestContext.Current.CancellationToken)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        // Without the CSRF header a cookie session cannot change anything.
        var noCsrf = fixture.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        Assert.Equal(HttpStatusCode.Redirect, (await WebTestFactory.PostLoginAsync(noCsrf, "admin", WebTestFactory.AdminPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PostAsync("/api/v1/admin/monitoring/retention/run", null, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Project_monitoring_follows_project_read_permission_and_rejects_api_keys()
    {
        var reader = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        var betaRun = await fixture.LastRunAsync("beta");
        var alphaRun = await fixture.LastRunAsync("alpha");
        foreach (var path in new[] { "/api/v1/monitoring/projects/alpha/indexing", "/api/v1/monitoring/projects/alpha/quality", "/api/v1/monitoring/projects/alpha/usage",
                     $"/api/v1/monitoring/indexing/runs/{alphaRun.Id}", $"/api/v1/monitoring/indexing/runs/{alphaRun.Id}/log",
                     $"/api/v1/monitoring/indexing/runs/{alphaRun.Id}/log/export?format=csv", "/api/v1/monitoring/notifications", "/api/v1/monitoring/indexing/runs" })
        {
            var response = await reader.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        }
        foreach (var path in new[] { "/api/v1/monitoring/projects/beta/indexing", "/api/v1/monitoring/projects/beta/quality", "/api/v1/monitoring/projects/beta/usage",
                     $"/api/v1/monitoring/indexing/runs/{betaRun.Id}", $"/api/v1/monitoring/indexing/runs/{betaRun.Id}/log",
                     $"/api/v1/monitoring/indexing/runs/{betaRun.Id}/log/export", "/api/v1/monitoring/indexing/runs?projectId=beta" })
            Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode);
        var runs = await reader.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/indexing/runs", TestContext.Current.CancellationToken);
        Assert.All(runs.GetProperty("items").EnumerateArray(), r => Assert.Equal("alpha", r.GetProperty("projectId").GetString()));
        // Per-user breakdowns are not available to project readers.
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.GetAsync("/api/v1/monitoring/projects/alpha/usage?groupBy=user", TestContext.Current.CancellationToken)).StatusCode);
        // The range picker's presets up to a year and custom from/to: a year reads the daily rollups, 100 days the daily ones too.
        var year = await reader.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/projects/alpha/usage?range=1y", TestContext.Current.CancellationToken);
        Assert.Equal(("1y", 1440), (year.GetProperty("range").GetString(), year.GetProperty("resolutionMinutes").GetInt32()));
        var to = DateTimeOffset.UtcNow.AddDays(-1);
        var custom = await reader.GetFromJsonAsync<JsonElement>(
            $"/api/v1/monitoring/projects/alpha/usage?from={Uri.EscapeDataString(to.AddDays(-100).ToString("o"))}&to={Uri.EscapeDataString(to.ToString("o"))}", TestContext.Current.CancellationToken);
        Assert.Equal(("custom", 1440), (custom.GetProperty("range").GetString(), custom.GetProperty("resolutionMinutes").GetInt32()));
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.GetAsync(
            $"/api/v1/monitoring/projects/alpha/usage?from={Uri.EscapeDataString(to.ToString("o"))}&to={Uri.EscapeDataString(to.AddDays(-1).ToString("o"))}", TestContext.Current.CancellationToken)).StatusCode);
        var ownChat = await reader.GetFromJsonAsync<JsonElement>(
            $"/api/v1/chat/usage?from={Uri.EscapeDataString(to.AddDays(-10).ToString("o"))}&to={Uri.EscapeDataString(to.ToString("o"))}", TestContext.Current.CancellationToken);
        Assert.Equal("custom", ownChat.GetProperty("range").GetString());

        var key = fixture.CreateKeyClient(fixture.ReaderKey);
        foreach (var path in new[] { "/api/v1/monitoring/projects/alpha/indexing", "/api/v1/monitoring/notifications", $"/api/v1/monitoring/indexing/runs/{alphaRun.Id}/log" })
            Assert.True((await key.GetAsync(path, TestContext.Current.CancellationToken)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, path);
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/monitoring/notifications", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Request_analytics_store_route_templates_and_caller_ids_but_no_queries_urls_or_secrets()
    {
        var key = fixture.CreateKeyClient(fixture.AdminKey);
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await key.GetAsync("/api/v1/search?q=zebraprivatequery&project=alpha", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await key.GetAsync("/api/v1/projects/alpha", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await key.GetAsync("/api/v1/does-not-exist/zebraprivatepath", TestContext.Current.CancellationToken)).StatusCode);
        var admin = await fixture.AdminAsync();
        var analytics = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/requests?channel=api&range=1h&groupBy=operation", TestContext.Current.CancellationToken);
        var groups = analytics.GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("key").GetString()!, g => g.GetProperty("stats"));
        Assert.True(groups["GET /api/v1/search"].GetProperty("requests").GetInt64() >= 3);
        Assert.True(groups["GET /api/v1/projects/{projectId}"].GetProperty("requests").GetInt64() >= 1);
        Assert.True(groups.ContainsKey("(unmatched)"));
        Assert.True(analytics.GetProperty("totals").GetProperty("p95Ms").GetDouble() > 0);

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            var keyId = (await scope.ServiceProvider.GetRequiredService<IIdentityDb>().ApiKeys.AsNoTracking().FirstAsync(k => k.OwnerUserId == fixture.AdminId,
                TestContext.Current.CancellationToken)).Id.ToString();
            var rows = await db.RequestMetrics.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(rows, r => r.ApiKeyId == keyId && r.AuthMethod == "api_key" && r.ProjectId == "alpha");
            var stored = JsonSerializer.Serialize(rows) + JsonSerializer.Serialize(await db.UsageEvents.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
            Assert.DoesNotContain("zebraprivate", stored, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(fixture.AdminKey, stored, StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AdminKey[..12], stored, StringComparison.Ordinal);
        }

        var byKey = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/requests?channel=api&range=1h&groupBy=apiKey", TestContext.Current.CancellationToken);
        Assert.Contains(byKey.GetProperty("groups").EnumerateArray(), g => g.GetProperty("key").GetString() != "(none)");
        var csv = await admin.GetStringAsync("/api/v1/admin/monitoring/requests/export?channel=api&range=1h&format=csv", TestContext.Current.CancellationToken);
        Assert.StartsWith("group,requests,", csv, StringComparison.Ordinal);
        Assert.Contains("GET /api/v1/search", csv, StringComparison.Ordinal);
        var json = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/requests/export?channel=api&range=24h&format=json&groupBy=status", TestContext.Current.CancellationToken);
        Assert.Equal(60, json.GetProperty("resolutionMinutes").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/monitoring/requests?groupBy=url", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/monitoring/requests?range=5y", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Mcp_tool_calls_and_rejected_mcp_requests_are_recorded()
    {
        var key = fixture.CreateKeyClient(fixture.AdminKey);
        var response = await WebTestFactory.CallMcpToolAsync(key, "search_knowledge", new { query = "orders", projectIds = new[] { "alpha" } });
        Assert.False(response.TryGetProperty("error", out _));
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("{}", Encoding.UTF8, "application/json") })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);

        var admin = await fixture.AdminAsync();
        var mcp = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/mcp?range=1h", TestContext.Current.CancellationToken);
        var tool = mcp.GetProperty("tools").GetProperty("groups").EnumerateArray().Single(g => g.GetProperty("key").GetString() == "search_knowledge").GetProperty("stats");
        Assert.True(tool.GetProperty("requests").GetInt64() >= 1);
        Assert.True(tool.GetProperty("estimatedTokens").GetInt64() > 0);
        Assert.True(tool.GetProperty("responseBytes").GetInt64() > 0);
        Assert.True(tool.GetProperty("requestBytes").GetInt64() > 0);
        Assert.Contains(mcp.GetProperty("byTransport").EnumerateArray(), g => g.GetProperty("key").GetString() == "http");
        Assert.Contains(mcp.GetProperty("byProject").EnumerateArray(), g => g.GetProperty("key").GetString() == "alpha");
        Assert.Contains(mcp.GetProperty("byClient").EnumerateArray(), g => g.GetProperty("key").GetString()!.StartsWith("api-key:", StringComparison.Ordinal));
        Assert.True(mcp.GetProperty("endpoint").GetProperty("authFailures").GetInt64() >= 1);
        Assert.True(mcp.GetProperty("activeHttpClients").GetInt32() >= 1);
    }

    [Fact]
    public async Task Run_logs_redact_server_paths_for_readers_and_in_exports_but_not_for_managers()
    {
        var run = await fixture.LastRunAsync("alpha");
        var folder = Path.Combine(fixture.Root, "sources", "alpha");
        await fixture.AddDiagnosticAsync(run, DiagnosticSeverity.Error, "read", "guide.md", $"Could not read file: Access to the path '{Path.Combine(folder, "guide.md")}' is denied.");
        var reader = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        var maintainer = await fixture.LoginAsync(fixture.MaintainerName, WebTestFactory.UserPassword);

        var readerLog = await reader.GetStringAsync($"/api/v1/monitoring/indexing/runs/{run.Id}/log?level=debug", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(fixture.Root, Unescape(readerLog), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<alpha/src>", Unescape(readerLog), StringComparison.Ordinal);
        Assert.Contains("\"pathsRedacted\":true", readerLog, StringComparison.Ordinal);
        Assert.Contains("\"level\":\"Debug\"", readerLog, StringComparison.Ordinal);
        var managerLog = await maintainer.GetStringAsync($"/api/v1/monitoring/indexing/runs/{run.Id}/log?level=error", TestContext.Current.CancellationToken);
        Assert.Contains(folder, Unescape(managerLog), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"level\":\"Debug\"", managerLog, StringComparison.Ordinal);

        foreach (var format in new[] { "csv", "json" })
        {
            var export = await maintainer.GetAsync($"/api/v1/monitoring/indexing/runs/{run.Id}/log/export?format={format}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
            Assert.NotNull(export.Content.Headers.ContentDisposition?.FileName);
            var text = Unescape(await export.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.DoesNotContain(fixture.Root, text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("guide.md", text, StringComparison.Ordinal);
        }
        var filtered = await maintainer.GetFromJsonAsync<JsonElement>($"/api/v1/monitoring/indexing/runs/{run.Id}/log?file=guide&level=warning", TestContext.Current.CancellationToken);
        Assert.All(filtered.GetProperty("items").EnumerateArray(), e => Assert.Equal("guide.md", e.GetProperty("path").GetString()));
        var detail = await reader.GetFromJsonAsync<JsonElement>($"/api/v1/monitoring/indexing/runs/{run.Id}", TestContext.Current.CancellationToken);
        Assert.True(detail.GetProperty("failedFiles").GetInt32() >= 1);
        Assert.False(detail.GetProperty("canManage").GetBoolean());
        Assert.True(detail.GetProperty("run").GetProperty("timings").GetProperty("peakWorkingSetBytes").GetInt64() > 0);
        var byFile = await reader.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/indexing/runs?file=guide.md&status=Succeeded", TestContext.Current.CancellationToken);
        Assert.Contains(byFile.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetGuid() == run.Id);
    }

    [Fact]
    public async Task Failed_files_can_be_retried_by_project_managers_only()
    {
        var run = await fixture.LastRunAsync("alpha");
        await fixture.AddDiagnosticAsync(run, DiagnosticSeverity.Error, "store", "schema.sql", "Store failed.");
        var reader = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync($"/api/v1/monitoring/indexing/runs/{run.Id}/retry-failed", null, TestContext.Current.CancellationToken)).StatusCode);
        var maintainer = await fixture.LoginAsync(fixture.MaintainerName, WebTestFactory.UserPassword);
        var response = await maintainer.PostAsync($"/api/v1/monitoring/indexing/runs/{run.Id}/retry-failed", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Contains("schema.sql", result.GetProperty("retriedFiles").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal("alpha", result.GetProperty("run").GetProperty("projectId").GetString());
        var betaRun = await fixture.LastRunAsync("beta");
        Assert.Equal(HttpStatusCode.NotFound, (await maintainer.PostAsync($"/api/v1/monitoring/indexing/runs/{betaRun.Id}/retry-failed", null, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Alerts_raise_project_notifications_visible_to_project_readers_only()
    {
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            db.IndexRuns.Add(new IndexRun
            {
                ProjectId = "beta", Status = IndexRunStatus.Failed, QueuedAt = DateTimeOffset.UtcNow, StartedAt = DateTimeOffset.UtcNow,
                FinishedAt = DateTimeOffset.UtcNow.AddSeconds(1), Error = "boom",
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<NotificationService>().RaiseAsync("system:test", "test.system", "info", "System test", "only admins",
                null, TestContext.Current.CancellationToken);
        }
        var admin = await fixture.AdminAsync();
        var evaluated = await admin.PostAsync("/api/v1/admin/monitoring/alerts/evaluate", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, evaluated.StatusCode);
        var open = await evaluated.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var failed = open.GetProperty("items").EnumerateArray().Single(n => n.GetProperty("kind").GetString() == NotificationKinds.IndexingFailed && n.GetProperty("projectId").GetString() == "beta");

        var betaReader = await fixture.LoginAsync(fixture.BetaReaderName, WebTestFactory.UserPassword);
        var betaList = await betaReader.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/notifications", TestContext.Current.CancellationToken);
        Assert.Contains(betaList.GetProperty("items").EnumerateArray(), n => n.GetProperty("id").GetInt64() == failed.GetProperty("id").GetInt64());
        Assert.DoesNotContain(betaList.GetProperty("items").EnumerateArray(), n => n.GetProperty("kind").GetString() == "test.system");
        var alphaReader = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        var alphaList = await alphaReader.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/notifications", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(alphaList.GetProperty("items").EnumerateArray(), n => n.GetProperty("projectId").GetString() == "beta" || n.GetProperty("kind").GetString() == "test.system");
        Assert.Equal(HttpStatusCode.Forbidden, (await betaReader.PostAsync($"/api/v1/monitoring/notifications/{failed.GetProperty("id").GetInt64()}/acknowledge", null,
            TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/monitoring/notifications/{failed.GetProperty("id").GetInt64()}/acknowledge", null,
            TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Settings_are_validated_and_audited()
    {
        var admin = await fixture.AdminAsync();
        var settings = await admin.GetFromJsonAsync<MonitoringSettings>("/api/v1/admin/monitoring/settings", TestContext.Current.CancellationToken);
        Assert.NotNull(settings);
        settings!.RawMetricsRetentionDays = 0;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/admin/monitoring/settings", settings, TestContext.Current.CancellationToken)).StatusCode);
        settings.RawMetricsRetentionDays = 7;
        settings.SlowRequestWarningMs = 2500;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/admin/monitoring/settings", settings, TestContext.Current.CancellationToken)).StatusCode);
        var audit = await admin.GetStringAsync("/api/v1/admin/audit", TestContext.Current.CancellationToken);
        Assert.Contains("monitoring-settings.updated", audit, StringComparison.Ordinal);
        Assert.Contains("SlowRequestWarningMs", audit, StringComparison.Ordinal);
        settings.SlowRequestWarningMs = 3000;
        await admin.PutAsJsonAsync("/api/v1/admin/monitoring/settings", settings, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Diagnostics_package_contains_health_and_errors_without_secrets_or_server_paths()
    {
        var run = await fixture.LastRunAsync("alpha");
        await fixture.AddDiagnosticAsync(run, DiagnosticSeverity.Error, "read", "guide.md", $"Failed at {Path.Combine(fixture.Root, "sources", "alpha", "guide.md")} (home {Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)})");
        var admin = await fixture.AdminAsync();
        var response = await admin.GetAsync("/api/v1/admin/monitoring/diagnostics-package", TestContext.Current.CancellationToken);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken), ZipArchiveMode.Read);
        Assert.Equal(["README.txt", "diagnostics.json", "indexing-runs.csv", "recent-errors.csv"], zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        var all = new StringBuilder();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            all.Append(Unescape(await reader.ReadToEndAsync(TestContext.Current.CancellationToken)));
        }
        var text = all.ToString();
        Assert.DoesNotContain(fixture.Root, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.DataDirectory, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.AdminKey, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Data Source=", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<alpha/src>", text, StringComparison.Ordinal);
        Assert.Contains("\"databaseProvider\": \"Sqlite\"", text, StringComparison.Ordinal);
        Assert.Contains("ContextIndex.Modules.Monitoring", text, StringComparison.Ordinal);
        var audit = await admin.GetStringAsync("/api/v1/admin/audit", TestContext.Current.CancellationToken);
        Assert.Contains("diagnostics.exported", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Diagnostics_package_as_html_and_pdf_has_the_same_content_and_redaction_as_the_zip()
    {
        var run = await fixture.LastRunAsync("alpha");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        await fixture.AddDiagnosticAsync(run, DiagnosticSeverity.Error, "parse", "guide.md", $"Broken table in {Path.Combine(fixture.Root, "sources", "alpha", "guide.md")} (cache {Path.Combine(home, ".cache", "x")})");
        var admin = await fixture.AdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var secrets = new[] { fixture.Root, fixture.DataDirectory, home + Path.DirectorySeparatorChar, fixture.AdminKey, fixture.ReaderKey, "Data Source=", "Password=" };

        var zipResponse = await admin.GetAsync("/api/v1/admin/monitoring/diagnostics-package?format=zip", ct);
        Assert.Equal("application/zip", zipResponse.Content.Headers.ContentType?.MediaType);
        using var zip = new ZipArchive(await zipResponse.Content.ReadAsStreamAsync(ct), ZipArchiveMode.Read);
        var zipText = new StringBuilder();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            zipText.Append(Unescape(await reader.ReadToEndAsync(ct)));
        }

        var htmlResponse = await admin.GetAsync("/api/v1/admin/monitoring/diagnostics-package?format=html", ct);
        Assert.Equal("text/html", htmlResponse.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".html", htmlResponse.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
        var html = System.Net.WebUtility.HtmlDecode(await htmlResponse.Content.ReadAsStringAsync(ct));

        var pdfResponse = await admin.GetAsync("/api/v1/admin/monitoring/diagnostics-package?format=pdf", ct);
        Assert.True(pdfResponse.IsSuccessStatusCode, await pdfResponse.Content.ReadAsStringAsync(ct));
        Assert.Equal("application/pdf", pdfResponse.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfResponse.Content.ReadAsByteArrayAsync(ct);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));
        var pdf = Reports.PdfText.Extract(pdfBytes).Replace("- ", "-", StringComparison.Ordinal);

        foreach (var (format, text) in new[] { ("zip", zipText.ToString()), ("html", html), ("pdf", pdf) })
        {
            foreach (var secret in secrets) Assert.False(text.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{format} contains '{secret}'");
            // The same redaction placeholder in every format.
            Assert.True(text.Contains("<alpha/src>", StringComparison.Ordinal), $"{format} lacks the redacted path");
        }
        // The same facts: the version, the providers and the sections of the report.
        var version = System.Text.Json.JsonDocument.Parse(zip.GetEntry("diagnostics.json")!.Open()).RootElement.GetProperty("version").GetString()!;
        Assert.Contains(version, html, StringComparison.Ordinal);
        Assert.Contains(version, pdf, StringComparison.Ordinal);
        foreach (var heading in new[] { "System", "Configuration", "Database and storage", "Indexing", "Alerts", "Resources", "AI runtime and GPU", "Plugins", "Recent errors" })
        {
            Assert.Contains(heading, html, StringComparison.Ordinal);
            Assert.Contains(heading, pdf, StringComparison.Ordinal);
        }
        Assert.Contains("aiRuntime", zipText.ToString(), StringComparison.Ordinal);
        Assert.Contains("resourceSummary", zipText.ToString(), StringComparison.Ordinal);
        // Self-contained: inline CSS, no scripts, no external requests.
        var raw = await htmlResponse.Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("<script", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"(src|href)\s*=\s*""(https?:)?//", raw);
        Assert.DoesNotContain("<link", raw, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<style>", raw, StringComparison.Ordinal);

        // In the administrator's UI language (the culture cookie): Arabic is right to left, in HTML and in the PDF (shaped Arabic text).
        await admin.GetAsync("/culture/set?culture=ar&returnUrl=/", ct);
        var arabicHtml = await admin.GetStringAsync("/api/v1/admin/monitoring/diagnostics-package?format=html", ct);
        Assert.Contains("dir=\"rtl\"", arabicHtml, StringComparison.Ordinal);
        Assert.Contains("lang=\"ar\"", arabicHtml, StringComparison.Ordinal);
        Assert.Contains(System.Net.WebUtility.HtmlEncode("تقرير تشخيص ContextIndex"), arabicHtml, StringComparison.Ordinal);
        var arabicPdf = await admin.GetByteArrayAsync("/api/v1/admin/monitoring/diagnostics-package?format=pdf", ct);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(arabicPdf, 0, 4));
        await admin.GetAsync("/culture/set?culture=de&returnUrl=/", ct);
        var germanHtml = await admin.GetStringAsync("/api/v1/admin/monitoring/diagnostics-package?format=html", ct);
        Assert.Contains("Datenbank und Speicher", germanHtml, StringComparison.Ordinal);
        await admin.GetAsync("/culture/set?culture=en&returnUrl=/", ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/monitoring/diagnostics-package?format=docx", ct)).StatusCode);
    }

    [Fact]
    public async Task Dashboard_resources_quality_models_and_budgets_answer()
    {
        var admin = await fixture.AdminAsync();
        var resources = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/resources", TestContext.Current.CancellationToken);
        Assert.Equal(Environment.ProcessorCount, resources.GetProperty("cpu").GetProperty("logicalCores").GetInt32());
        Assert.True(resources.GetProperty("memory").GetProperty("processWorkingSetBytes").GetInt64() > 0);
        var indicator = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/resource-indicator", TestContext.Current.CancellationToken);
        Assert.Contains(indicator.GetProperty("status").GetString(), new[] { "ok", "warning" });
        var history = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/resources/history?range=1h&metric=process.memory.working_set_bytes", TestContext.Current.CancellationToken);
        var series = Assert.Single(history.GetProperty("series").EnumerateArray());
        Assert.True(series.GetProperty("points").GetArrayLength() >= 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/monitoring/resources/history?metric=unknown", TestContext.Current.CancellationToken)).StatusCode);
        // The GPU/NPU list is the System monitor's (any hardware: the list is empty on a machine without GPU).
        var gpus = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/resources/gpus?window=30", TestContext.Current.CancellationToken);
        Assert.Equal(30, gpus.GetProperty("windowSeconds").GetInt32());
        Assert.False(string.IsNullOrEmpty(gpus.GetProperty("status").GetString()));
        foreach (var device in gpus.GetProperty("devices").EnumerateArray())
        {
            Assert.False(string.IsNullOrEmpty(device.GetProperty("id").GetString()));
            Assert.Contains(device.GetProperty("kind").GetString(), new[] { "gpu", "npu" });
            Assert.Contains(device.GetProperty("deviceType").GetString(), new[] { "discrete", "integrated", "npu", "unknown" });
            Assert.True(device.TryGetProperty("hasUtilization", out _));
        }
        Assert.Equal(JsonValueKind.Object, gpus.GetProperty("averageUtilizationPercent").ValueKind);
        // The resource limits: the effective limit per feature and every device of the list with its limit and use (any hardware).
        var limits = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/resources/limits", TestContext.Current.CancellationToken);
        Assert.InRange(limits.GetProperty("gpuLimitPercent").GetInt32(), 10, 100);
        Assert.Equal(["indexing", "embedding", "chat", "reranking"], limits.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("feature").GetString()));
        Assert.Equal(gpus.GetProperty("devices").GetArrayLength(), limits.GetProperty("devices").EnumerateArray()
            .Count(d => gpus.GetProperty("devices").EnumerateArray().Any(g => g.GetProperty("id").GetString() == d.GetProperty("id").GetString())));
        Assert.Equal(JsonValueKind.Array, limits.GetProperty("warnings").ValueKind);

        var dashboard = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/dashboard", TestContext.Current.CancellationToken);
        Assert.True(dashboard.GetProperty("projects").GetProperty("total").GetInt32() >= 2);
        Assert.True(dashboard.GetProperty("knowledge").GetProperty("documents").GetInt64() >= 3);
        Assert.True(dashboard.GetProperty("monitoringEnabled").GetBoolean());

        var quality = await admin.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/projects/alpha/quality", TestContext.Current.CancellationToken);
        Assert.True(quality.GetProperty("brokenDocumentReferences").GetInt32() >= 1);
        var indexing = await admin.GetFromJsonAsync<JsonElement>("/api/v1/monitoring/projects/alpha/indexing", TestContext.Current.CancellationToken);
        Assert.Equal(2, indexing.GetProperty("files").GetProperty("indexed").GetInt64());
        var models = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/models", TestContext.Current.CancellationToken);
        Assert.NotEmpty(models.GetProperty("profiles").EnumerateArray());
        var budgets = await admin.GetStringAsync("/api/v1/admin/monitoring/budgets", TestContext.Current.CancellationToken);
        Assert.Contains("API and MCP requests per minute", budgets, StringComparison.Ordinal);
        Assert.Contains("Concurrent indexing runs", budgets, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reference_queries_and_search_quality_signals()
    {
        var admin = await fixture.AdminAsync();
        var created = await admin.PostAsJsonAsync("/api/v1/admin/monitoring/reference-queries",
            new { query = "orders table", expectedPath = "schema.sql", projectId = "alpha", mode = "keyword" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/admin/monitoring/reference-queries",
            new { query = "", expectedPath = "x" }, TestContext.Current.CancellationToken)).StatusCode);
        var evaluation = await (await admin.PostAsync("/api/v1/admin/monitoring/reference-queries/evaluate", null, TestContext.Current.CancellationToken))
            .Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var item = evaluation.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetInt64() == id);
        Assert.InRange(item.GetProperty("lastRank").GetInt32(), 1, 10);
        Assert.True(evaluation.GetProperty("hitAt10Percent").GetDouble() > 0);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/search?q=qqzzxxnothing&mode=keyword&project=alpha", TestContext.Current.CancellationToken)).StatusCode);
        // Usage events are flushed every 2 s.
        JsonElement report = default;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            report = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/monitoring/search-quality?days=1", TestContext.Current.CancellationToken);
            if (report.GetProperty("zeroResults").GetInt64() >= 1) break;
            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
        Assert.True(report.GetProperty("zeroResults").GetInt64() >= 1);
        Assert.Empty(report.GetProperty("topZeroResultQueries").EnumerateArray()); // query text recording is off
        Assert.Contains(report.GetProperty("latencyByMode").EnumerateArray(), m => m.GetProperty("name").GetString() == "keyword");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/admin/monitoring/reference-queries/{id}", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/admin/monitoring/reference-queries/{id}", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_requests_during_indexing_are_all_counted()
    {
        var reader = await fixture.CreateUserAsync("mon-concurrency", Roles.Reader);
        await fixture.GrantAsync("alpha", PrincipalType.User, reader, AccessLevel.Read);
        var key = fixture.CreateKeyClient(await fixture.CreateKeyAsync(reader));
        var maintainer = await fixture.LoginAsync(fixture.MaintainerName, WebTestFactory.UserPassword);
        var index = maintainer.PostAsJsonAsync("/api/v1/manage/projects/alpha/index", new { fullRebuild = true }, TestContext.Current.CancellationToken);
        var searches = Enumerable.Range(0, 40).Select(i => key.GetAsync($"/api/v1/search?q=orders{i % 5}&project=alpha", TestContext.Current.CancellationToken)).ToList();
        var responses = await Task.WhenAll(searches);
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(HttpStatusCode.Accepted, (await index).StatusCode);

        string keyId;
        using (var scope = fixture.Services.CreateScope())
            keyId = (await scope.ServiceProvider.GetRequiredService<IIdentityDb>().ApiKeys.AsNoTracking().FirstAsync(k => k.OwnerUserId == reader,
                TestContext.Current.CancellationToken)).Id.ToString();
        var admin = await fixture.AdminAsync();
        var analytics = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/monitoring/requests?channel=api&range=1h&apiKeyId={keyId}&operation=GET%20/api/v1/search",
            TestContext.Current.CancellationToken);
        Assert.Equal(40, analytics.GetProperty("totals").GetProperty("requests").GetInt64());
        Assert.Equal(0, analytics.GetProperty("totals").GetProperty("failures").GetInt64());
    }

    /// <summary>JSON escapes backslashes of Windows paths; compare against the unescaped text.</summary>
    private static string Unescape(string json) => json.Replace("\\\\", "\\", StringComparison.Ordinal);
}
