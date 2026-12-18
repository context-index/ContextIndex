// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Api;
using ContextIndex.Cli.Commands;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.IntegrationTests.Parity;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The client agent over HTTP in Central mode: a browser session creates a code, the agent enrolls anonymously and uses its device token only on
/// the agent protocol; revocation, a disabled owner and the policy switch refuse the next request; the enrollment and device rate limits.
/// </summary>
[Collection(nameof(CliParityTests))] // the CLI test uses the static RemoteApi.HandlerFactory
public sealed class ClientAgentEndpointTests
{
    private sealed class Factory(Dictionary<string, string?>? extra = null) : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings
        {
            get
            {
                var settings = new Dictionary<string, string?>
                {
                    ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:AllowInsecureHttp"] = "true",
                    ["ContextIndex:PublicBaseUrl"] = "https://contextindex.example.org",
                };
                foreach (var (key, value) in extra ?? []) settings[key] = value;
                return settings;
            }
        }

        public Task SetPolicyAsync(ClientAgentPolicy policy) =>
            Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(policy, "admin", null, CancellationToken.None);

        /// <summary>An enrollment code created as <paramref name="userId"/> would in the browser.</summary>
        public async Task<string> CodeAsync(string userId)
        {
            using var scope = Services.CreateScope();
            var caller = new Core.Security.AccessScope { IsAuthenticated = true, UserId = userId, DisplayName = userId };
            return (await scope.ServiceProvider.GetRequiredService<AgentDeviceService>().CreateCodeAsync(caller, null, null, null, CancellationToken.None)).Code;
        }

        public HttpClient Anonymous(string address = "198.51.100.7") => CreateClientFrom(address);

