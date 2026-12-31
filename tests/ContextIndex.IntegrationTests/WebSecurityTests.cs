// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>Authentication and authorization behavior of the HTTP API and MCP endpoint.</summary>
public sealed class WebSecurityTests : IClassFixture<WebSecurityTests.Factory>
{
    private readonly Factory factory;

    public WebSecurityTests(Factory factory) => this.factory = factory;

    public sealed class Factory : WebApplicationFactory<Program>
    {
        public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), "ci-web-" + Guid.NewGuid().ToString("N")[..8]);

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
            builder.UseSetting("ContextIndex:DataDirectory", DataDirectory);
            builder.UseSetting("urls", "http://127.0.0.1:0");
            builder.UseEnvironment("Development");
            builder.WithoutEventLog();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) Hosting.FactoryRelease.Release(this);
        }

        public async Task<(string AdminId, string ReaderId)> EnsureUsersAsync()
        {
            using var scope = Services.CreateScope();
            var setup = scope.ServiceProvider.GetRequiredService<SetupService>();
            await scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Persistence.DatabaseInitializer>().InitializeAsync(CancellationToken.None);
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            var admin = await users.FindByNameAsync("admin") ?? await setup.CreateAdministratorAsync("admin", "Admin", "CorrectHorseBattery1", null);
            var reader = await users.FindByNameAsync("reader");
            if (reader is null)
            {
                reader = new ApplicationUser { UserName = "reader", DisplayName = "Reader" };
                await users.CreateAsync(reader, "CorrectHorseBattery2");
                await users.AddToRoleAsync(reader, Roles.Reader);
            }
            return (admin.Id, reader.Id);
        }

        public async Task<string> CreateKeyAsync(string userId, IReadOnlyCollection<string>? projects = null)
        {
            using var scope = Services.CreateScope();
            var keys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            var scopeFor = new AccessScope { IsAuthenticated = true, UserId = userId, DisplayName = "test", ReadableProjects = null };
            return (await keys.CreateAsync(scopeFor, "test", projects, null, null, CancellationToken.None)).Secret;
        }
    }

    [Fact]
    public async Task Anonymous_requests_are_rejected_for_api_and_mcp()
    {
        await factory.EnsureUsersAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/search?q=orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        var page = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }

    [Fact]
    public async Task The_tray_status_endpoint_answers_anonymously_with_no_update_by_default()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await client.GetAsync("/health/tray");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var status = await response.Content.ReadFromJsonAsync<ContextIndex.Web.TrayStatusResponse>();
        Assert.NotNull(status);
        Assert.False(status.UpdateAvailable);
        Assert.Null(status.LatestVersion);
    }

    [Fact]
    public async Task Invalid_api_key_is_rejected()
    {
        await factory.EnsureUsersAsync();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "cix_invalidinvalidinvalidinvalid");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/search?q=orders")).StatusCode);
    }

    [Fact]
    public async Task Api_keys_are_read_only_even_for_administrators()
    {
        var (adminId, _) = await factory.EnsureUsersAsync();
        var key = await factory.CreateKeyAsync(adminId);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/manage/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/manage/projects", new { id = "x", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "escalate" })).StatusCode);
    }

    [Fact]
    public async Task Revoked_keys_stop_working_immediately()
    {
        var (_, readerId) = await factory.EnsureUsersAsync();
        var key = await factory.CreateKeyAsync(readerId);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var keys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            var readerScope = new AccessScope { IsAuthenticated = true, UserId = readerId, DisplayName = "reader" };
            var stored = await keys.ListAsync(readerScope, false, CancellationToken.None);
            foreach (var k in stored) await keys.RevokeAsync(readerScope, k.Id, CancellationToken.None);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Readers_without_grants_see_no_projects_and_cannot_read_unknown_projects()
    {
        var (_, readerId) = await factory.EnsureUsersAsync();
        var key = await factory.CreateKeyAsync(readerId);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        var projects = await client.GetFromJsonAsync<List<object>>("/api/v1/projects");
        Assert.NotNull(projects);
        Assert.Empty(projects);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/projects/secret-project")).StatusCode);
    }
}
