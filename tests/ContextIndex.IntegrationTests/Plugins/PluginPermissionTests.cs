// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.IntegrationTests.Mcp;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// Declared plugin permissions (plugin API 1.6) end to end in one running host: a plugin that declares a fixed network host, a network
/// endpoint the administrator configures (the self-hosted Qdrant case), a credential and a sensitive capability. It is not loaded until the
/// administrator decides; the approval takes the decisions (and the endpoint's address); a denied required permission keeps it disabled and an
/// optional one limits it; an update that asks for more is pending again. The host HTTP client reaches only what is granted (also across
/// redirects), credentials are encrypted and never returned, and every decision and use is audited without secrets.
/// </summary>
public sealed class PluginPermissionTests : IAsyncLifetime
{
    private const string PluginId = "acme.vectors";
    private const string Secret = "qdrant-key-7f3a9c1e";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;
    private LocalHttpServer api = null!;
    private LocalHttpServer qdrant = null!;

    public async ValueTask InitializeAsync()
    {
        // The "public API" (a fixed host) redirects within itself, to the Qdrant server (another origin) and to a host that is not granted.
        qdrant = await LocalHttpServer.StartAsync(async context =>
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"result":{"collections":[{"name":"docs"}]},"status":"ok"}""", Ct);
        });
        api = await LocalHttpServer.StartAsync(async context =>
        {
            switch (context.Request.Path.Value)
            {
                case "/hop": context.Response.Redirect("/ok"); break;
                case "/to-qdrant": context.Response.Redirect($"http://127.0.0.1:{qdrant.Port}/collections"); break;
                case "/away": context.Response.Redirect($"http://localhost:{qdrant.Port}/collections"); break;
                default: await context.Response.WriteAsync("ok", Ct); break;
            }
        });
        factory = new PackageWebFactory();
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
        await api.DisposeAsync();
        await qdrant.DisposeAsync();
    }

    private string Manifest(string version, string extraNetwork = "") => $$"""
        {
          "schemaVersion": 1, "id": "{{PluginId}}", "name": "Vectors", "version": "{{version}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ],
          "activation": { "requiresRestart": false },
          "permissions": {
            "network": [
              { "host": "127.0.0.1", "schemes": [ "http" ], "ports": [ {{api.Port}} ], "purpose": "Reads the public API." },
              { "endpoint": "qdrant", "displayName": "Qdrant server", "exampleAddress": "http://localhost:6333", "schemes": [ "http", "https" ],
                "purpose": "Stores and searches the vectors." }{{extraNetwork}}
            ],
            "credentials": [ { "name": "qdrant-api-key", "displayName": "Qdrant API key", "purpose": "Sent as the api-key header.", "optional": true } ],
            "capabilities": [ { "name": "process.start", "purpose": "Starts a local Qdrant.", "optional": true } ]
          }
        }
        """;

    private async Task UploadAsync(string version, string extraNetwork = "")
    {
        var content = new ByteArrayContent(TestPackages.LinesPackage(PluginId, version, "v:", manifest: Manifest(version, extraNetwork)));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var response = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=vectors.cipkg", content, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<JsonElement> PluginAsync(string version)
    {
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        return overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == PluginId
                                                                           && p.GetProperty("fileOnDisk").GetBoolean() && p.GetProperty("version").GetString() == version);
    }

    private Task<HttpResponseMessage> ApproveAsync(JsonElement plugin, object[]? permissions) => admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
    {
        path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
        manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = PluginId, permissions,
    }, Ct);

    private Task<HttpResponseMessage> DecideAsync(params object[] decisions) =>
        admin.PutAsJsonAsync($"/api/v1/admin/plugins/permissions/{PluginId}", new { decisions }, Ct);

    private async Task<JsonElement> PermissionsAsync() => await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/plugins/permissions/{PluginId}", Ct);

    private static string State(JsonElement permissions, string id) =>
        permissions.GetProperty("permissions").EnumerateArray().Single(p => p.GetProperty("id").GetString() == id).GetProperty("state").GetString()!;

    /// <summary>The host services the runtime gives the plugin (built the same way, so that the test can call them).</summary>
    private PluginHostServices HostFor(JsonElement plugin)
    {
        var runtime = factory.Services.GetRequiredService<PluginRuntime>();
        var package = runtime.Scan().Packages.Single(p => p.Sha256 == plugin.GetProperty("sha256").GetString());
        return new PluginHostServices(runtime, PluginId, package.Sha256, package.Manifest!.Permissions);
    }

    private async Task FlushUseAuditAsync() => await factory.Services.GetRequiredService<PluginRuntime>().UseAudit.Pending;

    [Fact]
    public async Task The_admin_decides_at_the_approval_and_the_plugin_reaches_only_what_was_granted()
    {
        await UploadAsync("1.0.0");
        var plugin = await PluginAsync("1.0.0");
        Assert.Equal("pending", plugin.GetProperty("permissionSummary").GetString());
        Assert.Equal(4, plugin.GetProperty("permissions").GetArrayLength());
        var endpoint = plugin.GetProperty("permissions").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "network:@qdrant");
        Assert.True(endpoint.GetProperty("endpoint").GetBoolean());
        Assert.Equal(("Qdrant server", "http://localhost:6333"), (endpoint.GetProperty("displayName").GetString(), endpoint.GetProperty("exampleAddress").GetString()));

        // Every pending permission needs a decision, and a granted endpoint its address.
        var undecided = await ApproveAsync(plugin, null);
        Assert.Equal(HttpStatusCode.BadRequest, undecided.StatusCode);
        Assert.Contains("network:@qdrant", await undecided.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var all = new object[]
        {
            new { id = $"network:127.0.0.1", granted = true }, new { id = "network:@qdrant", granted = true },
            new { id = "credential:qdrant-api-key", granted = true }, new { id = "capability:process.start", granted = false },
        };
        var noAddress = await ApproveAsync(plugin, all);
        Assert.Equal(HttpStatusCode.BadRequest, noAddress.StatusCode);
        Assert.Contains("Enter the address of network:@qdrant", await noAddress.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        all[1] = new { id = "network:@qdrant", granted = true, address = $"http://admin:pw@127.0.0.1:{qdrant.Port}" };
        Assert.Equal(HttpStatusCode.BadRequest, (await ApproveAsync(plugin, all)).StatusCode);
        Assert.Empty(await factory.AuditAsync("plugin.permission.granted"));

        all[1] = new { id = "network:@qdrant", granted = true, address = $"HTTP://127.0.0.1:{qdrant.Port}/" };
        var approved = await ApproveAsync(plugin, all);
        Assert.True(approved.StatusCode == HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        plugin = await PluginAsync("1.0.0");
        Assert.Equal(("active", "limited"), (plugin.GetProperty("status").GetString(), plugin.GetProperty("permissionSummary").GetString()));
        var permissions = await PermissionsAsync();
        Assert.Equal("limited", permissions.GetProperty("summary").GetString());
        Assert.Equal("denied", State(permissions, "capability:process.start"));
        var qdrantAddress = $"http://127.0.0.1:{qdrant.Port}";
        Assert.Equal(qdrantAddress, permissions.GetProperty("permissions").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "network:@qdrant")
            .GetProperty("address").GetString());
        var granted = await factory.AuditAsync("plugin.permission.granted");
        Assert.Equal(3, granted.Count);
        Assert.Contains(granted, a => a.Details!.Contains($"pending → granted; address {qdrantAddress}; required", StringComparison.Ordinal)
                                      && a.Details.Contains("with the approval", StringComparison.Ordinal));
        Assert.Contains(granted, a => a.Details!.Contains($"pending → granted; for http:{api.Port}", StringComparison.Ordinal));
        Assert.Single(await factory.AuditAsync("plugin.permission.denied"), a => a.Details!.StartsWith("pending → denied; optional", StringComparison.Ordinal));

        // The host HTTP client: the fixed host (with redirects on it), the endpoint at its address, nothing else.
        var host = HostFor(plugin);
        Assert.Equal(new Uri(qdrantAddress), ((IPluginHost)host).Permissions!.GetEndpoint("qdrant"));
        using var http = ((IPluginHost)host).CreateHttpClient();
        Assert.Equal("ok", await http.GetStringAsync($"http://127.0.0.1:{api.Port}/hop", Ct));
        Assert.Contains("docs", await http.GetStringAsync(((IPluginHost)host).Permissions!.GetEndpoint("qdrant") + "collections", Ct), StringComparison.Ordinal);
        var other = await Assert.ThrowsAsync<PluginPermissionDeniedException>(() => http.GetStringAsync($"http://localhost:{qdrant.Port}/collections", Ct));
        Assert.Equal("network:localhost", other.PermissionId);
        await Assert.ThrowsAsync<PluginPermissionDeniedException>(() => http.GetStringAsync($"http://127.0.0.1:{api.Port + 1}/", Ct));
        await Assert.ThrowsAsync<PluginPermissionDeniedException>(() => http.GetStringAsync($"https://127.0.0.1:{api.Port}/", Ct));
        await Assert.ThrowsAsync<PluginPermissionDeniedException>(() => http.GetStringAsync($"http://127.0.0.1:{api.Port}/away", Ct));

        // A redirect to another granted origin is followed without the Authorization header.
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{api.Port}/to-qdrant"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
            using var response = await http.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        var redirected = qdrant.Requests.Last();
        Assert.Equal("/collections", redirected.PathAndQuery);
        Assert.False(redirected.Headers.ContainsKey("Authorization"));
        Assert.Contains(api.Requests, r => r.PathAndQuery == "/to-qdrant" && r.Headers.ContainsKey("Authorization"));

        // Credentials: declared and granted, entered encrypted, never returned; undeclared ones are refused.
        var credentials = ((IPluginHost)host).Credentials!;
        Assert.Null(await credentials.GetAsync("qdrant-api-key", Ct));
        await Assert.ThrowsAsync<PluginPermissionDeniedException>(async () => await credentials.GetAsync("github-token", Ct));
        var set = await admin.PutAsJsonAsync($"/api/v1/admin/plugins/credentials/{PluginId}/qdrant-api-key", new { value = Secret }, Ct);
        Assert.True(set.StatusCode == HttpStatusCode.OK, await set.Content.ReadAsStringAsync(Ct));
        Assert.DoesNotContain(Secret, await set.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/v1/admin/plugins/credentials/{PluginId}/github-token", new { value = "x" }, Ct)).StatusCode);
        var secret = await credentials.GetAsync("qdrant-api-key", Ct);
        Assert.Equal(Secret, secret!.Value);
        Assert.Equal("qdrant-api-key: ***", secret.ToString());
        using (var scope = factory.Services.CreateScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().PluginCredentials.AsNoTracking().SingleAsync(Ct);
            Assert.DoesNotContain(Secret, row.ProtectedValue, StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(Secret)), row.ProtectedValue, StringComparison.Ordinal);
        }
        var listed = await admin.GetStringAsync("/api/v1/admin/plugins/permissions", Ct);
        Assert.Contains("\"credentialSet\":true", listed, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, listed, StringComparison.Ordinal);

        // The optional capability is denied: reporting its use throws; granted later, it applies at once (the plugin keeps running).
        Assert.Throws<PluginPermissionDeniedException>(() => ((IPluginHost)host).ReportCapabilityUse(PluginSensitiveCapabilities.ProcessStart, "qdrant.exe"));
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(new { id = "capability:process.start", granted = true })).StatusCode);
        ((IPluginHost)host).ReportCapabilityUse(PluginSensitiveCapabilities.ProcessStart, "qdrant.exe");
        Assert.Equal("granted", (await PermissionsAsync()).GetProperty("summary").GetString());

        // Uses and refusals are audited (rate-limited), never with a secret, a path or a query.
        await FlushUseAuditAsync();
        var used = await factory.AuditAsync("plugin.permission.used");
        Assert.Contains(used, a => a.Details!.StartsWith($"GET http://127.0.0.1:{api.Port}", StringComparison.Ordinal));
        Assert.Contains(used, a => a.Details!.StartsWith("read", StringComparison.Ordinal));
        Assert.Contains(used, a => a.Details!.StartsWith("qdrant.exe", StringComparison.Ordinal));
        var refused = await factory.AuditAsync("plugin.permission.refused");
        Assert.Contains(refused, a => a.Details!.StartsWith($"GET http://localhost:{qdrant.Port}", StringComparison.Ordinal));
        Assert.Contains(refused, a => a.Details!.Contains("not declared in the manifest", StringComparison.Ordinal));
        var everything = await factory.AuditAsync("");
        Assert.DoesNotContain(everything, a => (a.Details ?? "").Contains(Secret, StringComparison.Ordinal));
        Assert.DoesNotContain(everything, a => (a.Details ?? "").Contains("/collections", StringComparison.Ordinal) || (a.Details ?? "").Contains("/hop", StringComparison.Ordinal));
        Assert.Single(await factory.AuditAsync("plugin.credential.set"), a => a.Details!.StartsWith("not set → set", StringComparison.Ordinal));

        // The Qdrant server moves: the administrator changes the address (audited old → new) and the plugin follows at once.
        var moved = await DecideAsync(new { id = "network:@qdrant", granted = true, address = $"http://localhost:{qdrant.Port}" });
        Assert.True(moved.StatusCode == HttpStatusCode.OK, await moved.Content.ReadAsStringAsync(Ct));
        Assert.Contains(await factory.AuditAsync("plugin.permission.granted"),
            a => a.Details!.StartsWith($"granted → granted; address {qdrantAddress} → http://localhost:{qdrant.Port}", StringComparison.Ordinal));
        Assert.Contains("docs", await http.GetStringAsync($"http://localhost:{qdrant.Port}/collections", Ct), StringComparison.Ordinal);
        await Assert.ThrowsAsync<PluginPermissionDeniedException>(() => http.GetStringAsync($"{qdrantAddress}/collections", Ct));

        // Removing the credential and denying the required endpoint: the plugin stops and stays disabled.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/admin/plugins/credentials/{PluginId}/qdrant-api-key", Ct)).StatusCode);
        Assert.Single(await factory.AuditAsync("plugin.credential.removed"));
        var deny = await DecideAsync(new { id = "network:@qdrant", granted = false });
        var denied = await deny.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(("deactivated", "denied"), (denied.GetProperty("outcome").GetString(), denied.GetProperty("plugin").GetProperty("summary").GetString()));
        Assert.Equal("permissions-denied", (await PluginAsync("1.0.0")).GetProperty("status").GetString());
        await Assert.ThrowsAsync<PluginPermissionDeniedException>(() => http.GetStringAsync($"http://localhost:{qdrant.Port}/collections", Ct));

        // Granted again (the address is entered again), it is activated without a restart.
        var again = await (await DecideAsync(new { id = "network:@qdrant", granted = true, address = $"http://127.0.0.1:{qdrant.Port}" })).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("activated", again.GetProperty("outcome").GetString());
        Assert.Equal("active", (await PluginAsync("1.0.0")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_update_that_asks_for_more_needs_a_new_decision_and_earlier_decisions_carry_over()
    {
        await UploadAsync("1.0.0");
        var first = await PluginAsync("1.0.0");
        var approved = await ApproveAsync(first,
        [
            new { id = "network:127.0.0.1", granted = true }, new { id = "network:@qdrant", granted = true, address = $"http://127.0.0.1:{qdrant.Port}" },
            new { id = "credential:qdrant-api-key", granted = true }, new { id = "capability:process.start", granted = true },
        ]);
        Assert.True(approved.StatusCode == HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        Assert.Equal("granted", (await PluginAsync("1.0.0")).GetProperty("permissionSummary").GetString());

        // 1.1.0 also asks for Qdrant Cloud: only that one is pending, the others keep their decisions.
        await UploadAsync("1.1.0", """, { "host": "*.cloud.qdrant.io", "purpose": "Qdrant Cloud." }""");
        var update = await PluginAsync("1.1.0");
        Assert.Equal("pending", update.GetProperty("permissionSummary").GetString());
        var permissions = await PermissionsAsync();
        Assert.Equal("pending", State(permissions, "network:*.cloud.qdrant.io"));
        Assert.Equal("granted", State(permissions, "network:@qdrant"));
        var refused = await ApproveAsync(update, null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("network:*.cloud.qdrant.io", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Denying the new required host keeps the running version and leaves the update disabled.
        var kept = await ApproveAsync(update, [new { id = "network:*.cloud.qdrant.io", granted = false }]);
        Assert.True(kept.StatusCode == HttpStatusCode.OK, await kept.Content.ReadAsStringAsync(Ct));
        Assert.Equal("permissions-required", (await kept.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("outcome").GetString());
        Assert.Equal("1.0.0", factory.Services.GetRequiredService<PluginRuntime>().Describe().Single(r => r.PluginId == PluginId && r.State == PluginRuntimeState.Active).Version);
    }

    [Fact]
    public async Task Only_interactive_administrators_and_admin_keys_see_or_decide_permissions_and_mcp_offers_none()
    {
        await UploadAsync("1.0.0");
        var adminId = await factory.EnsureAdminAsync();
        using var adminKey = factory.CreateClient();
        adminKey.DefaultRequestHeaders.Add("X-Api-Key", await factory.CreateScopedKeyAsync(adminId, [ContextIndex.Core.Security.ApiKeyScopes.Admin]));
        var listed = await adminKey.GetFromJsonAsync<JsonElement>($"/api/v1/admin/plugins/permissions/{PluginId}", Ct);
        Assert.Equal("pending", listed.GetProperty("summary").GetString());

        // A read-only key of the administrator, and a reader, neither read nor decide.
        using var readOnly = factory.CreateClient();
        readOnly.DefaultRequestHeaders.Add("X-Api-Key", await factory.CreateKeyAsync(adminId));
        Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.GetAsync("/api/v1/admin/plugins/permissions", Ct)).StatusCode);
        var put = await readOnly.PutAsJsonAsync($"/api/v1/admin/plugins/permissions/{PluginId}", new { decisions = new[] { new { id = "network:127.0.0.1", granted = true } } }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        var readerId = await factory.CreateUserAsync("reader", ContextIndex.Core.Security.Roles.Reader);
        using var reader = factory.CreateClient();
        reader.DefaultRequestHeaders.Add("X-Api-Key", await factory.CreateKeyAsync(readerId));
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync($"/api/v1/admin/plugins/permissions/{PluginId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reader.PutAsJsonAsync($"/api/v1/admin/plugins/credentials/{PluginId}/qdrant-api-key", new { value = Secret }, Ct)).StatusCode);
        Assert.DoesNotContain(await factory.AuditAsync("plugin.credential."), a => a.Success);

        // MCP offers no tool for plugin permissions or credentials (MCP never acts as an administrator).
        Assert.DoesNotContain(McpTestSupport.ExpectedTools, t => t.Contains("permission", StringComparison.Ordinal) || t.Contains("credential", StringComparison.Ordinal));
    }
}