        public HttpClient Device(string token)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public async Task<AgentEnrollResponse> EnrollAsync(string code, string name = "laptop")
        {
            var response = await Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + "/enroll", new AgentEnrollRequest(code, name, "linux-x64", "1.0.0"));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<AgentEnrollResponse>())!;
        }
    }

    private static readonly AgentHelloRequest Hello = new("1.0.0", "linux-x64", "Ubuntu 24.04", "laptop");

    private static async Task<(HttpStatusCode Status, string? Code)> ProblemAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        string? code = null;
        if (body.TrimStart().StartsWith('{') && JsonDocument.Parse(body).RootElement.TryGetProperty("code", out var c)) code = c.GetString();
        return (response.StatusCode, code);
    }

    [Fact]
    public async Task A_signed_in_user_enrolls_a_device_whose_token_works_until_it_is_revoked()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);

        var created = await alice.PostAsJsonAsync("/api/v1/account/agent/codes", new CreateEnrollmentCodeRequest());
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var code = (await created.Content.ReadFromJsonAsync<EnrollmentCodeResponse>())!;
        Assert.Equal("contextindex-agent enroll https://contextindex.example.org --code " + code.Code, code.EnrollCommand);
        Assert.Equal(AgentEnrollmentPurposes.Interactive, code.Purpose);

        // Without the CSRF header the browser session cannot create codes.
        var plain = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        Assert.Equal(HttpStatusCode.Redirect, (await WebTestFactory.PostLoginAsync(plain, "alice", WebTestFactory.UserPassword)).StatusCode);
        Assert.False((await plain.PostAsJsonAsync("/api/v1/account/agent/codes", new CreateEnrollmentCodeRequest())).IsSuccessStatusCode);

        var enrolled = await factory.EnrollAsync(code.Code);
        var device = factory.Device(enrolled.Token);
        var hello = await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello);
        Assert.True(hello.IsSuccessStatusCode, await hello.Content.ReadAsStringAsync());
        Assert.Equal(enrolled.DeviceId, (await hello.Content.ReadFromJsonAsync<AgentHelloResponse>())!.DeviceId);

        // The code works once.
        var again = await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + "/enroll", new AgentEnrollRequest(code.Code, "second", "linux-x64", "1.0.0"));
        Assert.Equal((HttpStatusCode.BadRequest, ClientAgentErrorCodes.InvalidCode), await ProblemAsync(again));

        var list = await alice.GetFromJsonAsync<List<AgentDeviceInfo>>("/api/v1/account/agent/devices");
        var info = Assert.Single(list!);
        Assert.Equal(("laptop", "linux-x64", aliceId), (info.Name, info.Platform, info.OwnerUserId));
        var json = await alice.GetStringAsync("/api/v1/account/agent/devices");
        Assert.DoesNotContain(enrolled.Token, json, StringComparison.Ordinal);
        Assert.DoesNotContain("tokenHash", json, StringComparison.OrdinalIgnoreCase);

        var renamed = await alice.PatchAsJsonAsync($"/api/v1/account/agent/devices/{enrolled.DeviceId}", new RenameAgentDeviceRequest("work laptop"));
        Assert.Equal("work laptop", (await renamed.Content.ReadFromJsonAsync<AgentDeviceInfo>())!.Name);

        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync($"/api/v1/account/agent/devices/{enrolled.DeviceId}")).StatusCode);
        var refused = await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello);
        Assert.Equal((HttpStatusCode.Unauthorized, ClientAgentErrorCodes.DeviceRevoked), await ProblemAsync(refused));
        Assert.Contains("invalid_token", refused.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_token_opens_nothing_but_the_agent_protocol_and_an_api_key_cannot_create_codes()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Administrator, WebTestFactory.UserPassword);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        var enrolled = await factory.EnrollAsync(await factory.CodeAsync(aliceId));
        var device = factory.Device(enrolled.Token);

        // Even an administrator's device reads no knowledge, manages nothing and administers nothing.
        foreach (var path in new[] { "/api/v1/search?q=test", "/api/v1/projects", "/api/v1/account/agent/devices", "/api/v1/admin/client-agents/devices", "/api/v1/admin/users" })
        {
            var status = (await device.GetAsync(path)).StatusCode;
            Assert.True(status == HttpStatusCode.Unauthorized, $"{path}: {status}");
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.PostAsJsonAsync("/api/v1/account/agent/codes", new CreateEnrollmentCodeRequest())).StatusCode);
        using (var mcp = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" }) })
        {
            mcp.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            mcp.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            Assert.Equal(HttpStatusCode.Unauthorized, (await device.SendAsync(mcp)).StatusCode);
        }

        // The agent protocol refuses an API key, and an API key (no browser session) cannot create codes.
        var key = factory.CreateKeyClient(await factory.CreateScopedKeyAsync(aliceId, [Core.Security.ApiKeyScopes.Write, Core.Security.ApiKeyScopes.Admin]));
        Assert.Equal(HttpStatusCode.Forbidden, (await key.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).StatusCode);
        key.DefaultRequestHeaders.Add("X-Requested-With", "ContextIndex");
        Assert.Equal(HttpStatusCode.Forbidden, (await key.PostAsJsonAsync("/api/v1/account/agent/codes", new CreateEnrollmentCodeRequest())).StatusCode);
        // But it may list the devices (metadata only).
        Assert.Single((await key.GetFromJsonAsync<List<AgentDeviceInfo>>("/api/v1/admin/client-agents/devices?user=alice"))!);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).StatusCode);
    }

    [Fact]
    public async Task The_policy_switch_and_a_disabled_owner_stop_the_agent_with_the_next_request()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Reader);
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);

        // Off by default: no codes, no enrollment.
        Assert.Equal((HttpStatusCode.Forbidden, ClientAgentErrorCodes.PolicyDisabled),
            await ProblemAsync(await alice.PostAsJsonAsync("/api/v1/account/agent/codes", new CreateEnrollmentCodeRequest())));
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        var enrolled = await factory.EnrollAsync(await factory.CodeAsync(aliceId));
        var code = await factory.CodeAsync(aliceId);
        var device = factory.Device(enrolled.Token);
        Assert.True((await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).IsSuccessStatusCode);

        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = false });
        Assert.Equal((HttpStatusCode.Forbidden, ClientAgentErrorCodes.PolicyDisabled), await ProblemAsync(await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)));
        Assert.Equal((HttpStatusCode.Forbidden, ClientAgentErrorCodes.PolicyDisabled), await ProblemAsync(
            await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + "/enroll", new AgentEnrollRequest(code, "second", "linux-x64", "1.0.0"))));
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(aliceId))!;
            user.IsEnabled = false;
            await users.UpdateAsync(user);
        }
        Assert.Equal((HttpStatusCode.Unauthorized, ClientAgentErrorCodes.OwnerDisabled), await ProblemAsync(await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)));
    }

    [Fact]
    public async Task Rotation_confirm_and_logout_over_http()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true, TokenRotationDays = 1 });
        var enrolled = await factory.EnrollAsync(await factory.CodeAsync(aliceId));
        // Make the token due: issued two days ago.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            var row = db.AgentDevices.Single(d => d.Id == enrolled.DeviceId);
            row.TokenIssuedAt = row.TokenIssuedAt.AddDays(-2);
            await db.SaveChangesAsync();
        }
        var old = factory.Device(enrolled.Token);
        var rotated = (await (await old.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).Content.ReadFromJsonAsync<AgentHelloResponse>())!.RotateToken!;
        var current = factory.Device(rotated.Token);
        Assert.Equal((HttpStatusCode.Conflict, ClientAgentErrorCodes.TokenNotCurrent),
            await ProblemAsync(await old.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/token/confirm", new AgentTokenConfirmRequest(DeviceTokens.Prefix(rotated.Token)))));
        Assert.Equal(HttpStatusCode.NoContent,
            (await current.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/token/confirm", new AgentTokenConfirmRequest(DeviceTokens.Prefix(rotated.Token)))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await current.PostAsync(ClientAgentProtocol.BasePath + "/logout", null)).StatusCode);
        Assert.Equal((HttpStatusCode.Unauthorized, ClientAgentErrorCodes.DeviceRevoked), await ProblemAsync(await current.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)));
    }

    [Fact]
    public async Task Enrollment_is_limited_per_address_and_device_requests_per_device()
    {
        await using var factory = new Factory(new()
        {
            ["ContextIndex:RateLimiting:AgentEnrollPermitLimit"] = "3", ["ContextIndex:RateLimiting:AgentRequestsPerMinute"] = "2",
        });
        await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        var guess = new AgentEnrollRequest("AAAA-BBBB-CCCC", "x", "linux-x64", "1.0.0");
        var attacker = factory.Anonymous("203.0.113.9");
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.BadRequest, (await attacker.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/enroll", guess)).StatusCode);
        var limited = await attacker.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/enroll", guess);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        // Another address is not affected.
        var enrolled = await factory.EnrollAsync(await factory.CodeAsync(aliceId));

        var device = factory.Device(enrolled.Token);
        Assert.True((await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).IsSuccessStatusCode);
        Assert.True((await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await device.PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello", Hello)).StatusCode);
    }

    [Fact]
    public async Task Administrators_read_and_replace_the_policy_over_http_with_field_errors()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("alice", Roles.Reader);
        var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);

        var policy = (await admin.GetFromJsonAsync<ClientAgentPolicy>("/api/v1/admin/client-agents/policy"))!;
        Assert.False(policy.Enabled);
        Assert.Equal(5 * ClientAgentPolicy.GiB, policy.QuotaBytesPerUser);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync("/api/v1/admin/client-agents/policy")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.PutAsJsonAsync("/api/v1/admin/client-agents/policy", policy with { Enabled = true })).StatusCode);

        var invalid = await admin.PutAsJsonAsync("/api/v1/admin/client-agents/policy", policy with { MaxDevicesPerUser = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("MaxDevicesPerUser", await invalid.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var saved = await admin.PutAsJsonAsync("/api/v1/admin/client-agents/policy", policy with { Enabled = true, AllowedGroups = ["developers"] });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var current = (await admin.GetFromJsonAsync<ClientAgentPolicy>("/api/v1/admin/client-agents/policy"))!;
        Assert.True(current.Enabled);
        Assert.Equal(["developers"], current.AllowedGroups);
    }

    [Fact]
    public async Task Administrators_manage_the_personal_areas_and_read_the_diagnostics_over_http()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);
        var device = await factory.EnrollAsync(await factory.CodeAsync(aliceId));
        const string Areas = "/api/v1/admin/client-agents/areas";

        // Readers see nothing of it.
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync(Areas)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.PostAsync($"{Areas}/{aliceId}/suspend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync($"/api/v1/admin/client-agents/diagnostics/devices/{device.DeviceId}")).StatusCode);

        // The quota of a user (by user name), out of range refused, then the suspension, which stops the device.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Areas}/alice/quota", new SetAreaQuotaRequest(10))).StatusCode);
        var quota = await admin.PutAsJsonAsync($"{Areas}/alice/quota", new SetAreaQuotaRequest(2 * ClientAgentPolicy.GiB));
        Assert.True(quota.IsSuccessStatusCode, await quota.Content.ReadAsStringAsync());
        var area = (await admin.GetFromJsonAsync<PersonalAreaMetadata>($"{Areas}/{aliceId}"))!;
        Assert.Equal((2 * ClientAgentPolicy.GiB, (long?)(2 * ClientAgentPolicy.GiB)), (area.QuotaBytes, area.QuotaOverrideBytes));

        Assert.True((await admin.PostAsync($"{Areas}/{aliceId}/suspend", null)).IsSuccessStatusCode);
        var listed = (await admin.GetFromJsonAsync<List<PersonalAreaMetadata>>(Areas))!;
        Assert.NotNull(Assert.Single(listed, a => a.OwnerUserId == aliceId).SuspendedAt);
        var sources = await factory.Device(device.Token).GetAsync(ClientAgentProtocol.BasePath + ClientAgentProtocol.Routes.Sources);
        Assert.True(sources.IsSuccessStatusCode, "listing the folders stays possible while suspended");

        var user = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/client-agents/diagnostics/users/{aliceId}");
        Assert.Contains(user.GetProperty("problems").EnumerateArray(), p => p.GetProperty("code").GetString() == ClientAgentProblemCodes.AreaSuspended);
        var diagnostics = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/client-agents/diagnostics/devices/{device.DeviceId}");
        Assert.Equal(device.DeviceId, diagnostics.GetProperty("device").GetProperty("id").GetGuid());

        Assert.True((await admin.PostAsync($"{Areas}/{aliceId}/resume", null)).IsSuccessStatusCode);
        Assert.Null((await admin.GetFromJsonAsync<PersonalAreaMetadata>($"{Areas}/{aliceId}"))!.SuspendedAt);
        Assert.True((await admin.DeleteAsync($"{Areas}/{aliceId}")).IsSuccessStatusCode);

        // The notification thresholds of the policy: the warning must come before the revocation.
        var policy = (await admin.GetFromJsonAsync<ClientAgentPolicy>("/api/v1/admin/client-agents/policy"))!;
        Assert.Equal((14, 90), (policy.StaleDeviceDays, policy.QuotaWarningPercent));
        var invalid = await admin.PutAsJsonAsync("/api/v1/admin/client-agents/policy", policy with { StaleDeviceDays = policy.DeviceInactiveDays });
        Assert.Contains("StaleDeviceDays", await invalid.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        invalid = await admin.PutAsJsonAsync("/api/v1/admin/client-agents/policy", policy with { QuotaWarningPercent = 20 });
        Assert.Contains("QuotaWarningPercent", await invalid.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_CLI_sets_group_quotas_and_the_areas_say_where_the_quota_comes_from()
    {
        await using var factory = new Factory();
        var admin = await factory.EnsureAdminAsync();
        var aliceId = await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        await factory.EnrollAsync(await factory.CodeAsync(aliceId)); // an area is listed once it has a device
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PersonalAreaAdministration>().RecordGroupsAsync(aliceId, ["developers", "qa"], CancellationToken.None);
        var keyFile = Path.Combine(factory.Root, "admin.key");
        await File.WriteAllTextAsync(keyFile, await factory.CreateScopedKeyAsync(admin, [ApiKeyScopes.Admin]), TestContext.Current.CancellationToken);

        async Task<(int Exit, string Output)> CliAsync(params string[] args)
        {
            var output = new StringWriter();
            var exit = await CliApplication.RunAsync([.. args, "--server", "http://localhost", "--api-key-file", keyFile], output, output,
                new StringReader(""), inputRedirected: true);
            return (exit, output.ToString());
        }
        var previous = RemoteApi.HandlerFactory;
        RemoteApi.HandlerFactory = () => factory.Server.CreateHandler();
        try
        {
            var set = await CliAsync("agents", "policy", "set", "--group-quota-mb", "developers=20480,qa=10240");
            Assert.True(set.Exit == 0, set.Output);
            var list = await CliAsync("agents", "areas", "list", "--json");
            Assert.True(list.Exit == 0, list.Output);
            var area = Assert.Single(JsonDocument.Parse(list.Output).RootElement.EnumerateArray(), a => a.GetProperty("ownerUserId").GetString() == aliceId);
            Assert.Equal((20 * ClientAgentPolicy.GiB, "group", "developers"),
                (area.GetProperty("quotaBytes").GetInt64(), area.GetProperty("quotaSource").GetString(), area.GetProperty("quotaGroup").GetString()));
            Assert.NotEqual(0, (await CliAsync("agents", "policy", "set", "--group-quota-mb", "developers")).Exit);
        }
        finally
        {
            RemoteApi.HandlerFactory = previous;
        }
    }

    [Fact]
    public void Guessing_around_one_code_is_limited_per_code_prefix()
    {
        using var throttle = new AgentEnrollThrottle(2, TimeSpan.FromMinutes(5));
        Assert.True(throttle.TryAcquire("ABCD-0000-0000", out _));
        Assert.True(throttle.TryAcquire("abcd 1111 1111", out _));
        Assert.False(throttle.TryAcquire("ABCD-2222-2222", out var retryAfter));
        Assert.True(retryAfter > TimeSpan.Zero);
        Assert.True(throttle.TryAcquire("EFGH-0000-0000", out _));
    }
}
