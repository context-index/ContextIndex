// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.TokenAnalytics;

/// <summary>
/// The token analytics through the web host: REST searches, context reads of the API and MCP tool calls become records with the caller's
/// client (API key) and no content; the administrators' summary, export and deletion endpoints; every user's own usage endpoint and the
/// read-only MCP summary tool.
/// </summary>
public sealed class TokenAnalyticsApiTests(TokenAnalyticsApiTests.Fixture fixture) : IClassFixture<TokenAnalyticsApiTests.Fixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Marker = "quokkaharbor4402";

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";
        public string ReaderId { get; private set; } = "";
        public string AdminKey { get; private set; } = "";
        public string ReaderKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string>
            {
                [$"guide-{Marker}.md"] = $"# Guide\n\nThe orders guide explains how orders ship. {Marker}\n\n## Orders\n\nOrders ship daily.\n",
            });
            ReaderId = await CreateUserAsync("tokens-reader", Roles.Reader);
            await GrantAsync("alpha", PrincipalType.User, ReaderId, AccessLevel.Read);
            AdminKey = await CreateKeyAsync(AdminId);
            ReaderKey = await CreateKeyAsync(ReaderId);
        }

        public async Task<List<TokenUsageRecord>> FlushAndReadAsync()
        {
            await Services.GetRequiredService<TokenAnalyticsRecorder>().FlushAsync(CancellationToken.None);
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().TokenUsage.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
        }
    }

    [Fact]
    public async Task Searches_api_reads_and_mcp_calls_are_recorded_with_the_api_key_and_without_content()
    {
        var key = fixture.CreateKeyClient(fixture.ReaderKey);
        var keyId = await KeyIdAsync(fixture.ReaderId);
        var before = (await fixture.FlushAndReadAsync()).Count;
        Assert.Equal(HttpStatusCode.OK, (await key.GetAsync($"/api/v1/search?q=orders+{Marker}&project=alpha", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await key.GetAsync("/api/v1/projects/alpha/documents", Ct)).StatusCode);
        var mcp = await WebTestFactory.CallMcpToolAsync(key, "find_entities", new { name = "Orders", projectIds = new[] { "alpha" } });
        Assert.False(mcp.TryGetProperty("error", out _));

        var records = (await fixture.FlushAndReadAsync()).Skip(before).ToList();
        var search = Assert.Single(records, r => r.Operation.StartsWith("search-", StringComparison.Ordinal));
        Assert.Equal(("api", "alpha", fixture.ReaderId), (search.Channel, search.ProjectId, search.UserId));
        Assert.True(search.NaiveTokens > 0 && search.ResultCount > 0);
        var read = Assert.Single(records, r => r.Operation == "GET /api/v1/projects/{projectId}/documents");
        Assert.Equal(("api", "alpha"), (read.Channel, read.ProjectId));
        Assert.True(read.ReturnedTokens > 0);
        var tool = Assert.Single(records, r => r.Operation == "find_entities");
        Assert.Equal("mcp", tool.Channel);
        Assert.All(new[] { search, read, tool }, r => Assert.Equal((TokenClientKinds.ApiKey, keyId), (r.ClientKind, r.ClientId)));
        Assert.DoesNotContain(Marker, JsonSerializer.Serialize(records), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Administrators_read_export_and_delete_others_see_only_their_own_usage()
    {
        var reader = fixture.CreateKeyClient(fixture.ReaderKey);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/search?q=orders&project=alpha", Ct)).StatusCode);
        await fixture.FlushAndReadAsync();

        foreach (var path in new[] { "/api/v1/admin/token-analytics/summary", "/api/v1/admin/token-analytics/export" })
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(path, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync("/api/v1/admin/token-analytics", Ct)).StatusCode);

        var own = JsonDocument.Parse(await reader.GetStringAsync("/api/v1/account/usage/tokens?range=7d", Ct)).RootElement;
        Assert.True(own.GetProperty("ownOnly").GetBoolean());
        Assert.True(own.GetProperty("totals").GetProperty("calls").GetInt64() >= 1);
        Assert.True(!own.TryGetProperty("overhead", out var overhead) || overhead.ValueKind == JsonValueKind.Null);
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.GetAsync("/api/v1/account/usage/tokens?range=2w", Ct)).StatusCode);

        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var summary = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/admin/token-analytics/summary?range=30d&channel=api", Ct)).RootElement;
        Assert.False(summary.GetProperty("ownOnly").GetBoolean());
        Assert.True(summary.GetProperty("enabled").GetBoolean());
        Assert.True(summary.GetProperty("overhead").GetProperty("recorded").GetInt64() >= 1);
        Assert.All(summary.GetProperty("byChannel").EnumerateArray(), c => Assert.Equal("api", c.GetProperty("channel").GetString()));

        var csv = await admin.GetAsync($"/api/v1/admin/token-analytics/export?kind=records&format=csv&range=7d&userId={fixture.ReaderId}", Ct);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("contextindex-token-records-", csv.Content.Headers.ContentDisposition?.FileNameStar ?? csv.Content.Headers.ContentDisposition?.FileName?.Trim('"'),
            StringComparison.Ordinal);
        var lines = (await csv.Content.ReadAsStringAsync(Ct)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.Length >= 2);
        Assert.All(lines.Skip(1), l => Assert.Contains(fixture.ReaderId, l, StringComparison.Ordinal));
        var daily = await admin.GetAsync("/api/v1/admin/token-analytics/export?kind=daily&format=json&range=all", Ct);
        Assert.Equal("application/json", daily.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/token-analytics/export?format=xml", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync("/api/v1/admin/token-analytics?from=2026-11-01", Ct)).StatusCode);

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        var deleted = JsonDocument.Parse(await (await admin.DeleteAsync($"/api/v1/admin/token-analytics?from={today}&to={today}", Ct)).Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.True(deleted.GetProperty("records").GetInt32() >= 1);
        Assert.DoesNotContain(await fixture.FlushAndReadAsync(), r => r.Day == DateOnly.FromDateTime(DateTime.UtcNow).DayNumber && r.UserId == fixture.ReaderId
            && r.Operation.StartsWith("search-", StringComparison.Ordinal));

        using var scope = fixture.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action.StartsWith("token-analytics.")).Select(a => a.Action).ToListAsync(Ct);
        Assert.Contains("token-analytics.exported", audit);
        Assert.Contains("token-analytics.deleted", audit);
    }

    [Fact]
    public async Task The_mcp_summary_tool_is_read_only_and_limited_to_the_callers_usage()
    {
        var reader = fixture.CreateKeyClient(fixture.ReaderKey);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/search?q=guide&project=alpha", Ct)).StatusCode);
        await fixture.FlushAndReadAsync();
        var response = await WebTestFactory.CallMcpToolAsync(reader, "get_token_usage_summary", new { range = "7d" });
        var text = WebTestFactory.McpText(response, out var isError);
        Assert.False(isError, text);
        var summary = JsonDocument.Parse(text).RootElement;
        Assert.True(summary.GetProperty("ownOnly").GetBoolean());
        Assert.True(summary.GetProperty("totals").GetProperty("calls").GetInt64() >= 1);
    }

    private async Task<string> KeyIdAsync(string userId)
    {
        using var scope = fixture.Services.CreateScope();
        var keys = await scope.ServiceProvider.GetRequiredService<ApiKeyService>().ListAsync(WebTestFactory.Admin, true, Ct);
        return keys.Single(k => k.OwnerUserId == userId).Id.ToString();
    }
}
