// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The service behind the client agent pages (ticket P1-08): the account view (availability, own devices only, kept while the feature is off),
/// codes created there, the administration view (every device, metadata only, owner names, the overview), the notice callout while the feature
/// is off (dismissed per administrator and audited once), the policy saved through it (administrators only, audited) and the download links.
/// </summary>
public sealed class ClientAgentDashboardServiceTests
{
    private static readonly Dictionary<string, string?> Central = new() { ["ContextIndex:DeploymentMode"] = "Central" };

    private static async Task<AccessScope> CreateUserAsync(TestEnvironment env, string name, string role)
    {
        var id = await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name, DisplayName = name.ToUpperInvariant() };
            var created = await users.CreateAsync(user, "Agent-password-1");
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, role);
            return user.Id;
        });
        return new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name.ToUpperInvariant(), IsAdministrator = role == Roles.Administrator };
    }

    private static Task<T> DashboardAsync<T>(TestEnvironment env, Func<IClientAgentDashboard, Task<T>> action) =>
        env.WithScopeAsync(sp => action(sp.GetRequiredService<IClientAgentDashboard>()));

    private static Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync());

    private static Task<AgentEnrollResponse> EnrollAsync(TestEnvironment env, string code, string name) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<AgentDeviceService>()
            .EnrollAsync(new AgentEnrollRequest(code, name, "win-x64", "1.0.0") { OsDescription = "Windows 11" }, "10.0.0.5", CancellationToken.None));

    [Fact]
    public async Task The_account_view_shows_only_the_own_devices_and_keeps_them_while_the_feature_is_off()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Central);
        var alice = await CreateUserAsync(env, "alice", Roles.Reader);
        var bob = await CreateUserAsync(env, "bob", Roles.Reader);

        var off = await DashboardAsync(env, d => d.GetAccountAsync(alice, null, CancellationToken.None));
        Assert.Equal(ClientAgentAvailability.Disabled, off.Availability);
        Assert.Empty(off.Devices);

        await DashboardAsync(env, d => d.SavePolicyAsync(TestEnvironment.Admin, new ClientAgentPolicy { Enabled = true, EnrollmentCodeMinutes = 20 }, CancellationToken.None));
        var code = await DashboardAsync(env, d => d.CreateCodeAsync(alice, null, null, CancellationToken.None));
        Assert.Equal(alice.UserId, code.OwnerUserId);
        Assert.Single(await AuditAsync(env, "agent.code-created"));
        var laptop = await EnrollAsync(env, code.Code, "alice-laptop");
        await EnrollAsync(env, (await DashboardAsync(env, d => d.CreateCodeAsync(bob, null, null, CancellationToken.None))).Code, "bob-laptop");

        var view = await DashboardAsync(env, d => d.GetAccountAsync(alice, null, CancellationToken.None));
        Assert.Equal((ClientAgentAvailability.Available, 20, 5), (view.Availability, view.CodeMinutes, view.MaxDevices));
        var device = Assert.Single(view.Devices);
        Assert.Equal((laptop.DeviceId, "alice-laptop", "win-x64"), (device.Id, device.Name, device.Platform));
        Assert.Empty(view.Folders);

        // Switched off again: the device stays visible (and revocable) for its owner.
        await DashboardAsync(env, d => d.SavePolicyAsync(TestEnvironment.Admin, new ClientAgentPolicy { Enabled = false }, CancellationToken.None));
        var later = await DashboardAsync(env, d => d.GetAccountAsync(alice, null, CancellationToken.None));
        Assert.Equal(ClientAgentAvailability.Disabled, later.Availability);
        Assert.Single(later.Devices);
        await env.WithScopeAsync(async sp => { await sp.GetRequiredService<IClientAgentDashboard>().RevokeDeviceAsync(alice, laptop.DeviceId, CancellationToken.None); return 0; });
        Assert.NotNull(Assert.Single((await DashboardAsync(env, d => d.GetAccountAsync(alice, null, CancellationToken.None))).Devices).RevokedAt);
        Assert.Single(await AuditAsync(env, "agent.device-revoked"));

        // Another user's device can't be revoked through the account page.
        var bobs = Assert.Single((await DashboardAsync(env, d => d.GetAdminAsync(TestEnvironment.Admin, false, CancellationToken.None))).Devices);
        await Assert.ThrowsAnyAsync<Exception>(() => DashboardAsync(env, async d => { await d.RevokeDeviceAsync(alice, bobs.Id, CancellationToken.None); return 0; }));
    }

    [Fact]
    public async Task A_policy_that_names_groups_admits_only_their_members()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Central);
        var alice = await CreateUserAsync(env, "alice", Roles.Reader);
        await DashboardAsync(env, d => d.SavePolicyAsync(TestEnvironment.Admin, new ClientAgentPolicy { Enabled = true, AllowedGroups = ["developers"] }, CancellationToken.None));
        Assert.Equal(ClientAgentAvailability.NotAllowed, await DashboardAsync(env, d => d.AvailabilityAsync(alice, ["sales"], CancellationToken.None)));
        Assert.Equal(ClientAgentAvailability.Available, await DashboardAsync(env, d => d.AvailabilityAsync(alice, ["developers"], CancellationToken.None)));
    }

    [Fact]
    public async Task Outside_central_mode_the_client_agent_is_not_offered_and_no_notice_is_shown()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var alice = await CreateUserAsync(env, "alice", Roles.Reader);
        Assert.Equal(ClientAgentAvailability.NotOffered, await DashboardAsync(env, d => d.AvailabilityAsync(alice, null, CancellationToken.None)));
        var admin = await DashboardAsync(env, d => d.GetAdminAsync(TestEnvironment.Admin, false, CancellationToken.None));
        Assert.False(admin.Offered);
        Assert.False(admin.ShowNotice);
    }

    [Fact]
    public async Task The_notice_is_shown_while_the_feature_is_off_and_each_administrator_dismisses_it_once_audited()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Central);
        var first = await CreateUserAsync(env, "first-admin", Roles.Administrator);
        var second = await CreateUserAsync(env, "second-admin", Roles.Administrator);
        var reader = await CreateUserAsync(env, "reader", Roles.Reader);

        var view = await DashboardAsync(env, d => d.GetAdminAsync(first, false, CancellationToken.None));
        Assert.True(view.Offered);
        Assert.False(view.Policy.Enabled);
        Assert.True(view.ShowNotice);

        await DashboardAsync(env, async d => { await d.DismissNoticeAsync(first, CancellationToken.None); return 0; });
        await DashboardAsync(env, async d => { await d.DismissNoticeAsync(first, CancellationToken.None); return 0; });
        Assert.False((await DashboardAsync(env, d => d.GetAdminAsync(first, false, CancellationToken.None))).ShowNotice);
        Assert.True((await DashboardAsync(env, d => d.GetAdminAsync(second, false, CancellationToken.None))).ShowNotice);
        var audit = Assert.Single(await AuditAsync(env, ClientAgentNoticeCallout.DismissedAction));
        Assert.Equal(("FIRST-ADMIN", first.UserId, ClientAgentPolicyService.SettingsKey), (audit.Actor, audit.ActorId, audit.Target));
        Assert.NotNull(AuditActions.Find(audit.Action));

        // Switched on, nobody sees it.
        await DashboardAsync(env, d => d.SavePolicyAsync(second, new ClientAgentPolicy { Enabled = true }, CancellationToken.None));
        Assert.False((await DashboardAsync(env, d => d.GetAdminAsync(second, false, CancellationToken.None))).ShowNotice);
        var changed = Assert.Single(await AuditAsync(env, ClientAgentPolicyService.ChangedAction));
        Assert.Equal("SECOND-ADMIN", changed.Actor);

        // Not for users.
        await Assert.ThrowsAsync<AccessDeniedException>(() => DashboardAsync(env, d => d.GetAdminAsync(reader, false, CancellationToken.None)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => DashboardAsync(env, async d => { await d.DismissNoticeAsync(reader, CancellationToken.None); return 0; }));
        await Assert.ThrowsAsync<AccessDeniedException>(() => DashboardAsync(env, d => d.SavePolicyAsync(reader, new ClientAgentPolicy(), CancellationToken.None)));
    }

    [Fact]
    public async Task The_administration_view_lists_every_device_with_its_owner_and_counts_the_active_ones()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Central);
        var alice = await CreateUserAsync(env, "alice", Roles.Reader);
        var bob = await CreateUserAsync(env, "bob", Roles.Reader);
        await DashboardAsync(env, d => d.SavePolicyAsync(TestEnvironment.Admin, new ClientAgentPolicy { Enabled = true }, CancellationToken.None));
        var a = await EnrollAsync(env, (await DashboardAsync(env, d => d.CreateCodeAsync(alice, null, null, CancellationToken.None))).Code, "alice-pc");
        await EnrollAsync(env, (await DashboardAsync(env, d => d.CreateCodeAsync(bob, null, null, CancellationToken.None))).Code, "bob-pc");
        await DashboardAsync(env, async d => { await d.RevokeDeviceAsync(TestEnvironment.Admin, a.DeviceId, CancellationToken.None); return 0; });

        var view = await DashboardAsync(env, d => d.GetAdminAsync(TestEnvironment.Admin, false, CancellationToken.None));
        Assert.Equal(["bob-pc"], view.Devices.Select(d => d.Name));
        Assert.Equal((1, 1, 1), (view.Overview.Devices, view.Overview.ActiveLast24Hours, view.Overview.Users));
        Assert.Equal("BOB", view.OwnerNames[bob.UserId!]);
        var all = await DashboardAsync(env, d => d.GetAdminAsync(TestEnvironment.Admin, true, CancellationToken.None));
        Assert.Equal(["alice-pc", "bob-pc"], all.Devices.Select(d => d.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_rejected_policy_names_the_field_and_changes_nothing()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Central);
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            DashboardAsync(env, d => d.SavePolicyAsync(TestEnvironment.Admin, new ClientAgentPolicy { Enabled = true, MaxDevicesPerUser = 0 }, CancellationToken.None)));
        Assert.Contains("MaxDevicesPerUser", error.Errors.Keys);
        Assert.False((await DashboardAsync(env, d => d.GetAdminAsync(TestEnvironment.Admin, false, CancellationToken.None))).Policy.Enabled);
        Assert.Empty(await AuditAsync(env, ClientAgentPolicyService.ChangedAction));
    }

    [Fact]
    public void Downloads_link_the_release_assets_of_the_version_and_the_latest_release_for_development_builds()
    {
        var release = ClientAgentDownloads.For("1.4.0", null, developmentBuild: false);
        Assert.Equal(6, release.Count);
        var windows = release.First(a => a.Os == "windows");
        Assert.Equal(("win-x64", "contextindex-agent-1.4.0-win-x64.zip"), (windows.RuntimeIdentifier, windows.FileName));
        Assert.Equal("https://github.com/context-index/ContextIndex/releases/download/v1.4.0/contextindex-agent-1.4.0-win-x64.zip", windows.Url);
        Assert.EndsWith("-linux-arm64.tar.gz", release.Single(a => a.RuntimeIdentifier == "linux-arm64").FileName, StringComparison.Ordinal);
        // Windows on ARM and Intel Macs have their own archives; the usual platform of each family stays first.
        Assert.Equal("contextindex-agent-1.4.0-win-arm64.zip", release.Single(a => a.RuntimeIdentifier == "win-arm64").FileName);
        Assert.Equal("contextindex-agent-1.4.0-osx-x64.tar.gz", release.Single(a => a.RuntimeIdentifier == "osx-x64").FileName);
        Assert.Equal("osx-arm64", release.First(a => a.Os == "macos").RuntimeIdentifier);
        Assert.Equal("https://github.com/context-index/ContextIndex/releases/download/v1.4.0/SHA256SUMS.txt", ClientAgentDownloads.Checksums("1.4.0", null, false));
        Assert.All(ClientAgentDownloads.For("1.4.0-dev", null, developmentBuild: true), a => Assert.Equal("https://github.com/context-index/ContextIndex/releases/latest", a.Url));

        Assert.Equal("windows", ClientAgentDownloads.OsFromBrowser("Win32"));
        Assert.Equal("macos", ClientAgentDownloads.OsFromBrowser("macOS"));
        Assert.Equal("linux", ClientAgentDownloads.OsFromBrowser("Linux x86_64"));
        Assert.Null(ClientAgentDownloads.OsFromBrowser("iPhone"));
    }

    /// <summary>
    /// Every link of /account/agent names an asset the release really publishes: the platforms and names of
    /// <c>scripts/release/build-agent-artifact.sh</c>, the asset list of <c>scripts/release/check-checksums.py</c> and the archives job of
    /// <c>.github/workflows/release.yml</c>, and the checksum file of <c>scripts/release/checksums.sh</c> (named in check-checksums.py).
    /// </summary>
    [Fact]
    public void The_download_links_name_the_release_assets_of_the_release_scripts()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "ContextIndex.sln"))) root = root.Parent;
        Assert.NotNull(root);
        string Read(string relative) => File.ReadAllText(Path.Combine(root.FullName, relative));

        var checksums = Read("scripts/release/check-checksums.py");
        // The agent's platforms: the server's (RIDS) plus those of AGENT_RIDS = RIDS + [...] (Intel Macs get only the agent).
        var rids = System.Text.RegularExpressions.Regex.Match(checksums, @"^RIDS = \[(?<list>[^\]]*)\]", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Groups["list"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(r => r.Trim('"')).ToList();
        rids.AddRange(System.Text.RegularExpressions.Regex.Match(checksums, @"^AGENT_RIDS = RIDS \+ \[(?<list>[^\]]*)\]", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Groups["list"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(r => r.Trim('"')));
        Assert.Contains("osx-x64", rids);
        Assert.Equal(rids.Order(StringComparer.Ordinal), ClientAgentDownloads.Platforms.Select(p => p.Rid).Order(StringComparer.Ordinal));
        Assert.Contains("contextindex-agent-{version}-{rid}", checksums, StringComparison.Ordinal);

        var script = Read("scripts/release/build-agent-artifact.sh");
        Assert.Contains("NAME=\"contextindex-agent-${VERSION}-${RID}\"", script, StringComparison.Ordinal);
        foreach (var rid in rids) Assert.Contains(rid, script, StringComparison.Ordinal);
        Assert.Contains("scripts/release/build-agent-artifact.sh", Read(".github/workflows/release.yml"), StringComparison.Ordinal);
        Assert.Contains($"SUMS = \"{ClientAgentDownloads.ChecksumsFileName}\"", checksums, StringComparison.Ordinal);

        foreach (var archive in ClientAgentDownloads.For("2.0.0-beta.1", "acme/contextindex", developmentBuild: false))
        {
            var extension = archive.RuntimeIdentifier.StartsWith("win-", StringComparison.Ordinal) ? "zip" : "tar.gz";
            Assert.Equal($"contextindex-agent-2.0.0-beta.1-{archive.RuntimeIdentifier}.{extension}", archive.FileName);
            Assert.Equal($"https://github.com/acme/contextindex/releases/download/v2.0.0-beta.1/{archive.FileName}", archive.Url);
        }
    }
}
