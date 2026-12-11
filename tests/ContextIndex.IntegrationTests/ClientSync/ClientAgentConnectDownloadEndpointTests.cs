// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Api;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.ClientAgents;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// Browser connect (P2-04) and server-hosted downloads (P2-05) over HTTP: an anonymous agent starts a connect request, a browser session approves
/// it and the agent's poll receives a working device token once; an administrator imports the release packages (checked against SHA256SUMS.txt and
/// the owner's signature), users download them from the server, and every change is audited.
/// </summary>
public sealed class ClientAgentConnectDownloadEndpointTests
{
    private const string Version = "9.8.7";

    private static readonly System.Text.Json.JsonSerializerOptions Web =
        new(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private sealed class Factory : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:AllowInsecureHttp"] = "true",
            ["ContextIndex:PublicBaseUrl"] = "https://contextindex.example.org",
        };

        public Task SetPolicyAsync(ClientAgentPolicy policy) =>
            Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(policy, "admin", null, CancellationToken.None);

        public HttpClient Anonymous() => CreateClientFrom("198.51.100.9");

        public HttpClient Device(string token)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public async Task<List<string>> AuditAsync(string prefix)
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                .Where(a => a.Action.StartsWith(prefix)).Select(a => a.Action).ToListAsync();
        }
    }

    [Fact]
    public async Task An_agent_connects_through_the_browser_approval_of_a_signed_in_user()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);

        var start = await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + ClientAgentProtocol.Routes.Connect,
            new AgentConnectStartRequest("laptop", "linux-x64", "1.0.0") { OsDescription = "Ubuntu 24.04" });
        Assert.True(start.IsSuccessStatusCode, await start.Content.ReadAsStringAsync());
        var started = (await start.Content.ReadFromJsonAsync<AgentConnectStartResponse>())!;
        Assert.Equal("https://contextindex.example.org/account/agent/connect", started.VerificationUri);

        var poll = new AgentConnectPollRequest(started.DeviceCode);
        var pending = await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + ClientAgentProtocol.Routes.ConnectPoll, poll);
        Assert.Equal(AgentConnectStatuses.Pending, (await pending.Content.ReadFromJsonAsync<AgentConnectPollResponse>())!.Status);

        var shown = await alice.GetFromJsonAsync<AgentConnectRequestInfo>($"/api/v1/account/agent/connect/{started.UserCode}");
        Assert.Equal(("laptop", "linux-x64", "Ubuntu 24.04"), (shown!.DeviceName, shown.Platform, shown.OsDescription));
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/v1/account/agent/connect/ABCD-EFGH")).StatusCode);

        // An anonymous caller cannot approve.
        Assert.False((await factory.Anonymous().PostAsync($"/api/v1/account/agent/connect/{started.UserCode}/approve", null)).IsSuccessStatusCode);
        var approved = await alice.PostAsync($"/api/v1/account/agent/connect/{started.UserCode}/approve", null);
        Assert.True(approved.IsSuccessStatusCode, await approved.Content.ReadAsStringAsync());

        await Task.Delay(TimeSpan.FromSeconds(4.2));
        var delivered = await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + ClientAgentProtocol.Routes.ConnectPoll, poll);
        var result = (await delivered.Content.ReadFromJsonAsync<AgentConnectPollResponse>())!;
        Assert.Equal(AgentConnectStatuses.Approved, result.Status);
        var hello = await factory.Device(result.Enrollment!.Token).PostAsJsonAsync(ClientAgentProtocol.BasePath + "/hello",
            new AgentHelloRequest("1.0.0", "linux-x64", "Ubuntu 24.04", "laptop"));
        Assert.True(hello.IsSuccessStatusCode, await hello.Content.ReadAsStringAsync());

        var again = await factory.Anonymous().PostAsJsonAsync(ClientAgentProtocol.BasePath + ClientAgentProtocol.Routes.ConnectPoll, poll);
        var second = (await again.Content.ReadFromJsonAsync<AgentConnectPollResponse>())!;
        Assert.Equal((AgentConnectStatuses.Expired, null), (second.Status, second.Enrollment));

        var audit = await factory.AuditAsync("agent.");
        Assert.Contains("agent.connect-approved", audit);
        Assert.Contains("agent.device-enrolled", audit);
    }

    private static (byte[] Msi, byte[] Deb, byte[] Sums) Release(string version = Version)
    {
        var msi = Encoding.UTF8.GetBytes("windows installer " + version);
        var deb = Encoding.UTF8.GetBytes("debian package " + version);
        var sums = Encoding.UTF8.GetBytes(
            $"{Convert.ToHexStringLower(SHA256.HashData(msi))}  contextindex-agent-{version}-win-x64.msi\n" +
            $"{Convert.ToHexStringLower(SHA256.HashData(deb))}  contextindex-agent-{version}-linux-x64.deb\n");
        return (msi, deb, sums);
    }

    private static MultipartFormDataContent Form(params (string Name, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, bytes) in files) form.Add(new ByteArrayContent(bytes), "files", name);
        return form;
    }

    [Fact]
    public async Task Administrators_import_verified_packages_and_users_download_them_from_the_server()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.SetPolicyAsync(new ClientAgentPolicy { Enabled = true });
        factory.Services.GetRequiredService<ClientAgentPackageService>().Version = Version;
        var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);
        var (msi, deb, sums) = Release();
        var msiName = $"contextindex-agent-{Version}-win-x64.msi";
        var debName = $"contextindex-agent-{Version}-linux-x64.deb";

        // Without a mirror the user gets the links to the release.
        var before = (await alice.GetFromJsonAsync<AgentDownloadsResponse>("/api/v1/account/agent/downloads"))!;
        Assert.Equal("release", before.Source);

        // Only administrators import; refused imports change nothing.
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.PostAsync("/api/v1/admin/client-agents/packages/import",
            Form(("SHA256SUMS.txt", sums), (msiName, msi)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/admin/client-agents/packages/import", Form((msiName, msi)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/admin/client-agents/packages/import",
            Form(("SHA256SUMS.txt", sums), (msiName, Encoding.UTF8.GetBytes("tampered"))))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/admin/client-agents/packages/import",
            Form(("SHA256SUMS.txt", sums), ("SHA256SUMS.txt.sig", new byte[64]), (msiName, msi)))).StatusCode);
        var (oldMsi, _, oldSums) = Release("1.0.0");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/admin/client-agents/packages/import",
            Form(("SHA256SUMS.txt", oldSums), ("contextindex-agent-1.0.0-win-x64.msi", oldMsi)))).StatusCode);
        Assert.Equal("release", (await alice.GetFromJsonAsync<AgentDownloadsResponse>("/api/v1/account/agent/downloads"))!.Source);

        var imported = await admin.PostAsync("/api/v1/admin/client-agents/packages/import", Form(("SHA256SUMS.txt", sums), (msiName, msi), (debName, deb)));
        Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
        var status = (await admin.GetFromJsonAsync<AgentPackagesStatus>("/api/v1/admin/client-agents/packages", Web))!;
        Assert.Equal((Version, ClientAgentPackageService.SourceImported, false, 2), (status.Mirror!.Version, status.Mirror.Source, status.Mirror.SignatureVerified,
            status.Mirror.Files.Count));

        var downloads = (await alice.GetFromJsonAsync<AgentDownloadsResponse>("/api/v1/account/agent/downloads"))!;
        Assert.Equal(("server", "https://contextindex.example.org"), (downloads.Source, downloads.Server));
        var file = Assert.Single(downloads.Files, f => f.FileName == msiName);
        Assert.Equal("/api/v1/account/agent/downloads/" + msiName, file.Url);
        Assert.Equal(msi, await alice.GetByteArrayAsync(file.Url));
        Assert.Equal(sums, await alice.GetByteArrayAsync("/api/v1/account/agent/downloads/SHA256SUMS.txt"));
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/v1/account/agent/downloads/..%2Fmirror.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/v1/account/agent/downloads/mirror.json")).StatusCode);
        Assert.False((await factory.Anonymous().GetAsync(file.Url)).IsSuccessStatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/admin/client-agents/packages")).StatusCode);
        Assert.Equal("release", (await alice.GetFromJsonAsync<AgentDownloadsResponse>("/api/v1/account/agent/downloads"))!.Source);

        var audit = await factory.AuditAsync("agent.packages-");
        Assert.Contains("agent.packages-imported", audit);
        Assert.Contains("agent.packages-removed", audit);
        Assert.Contains("agent.package-downloaded", await factory.AuditAsync("agent.package-downloaded"));
    }

    [Fact]
    public async Task Downloads_are_not_offered_while_the_client_agent_is_switched_off()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("alice", Roles.Reader);
        var alice = await factory.LoginAsync("alice", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync("/api/v1/account/agent/downloads")).StatusCode);
    }
}
