// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.ClientAgents;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Tests.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The client agent pages on a host of their own (fresh data directory <c>data-client-agent</c>, Central mode, the only mode that offers the
/// client agent): /admin/client-agents while the feature is off (the notice, the policy form), then switched on with two enrolled devices of
/// the administrator and one of another user: /account/agent (download, connect, devices, folders), a new enrollment code and the device list
/// of the administration page, the browser approval of a connecting agent (/account/agent/connect) and the agent packages stored on the server
/// (/admin/client-agents?tab=downloads). <c>CONTEXTINDEX_DOCS_AREAS=client-agent</c> runs only this host.
/// </summary>
public sealed partial class DocsPartC
{
    public async Task CaptureClientAgentAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-client-agent");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("Client agent (fresh data directory data-client-agent, Central mode)");
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, DocsResourceProbe.Register,
            new Dictionary<string, string>
            {
                ["ContextIndex:DeploymentMode"] = "Central",
                ["ContextIndex:AllowInsecureHttp"] = "true",
                ["ContextIndex:Database:Provider"] = "Sqlite",
                ["ContextIndex:PublicBaseUrl"] = "https://contextindex.example.org",
                ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
                ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000",
            });
        var admin = await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        var state = await AdminCentralSignInAsync(browser, target);

        // Off (the default): the notice and the policy form.
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("Client agent (off)", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/admin/client-agents");
                await page.Locator("[data-testid=agent-admin-notice]").WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/admin-notice", "/admin/client-agents", new Regions
                {
                    { "notice", "[data-ui-id='admin.client-agents.notice']" },
                    { "tabs", ".ci-tabset > [role=tablist]" },
                    { "overview", "[data-ui-id='admin.client-agents.overview']" },
                });
                await GotoAsync(page, "/admin/client-agents?tab=policy");
                await page.Locator("[data-testid=agent-policy-form]").WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/admin-policy", "/admin/client-agents?tab=policy", new Regions
                {
                    { "enabled", "[data-ui-id='admin.client-agents.policy.enabled']" },
                    { "roles", "[data-ui-id='admin.client-agents.policy.allowed-roles']" },
                    { "quota", "[data-ui-id='admin.client-agents.policy.quota']" },
                    { "group-quotas", "[data-ui-id='admin.client-agents.policy.group-quotas']" },
                    { "secret-scan", "[data-ui-id='admin.client-agents.policy.secret-scan']" },
                });
                await DetailAsync(page, variant, "client-agents/admin-policy-notifications", "[data-ui-id='admin.client-agents.policy.notifications']", new Regions
                {
                    { "stale", "[data-ui-id='admin.client-agents.policy.stale-device-days']" },
                    { "quota-warning", "[data-ui-id='admin.client-agents.policy.quota-warning']" },
                });
            });
            shots.Save();
        }

        // On, with devices: the administrator's laptop and Mac, and a colleague's laptop.
        await target.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(new ClientAgentPolicy { Enabled = true }, admin.UserName!, admin.Id, CancellationToken.None);
        var colleague = await target.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "sam.lee", DisplayName = "Sam Lee", Email = "sam.lee@example.org" };
            await users.CreateAsync(user, DemoHost.AdminPassword);
            await users.AddToRoleAsync(user, Roles.Reader);
            return user;
        });
        foreach (var (owner, name, platform, os) in new[]
                 {
                     (admin, "Work laptop", "win-x64", "Windows 11 Pro"), (admin, "Mac mini", "osx-arm64", "macOS 15"), (colleague, "sam-thinkpad", "linux-x64", "Ubuntu 24.04"),
                 })
        {
            await target.WithScopeAsync(async sp =>
            {
                var devices = sp.GetRequiredService<AgentDeviceService>();
                var caller = new AccessScope { IsAuthenticated = true, UserId = owner.Id, DisplayName = owner.DisplayName ?? owner.UserName! };
                var code = await devices.CreateCodeAsync(caller, null, null, [], CancellationToken.None);
                await devices.EnrollAsync(new AgentEnrollRequest(code.Code, name, platform, "1.0.0") { OsDescription = os }, "10.0.0.5", CancellationToken.None);
            });
        }

        // The packages on this server (P2-05): imported like an offline site does (small stand-in files; the hashes match SHA256SUMS.txt).
        var packages = target.Services.GetRequiredService<ClientAgentPackageService>();
        // A development build's version carries its commit as build metadata (0.9.0-dev+<commit>), which no package file name may hold: the
        // docs host offers the packages of the version without it, as a release does.
        packages.Version = packages.Version.Split('+')[0];
        await using (var import = packages.BeginImport())
        {
            var sums = new System.Text.StringBuilder();
            foreach (var file in new[] { "win-x64.msi", "win-x64.zip", "osx-arm64.pkg", "osx-arm64.tar.gz", "linux-x64.deb", "linux-x64.rpm", "linux-x64.tar.gz", "linux-arm64.tar.gz" })
            {
                var name = $"contextindex-agent-{packages.Version}-{file}";
                var bytes = System.Text.Encoding.UTF8.GetBytes("ContextIndex client agent " + name + new string('.', 4096));
                sums.Append(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))).Append("  ").Append(name).Append('\n');
                using var content = new MemoryStream(bytes);
                await import.AddAsync(name, content, CancellationToken.None);
            }
            using (var checksums = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(sums.ToString())))
                await import.AddAsync(ClientAgentPackageService.ChecksumsFileName, checksums, CancellationToken.None);
            await import.CompleteAsync(admin.UserName!, admin.Id, CancellationToken.None);
        }
        // The colleague's personal area with an own quota (the areas tab lists it with its metadata).
        await target.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<PersonalAreaAdministration>().SetQuotaAsync(AccessScope.LocalAdministrator("docs"), colleague.Id, 10 * ClientAgentPolicy.GiB,
                CancellationToken.None);
        });

        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("Client agent (on)", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/account/agent");
                await page.Locator("[data-testid=agent-device-active]").First.WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/account-page", "/account/agent", new Regions
                {
                    { "download", "[data-ui-id='account.agent.download']" },
                    { "connect", "[data-ui-id='account.agent.connect']" },
                    { "devices", "[data-ui-id='account.agent.devices']" },
                    { "folders", "[data-ui-id='account.agent.folders']" },
                });
                await DetailAsync(page, variant, "client-agents/account-usage", "[data-ui-id='account.agent.usage']", new Regions
                {
                    { "period", "[data-ui-id='account.agent.usage.period']" },
                    { "totals", "[data-ui-id='account.agent.usage.totals']" },
                });
                await page.Locator("[data-testid=agent-create-code]").ClickAsync();
                await page.Locator("[data-testid=agent-code-value]").WaitForAsync();
                await SettleAsync(page);
                await DetailAsync(page, variant, "client-agents/account-code", "[data-ui-id='account.agent.connect']", new Regions
                {
                    { "code", "[data-ui-id='account.agent.connect.code']" },
                    { "command", "[data-ui-id='account.agent.connect.command']" },
                    { "expires", "[data-testid=agent-code-expires]" },
                });
                // Withdraw it again: every variant creates its own.
                await page.Locator("[data-testid=agent-withdraw-code]").ClickAsync();
                await page.Locator("[data-testid=agent-code-value]").WaitForAsync(new() { State = WaitForSelectorState.Detached });

                // The browser approval (P2-04): an agent asked to connect; the page shows what it reported.
                var started = await target.WithScopeAsync(sp => sp.GetRequiredService<AgentConnectService>().StartAsync(
                    new AgentConnectStartRequest("Build server", "linux-x64", "1.0.0") { OsDescription = "Ubuntu 24.04" }, "10.0.0.17",
                    "https://contextindex.example.org" + ClientAgentProtocol.ConnectPagePath, CancellationToken.None));
                await GotoAsync(page, ClientAgentProtocol.ConnectPagePath + "?code=" + started.UserCode);
                await page.Locator("[data-testid=agent-approve-request]").WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/account-approve", ClientAgentProtocol.ConnectPagePath, new Regions
                {
                    { "code", "[data-ui-id='account.agent.approve.code']" },
                    { "request", "[data-ui-id='account.agent.approve.request']" },
                    { "approve", "[data-ui-id='account.agent.approve.approve']" },
                });

                await GotoAsync(page, "/admin/client-agents?tab=downloads");
                await page.Locator("[data-testid=agent-packages-summary]").WaitForAsync();
                await SettleAsync(page);
                // The buttons beside the section title, as in English: Greek wraps them under the description, with no free place for a number.
                var window = await shots.FitRowAsync(page, "[data-ui-id='admin.client-agents.downloads'] .ci-section-titles",
                    "[data-ui-id='admin.client-agents.downloads.import']", "client-agents/admin-downloads");
                await PageAsync(page, variant, "client-agents/admin-downloads", "/admin/client-agents?tab=downloads", new Regions
                {
                    { "packages", "[data-ui-id='admin.client-agents.downloads']" },
                    { "fetch", "[data-ui-id='admin.client-agents.downloads.fetch']" },
                    { "import", "[data-ui-id='admin.client-agents.downloads.import']" },
                });
                await DocsShots.RestoreWindowAsync(page, window);

                await GotoAsync(page, "/admin/client-agents?tab=devices");
                await page.Locator("[data-testid=agent-admin-revoke]").First.WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/admin-devices", "/admin/client-agents?tab=devices", new Regions
                {
                    { "filter", "[data-ui-id='admin.client-agents.devices.filter']" },
                    { "devices", "[data-testid=agent-admin-devices]" },
                });

                // A device's diagnostics (metadata only).
                await page.Locator("[data-testid=agent-device-diagnostics]").First.ClickAsync();
                await page.Locator("[data-ui-id='admin.client-agents.diagnostics.device']").WaitForAsync();
                await SettleAsync(page);
                await DetailAsync(page, variant, "client-agents/admin-diagnostics", "[data-ui-id='admin.client-agents.diagnostics']", new Regions
                {
                    { "problems", "[data-ui-id='admin.client-agents.diagnostics.problems']" },
                    { "device", "[data-ui-id='admin.client-agents.diagnostics.device']" },
                    { "sessions", "[data-ui-id='admin.client-agents.diagnostics.sessions']" },
                });

                await GotoAsync(page, "/admin/client-agents?tab=areas");
                await page.Locator("[data-testid=agent-area-quota]").First.WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/admin-areas", "/admin/client-agents?tab=areas", new Regions
                {
                    { "areas", "[data-testid=agent-admin-areas]" },
                    { "quota", "[data-testid=agent-area-quota]" },
                    { "suspend", "[data-testid=agent-area-suspend]" },
                    { "delete", "[data-testid=agent-area-delete]" },
                });

                await GotoAsync(page, "/admin/client-agents?tab=usage");
                await page.Locator("[data-testid=agent-usage-users]").WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "client-agents/admin-usage", "/admin/client-agents?tab=usage", new Regions
                {
                    { "period", "[data-ui-id='admin.client-agents.usage.period']" },
                    { "total", "[data-ui-id='admin.client-agents.usage.total']" },
                    { "teams", "[data-ui-id='admin.client-agents.usage.teams']" },
                    { "users", "[data-ui-id='admin.client-agents.usage.users']" },
                });
            });
            shots.Save();
        }
    }
}
