// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.EngineIndex;

/// <summary>The search index of ContextIndex Engine over HTTP in a running server, with its background job and the copy after an indexing run.</summary>
public sealed class EngineIndexApiTests
{
    private const string Route = "/api/v1/manage/projects/api-engine/storage/engine-index";
    private static readonly Dictionary<string, string> Files = new() { ["a.md"] = "# Alpha\n\nThe ledger reconciles warehouse invoices.\n" };

    private sealed class EnabledServer : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => EngineIndexTestSupport.Enabled();
    }

    [Fact]
    public async Task Rebuild_confirm_index_again_and_revert()
    {
        await using var server = new EnabledServer();
        await server.EnsureAdminAsync();
        await server.CreateIndexedProjectAsync("api-engine", Files);
        var admin = await server.LoginAsync("admin", WebTestFactory.AdminPassword);

        await server.CreateUserAsync("maintainer1", Roles.Maintainer);
        var maintainer = await server.LoginAsync("maintainer1", WebTestFactory.UserPassword);
        foreach (var action in new[] { "rebuild", "confirm", "revert" })
            Assert.Contains((await maintainer.PostAsync($"{Route}/{action}", null)).StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(Route + "/confirm", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync(Route + "/rebuild", null)).StatusCode);
        await WaitAsync(admin, v => v.GetProperty("state").GetString() == "ready");
        var confirmed = await admin.PostAsync(Route + "/confirm", null);
        Assert.True(confirmed.IsSuccessStatusCode, await confirmed.Content.ReadAsStringAsync());

        var indexes = server.Services.GetRequiredService<EngineIndexes>();
        Assert.Equal(1, await SearchAsync(admin, "ledger"));
        Assert.True(indexes.Searches > 0);

        // The server copies the changes of an indexing run in the background; meanwhile and afterwards the search finds the new text.
        var page = Path.Combine(server.Root, "sources", "api-engine", "a.md");
        await File.WriteAllTextAsync(page, "# Alpha\n\nThe quokkaword replaces the page.\n");
        await server.IndexAsync("api-engine");
        Assert.Equal(1, await SearchAsync(admin, "quokkaword"));
        await WaitAsync(admin, v => v.GetProperty("active").GetProperty("upToDate").GetBoolean());
        var before = indexes.Searches;
        Assert.Equal(1, await SearchAsync(admin, "quokkaword page"));
        Assert.True(indexes.Searches > before);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(Route + "/revert", null)).StatusCode);
        Assert.Equal("none", (await admin.GetFromJsonAsync<JsonElement>(Route)).GetProperty("state").GetString());
        Assert.Equal(1, await SearchAsync(admin, "quokkaword replaces"));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(Route + "/revert", null)).StatusCode);
    }

    [Fact]
    public async Task Switched_off_by_default()
    {
        await using var server = new WebTestFactory();
        await server.EnsureAdminAsync();
        await server.CreateIndexedProjectAsync("api-engine", Files);
        var admin = await server.LoginAsync("admin", WebTestFactory.AdminPassword);
        Assert.False((await admin.GetFromJsonAsync<JsonElement>(Route)).GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(Route + "/rebuild", null)).StatusCode);
    }

    private static async Task<int> SearchAsync(HttpClient client, string query)
    {
        var response = await client.GetFromJsonAsync<JsonElement>($"/api/v1/search?q={Uri.EscapeDataString(query)}&mode=keyword&project=api-engine");
        return response.GetProperty("results").GetArrayLength();
    }

    private static async Task WaitAsync(HttpClient client, Func<JsonElement, bool> condition)
    {
        var view = default(JsonElement);
        for (var attempt = 0; attempt < 150; attempt++)
        {
            view = await client.GetFromJsonAsync<JsonElement>(Route);
            if (condition(view)) return;
            await Task.Delay(200);
        }
        Assert.Fail("Not reached within 30 seconds: " + view);
    }
}
