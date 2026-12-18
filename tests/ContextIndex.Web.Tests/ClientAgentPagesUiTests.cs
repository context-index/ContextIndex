// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Pages.Account;
using ContextIndex.Web.Components.Pages.Admin;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The client agent pages (ticket P1-08): /account/agent (unavailable, no devices, devices with a revoked one, the enrollment code shown once with
/// its command and expiry, revoke and rename) and /admin/client-agents (the notice while the feature is off and its dismissal, every device with
/// revoke, the policy form with save, discard and field errors). Every page, section and action carries its data-ui-id; the services behind
/// the pages (IClientAgentDashboard) are replaced by a recording fake.
/// </summary>
public sealed class ClientAgentPagesUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeDashboard dashboard = new();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private sealed class SignedIn : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u-alice")], "test"))));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    /// <summary>Records the calls of the pages and answers with the views the test sets.</summary>
    internal sealed class FakeDashboard : IClientAgentDashboard
    {
        public ClientAgentAccountView Account { get; set; } = AccountView(ClientAgentAvailability.Available, []);
        public ClientAgentAdminView Admin { get; set; } = AdminView(showNotice: false, []);
        public List<string> Calls { get; } = [];
        public ClientAgentPolicy? Saved { get; private set; }
        public Dictionary<string, string[]>? SaveErrors { get; set; }

        public Task<ClientAgentAvailability> AvailabilityAsync(AccessScope caller, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken) =>
            Task.FromResult(Account.Availability);

        public Task<ClientAgentAccountView> GetAccountAsync(AccessScope caller, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken) =>
            Task.FromResult(Account);

        public Task<CreatedEnrollmentCode> CreateCodeAsync(AccessScope caller, string? purpose, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken)
        {
            Calls.Add("create-code");
            return Task.FromResult(new CreatedEnrollmentCode(Guid.NewGuid(), "ABCD-EFGH-JKMN", "interactive", "u-alice", new DateTimeOffset(2026, 12, 10, 14, 15, 0, TimeSpan.Zero)));
        }

        public Task RevokeCodeAsync(AccessScope caller, Guid id, CancellationToken cancellationToken)
        {
            Calls.Add("revoke-code");
            return Task.CompletedTask;
        }

        public Task RenameDeviceAsync(AccessScope caller, Guid id, string name, CancellationToken cancellationToken)
        {
            Calls.Add($"rename:{id}:{name}");
            return Task.CompletedTask;
        }

        public Task RevokeDeviceAsync(AccessScope caller, Guid id, CancellationToken cancellationToken)
        {
            Calls.Add($"revoke:{id}");
            Account = Account with { Devices = Account.Devices.Select(d => d.Id == id ? d with { RevokedAt = DateTimeOffset.UtcNow } : d).ToList() };
            Admin = Admin with { Devices = Admin.Devices.Where(d => d.Id != id).ToList() };
            return Task.CompletedTask;
        }

        public Task<ClientAgentAdminView> GetAdminAsync(AccessScope caller, bool includeRevoked, CancellationToken cancellationToken) => Task.FromResult(Admin);

        public Task<ClientAgentPolicy> SavePolicyAsync(AccessScope caller, ClientAgentPolicy policy, CancellationToken cancellationToken)
        {
            Calls.Add("save-policy");
            if (SaveErrors is { } errors) throw new ValidationException(errors);
            Saved = policy;
            Admin = Admin with { Policy = policy, ShowNotice = Admin.ShowNotice && !policy.Enabled };
            return Task.FromResult(policy);
        }

        public Task DismissNoticeAsync(AccessScope caller, CancellationToken cancellationToken)
        {
            Calls.Add("dismiss-notice");
            Admin = Admin with { ShowNotice = false };
            return Task.CompletedTask;
        }

        public AgentConnectRequestInfo? ConnectRequest { get; set; }

        public Task<AgentConnectRequestInfo?> FindConnectRequestAsync(AccessScope caller, string userCode, CancellationToken cancellationToken)
        {
            Calls.Add($"find-connect:{userCode}");
            return Task.FromResult(ConnectRequest);
        }

        public Task<AgentConnectRequestInfo> ApproveConnectAsync(AccessScope caller, string userCode, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken)
        {
            Calls.Add($"approve-connect:{userCode}");
            return Task.FromResult(ConnectRequest!);
        }

        public Task<AgentConnectRequestInfo> DenyConnectAsync(AccessScope caller, string userCode, CancellationToken cancellationToken)
        {
            Calls.Add($"deny-connect:{userCode}");
            return Task.FromResult(ConnectRequest!);
        }

        public Task SuspendAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
        {
            Calls.Add("suspend:" + ownerUserId);
            Admin = Admin with
            {
                Areas = Admin.Areas.Select(a => a.OwnerUserId == ownerUserId
                    ? a with { SuspendedAt = Now, SuspensionReason = PersonalAreaSuspensions.Administrator } : a).ToList(),
            };
            return Task.CompletedTask;
        }

        public Task ResumeAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
        {
            Calls.Add("resume:" + ownerUserId);
            Admin = Admin with { Areas = Admin.Areas.Select(a => a.OwnerUserId == ownerUserId ? a with { SuspendedAt = null, SuspensionReason = null } : a).ToList() };
            return Task.CompletedTask;
        }

        public Task DeleteAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
        {
            Calls.Add("delete-area:" + ownerUserId);
            Admin = Admin with { Areas = Admin.Areas.Where(a => a.OwnerUserId != ownerUserId).ToList() };
            return Task.CompletedTask;
        }

        public Task SetAreaQuotaAsync(AccessScope caller, string ownerUserId, long? quotaBytes, CancellationToken cancellationToken)
        {
            Calls.Add($"quota:{ownerUserId}:{quotaBytes?.ToString(CultureInfo.InvariantCulture) ?? "policy"}");
            return Task.CompletedTask;
        }

        /// <summary>Kept apart from <see cref="Calls"/>: the account page reads the own usage on every visit.</summary>
        public List<string> UsageCalls { get; } = [];
        public ClientAgentOwnUsage OwnUsage { get; set; } = new(30, new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero), 0, ClientAgentUsageCounts.None);
        public ClientAgentUsageReport Report { get; set; } = new(30, new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero), [], [], ClientAgentUsageCounts.None);

        public Task<ClientAgentOwnUsage> OwnUsageAsync(AccessScope caller, int? days, CancellationToken cancellationToken)
        {
            UsageCalls.Add("own:" + days);
            return Task.FromResult(OwnUsage);
        }

        public Task<ClientAgentUsageReport> UsageReportAsync(AccessScope caller, int? days, CancellationToken cancellationToken)
        {
            UsageCalls.Add("report:" + days);
            return Task.FromResult(Report);
        }

        public ClientAgentDeviceDiagnostics? DeviceDiagnostics { get; set; }
        public ClientAgentUserDiagnostics? UserDiagnostics { get; set; }

        public Task<ClientAgentDeviceDiagnostics> DeviceDiagnosticsAsync(AccessScope caller, Guid deviceId, CancellationToken cancellationToken)
        {
            Calls.Add("device-diagnostics:" + deviceId);
            return Task.FromResult(DeviceDiagnostics!);
        }

        public Task<ClientAgentUserDiagnostics> UserDiagnosticsAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
        {
            Calls.Add("user-diagnostics:" + ownerUserId);
            return Task.FromResult(UserDiagnostics!);
        }
    }

    public ClientAgentPagesUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new SignedIn(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(new FeatureUsageCounters());
        context.Services.AddSingleton<IClientAgentDashboard>(dashboard);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<string?>("ci.clientPlatform").SetResult("Windows");
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    internal static AgentDeviceInfo Device(string name, bool revoked = false, string owner = "u-alice") =>
        new(Guid.NewGuid(), owner, owner == "u-alice" ? "Alice" : "Bob", name, "win-x64", "Windows 11", "1.0.0", "code", Now.AddDays(-3), Now.AddMinutes(-5), Now.AddDays(-3),
            revoked ? Now.AddDays(-1) : null, revoked ? "revoked by its owner" : null);

    internal static ClientAgentAccountView AccountView(ClientAgentAvailability availability, IReadOnlyList<AgentDeviceInfo> devices,
        IReadOnlyList<ClientAgentFolderInfo>? folders = null) =>
        new(availability, 15, 5, 5 * ClientAgentPolicy.GiB, 300 * ClientAgentPolicy.MiB, 1234, devices, folders ?? [], []);

    internal static ClientAgentAdminView AdminView(bool showNotice, IReadOnlyList<AgentDeviceInfo> devices, bool enabled = false) =>
        new(true, new ClientAgentPolicy { Enabled = enabled }, showNotice, new ClientAgentOverview(devices.Count, 1, 1, 0, 0, 0), devices, [],
            new Dictionary<string, string> { ["u-alice"] = "Alice", ["u-bob"] = "Bob" });

    private IRenderedComponent<ClientAgentPage> RenderAccount() => context.Render<ClientAgentPage>();

    private IRenderedComponent<ClientAgentsPage> RenderAdmin(string? tab = null)
    {
        if (tab is not null) context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/admin/client-agents?tab=" + tab);
        return context.Render<ClientAgentsPage>();
    }

    private static void HasUiIds<T>(IRenderedComponent<T> cut, params string[] ids) where T : Microsoft.AspNetCore.Components.IComponent
    {
        foreach (var id in ids) Assert.True(cut.FindAll($"[data-ui-id='{id}']").Count > 0, $"data-ui-id {id} is missing");
    }

    // ------------------------------------------------------------------------------------------------ /account/agent

    [Fact]
    public void The_account_page_explains_when_the_feature_is_off_and_still_lists_the_devices()
    {
        dashboard.Account = AccountView(ClientAgentAvailability.Disabled, [Device("laptop")]);
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-unavailable']")));
        Assert.Contains("has not switched the client agent on", cut.Find("[data-testid='agent-unavailable']").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid='agent-create-code']"));
        Assert.Empty(cut.FindAll("[data-testid='agent-download']"));
        Assert.Contains("laptop", cut.Find("[data-testid='agent-devices']").TextContent, StringComparison.Ordinal);
        HasUiIds(cut, "account.agent", "account.agent.availability", "account.agent.devices", "account.agent.folders", "account.agent.storage");
    }

    [Fact]
    public void Without_devices_the_page_offers_the_download_for_the_browsers_system_and_a_code()
    {
        dashboard.Account = AccountView(ClientAgentAvailability.Available, []);
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-no-devices']")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-download-primary']")));
        var primary = cut.Find("[data-testid='agent-download-primary']");
        // Release builds link the archive of the release, development builds the latest release (Q13: GitHub release assets).
        Assert.StartsWith("https://github.com/context-index/ContextIndex/releases/", primary.GetAttribute("href") ?? "", StringComparison.Ordinal);
        Assert.Contains("Windows", primary.TextContent, StringComparison.Ordinal);
        Assert.Contains("win-x64", primary.TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("[data-testid='agent-no-folders']"));
        HasUiIds(cut, "account.agent.download", "account.agent.download.primary", "account.agent.download.other", "account.agent.download.checksums",
            "account.agent.connect", "account.agent.connect.create-code");
    }

    [Fact]
    public void Devices_show_platform_last_seen_and_state_and_revoked_ones_only_on_request()
    {
        dashboard.Account = AccountView(ClientAgentAvailability.Available, [Device("laptop"), Device("old-pc", revoked: true)]);
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.Contains("laptop", cut.Find("[data-testid='agent-devices']").TextContent, StringComparison.Ordinal));
        var devices = cut.Find("[data-testid='agent-devices']");
        Assert.DoesNotContain("old-pc", devices.TextContent, StringComparison.Ordinal);
        Assert.Contains("Windows (win-x64)", devices.TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("[data-testid='agent-device-active']"));

        cut.Find("input[data-ui-id='account.agent.devices.show-revoked']").Change(true);
        cut.WaitForAssertion(() => Assert.Contains("old-pc", cut.Find("[data-testid='agent-devices']").TextContent, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll("[data-testid='agent-device-revoked']"));
        HasUiIds(cut, "account.agent.devices.revoke", "account.agent.devices.rename");
    }

    [Fact]
    public void The_code_is_shown_once_with_its_command_and_its_expiry_in_the_browsers_time_zone()
    {
        dashboard.Account = AccountView(ClientAgentAvailability.Available, []);
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-create-code']")));
        cut.Find("[data-testid='agent-create-code']").Click();

        cut.WaitForAssertion(() => Assert.Equal("ABCD-EFGH-JKMN", cut.Find("[data-testid='agent-code-value']").TextContent.Trim()));
        Assert.Contains("contextindex-agent enroll", cut.Find("[data-testid='agent-enroll-command']").TextContent, StringComparison.Ordinal);
        Assert.Contains("--code ABCD-EFGH-JKMN", cut.Find("[data-testid='agent-enroll-command']").TextContent, StringComparison.Ordinal);
        // The expiry is a <time> in UTC that js/ci.js shows in the reader's zone.
        var time = cut.Find("[data-testid='agent-code-expires'] time");
        Assert.Equal("2026-12-10T14:15:00Z", time.GetAttribute("datetime"));
        Assert.True(time.HasAttribute("data-ci-local-time"));
        // OnAfterRenderAsync makes the call after the render, so wait for it (under load it lags the markup).
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.localTimes"));
        Assert.Equal(["create-code"], dashboard.Calls);
        HasUiIds(cut, "account.agent.connect.code", "account.agent.connect.command", "account.agent.connect.withdraw", "account.agent.connect.done");

        // Done: the code is gone for good (only its hash is stored); a new code needs a new click.
        cut.Find("[data-testid='agent-code-done']").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='agent-code-value']")));
        Assert.NotEmpty(cut.FindAll("[data-testid='agent-create-code']"));
    }

    [Fact]
    public void A_withdrawn_code_disappears()
    {
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-create-code']")));
        cut.Find("[data-testid='agent-create-code']").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-withdraw-code']")));
        cut.Find("[data-testid='agent-withdraw-code']").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='agent-code-value']")));
        Assert.Equal(["create-code", "revoke-code"], dashboard.Calls);
    }

    [Fact]
    public async Task Revoking_a_device_asks_first_and_shows_it_revoked()
    {
        var laptop = Device("laptop");
        dashboard.Account = AccountView(ClientAgentAvailability.Available, [laptop]);
        var host = context.Render<ConfirmHost>();
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-device-revoke']")));
        await cut.InvokeAsync(() => cut.Find("[data-testid='agent-device-revoke']").Click());
        host.WaitForAssertion(() => Assert.Contains("Revoke the device laptop?", host.Find("dialog").TextContent, StringComparison.Ordinal));
        host.FindAll("dialog button").Single(b => b.TextContent.Trim() == "Revoke").Click();

        cut.WaitForAssertion(() => Assert.Equal([$"revoke:{laptop.Id}"], dashboard.Calls));
        cut.WaitForAssertion(() => Assert.DoesNotContain("laptop", cut.Find("[data-testid='agent-devices']").TextContent, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll("[data-testid='agent-no-devices']"));
    }

    [Fact]
    public void The_device_limit_disables_new_codes()
    {
        dashboard.Account = AccountView(ClientAgentAvailability.Available, Enumerable.Range(1, 5).Select(i => Device("pc" + i)).ToList());
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-device-limit']")));
        Assert.True(cut.Find("[data-testid='agent-create-code']").HasAttribute("disabled"));
    }

    [Fact]
    public void Folders_show_their_project_sync_and_index_state()
    {
        var device = Device("laptop");
        var folder = new ClientAgentFolderInfo(Guid.NewGuid(), "u-abcdefghij", "Shop", "shop", device.Id, device.Name, ClientSourceStates.QuotaExceeded, 3, 12408,
            20 * ClientAgentPolicy.MiB, Now.AddMinutes(-10), Core.Indexing.IndexRunStatus.Succeeded, Now.AddMinutes(-8));
        dashboard.Account = AccountView(ClientAgentAvailability.Available, [device], [folder]);
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.Contains("Shop", cut.Find("[data-testid='agent-folders']").TextContent, StringComparison.Ordinal));
        var folders = cut.Find("[data-testid='agent-folders']");
        Assert.NotNull(folders.QuerySelector("a[href='/projects/u-abcdefghij']"));
        Assert.Contains("Quota exceeded", folders.TextContent, StringComparison.Ordinal);
        Assert.Contains("12,408", folders.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_account_page_renders_right_to_left_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        dashboard.Account = AccountView(ClientAgentAvailability.Available, [Device("laptop")]);
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.Contains("أجهزتي", cut.Find("[data-testid='agent-devices']").TextContent, StringComparison.Ordinal));
        Assert.Contains("وكيل العميل", cut.Markup, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ /admin/client-agents

    [Fact]
    public void The_account_page_shows_the_own_usage_of_the_last_30_days()
    {
        dashboard.OwnUsage = dashboard.OwnUsage with { Usage = ClientAgentUsageCounts.None with { Syncs = 12, UploadedBytes = 2048, IndexingSeconds = 3725 } };

        var cut = context.Render<ClientAgentPage>();

        cut.WaitForAssertion(() => Assert.Contains("1:02:05", cut.Find("[data-ui-id='account.agent.usage.totals']").TextContent, StringComparison.Ordinal));
        Assert.Equal(["own:30"], dashboard.UsageCalls);
    }

    [Fact]
    public void The_usage_report_is_read_only_when_its_tab_is_opened()
    {
        var usage = ClientAgentUsageCounts.None with { Folders = 2, StoredBytes = 4096, Syncs = 3 };
        dashboard.Report = dashboard.Report with
        {
            Users = [new ClientAgentUserUsage("u-alice", "Alice", ["engineering"], 1000, usage)],
            Teams = [new ClientAgentTeamUsage("engineering", 1, usage)],
            Total = usage,
        };
        var first = RenderAdmin();
        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll("[data-ui-id='admin.client-agents.overview']")));
        Assert.Empty(dashboard.UsageCalls);

        var overview = RenderAdmin("usage");

        overview.WaitForAssertion(() => Assert.Contains("engineering", overview.Find("[data-ui-id='admin.client-agents.usage.teams']").TextContent, StringComparison.Ordinal));
        Assert.Contains("Alice", overview.Find("[data-ui-id='admin.client-agents.usage.users']").TextContent, StringComparison.Ordinal);
        Assert.Equal(["report:30"], dashboard.UsageCalls);
    }

    [Fact]
    public void While_the_feature_is_off_the_administrator_sees_the_notice_and_can_dismiss_it()
    {
        dashboard.Admin = AdminView(showNotice: true, []);
        var cut = RenderAdmin();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-admin-notice']")));
        var notice = cut.Find("[data-testid='agent-admin-notice']");
        Assert.Contains("stays off until you switch it on", notice.TextContent, StringComparison.Ordinal);
        Assert.Equal("/admin/client-agents?tab=policy", cut.Find("[data-testid='agent-notice-policy']").GetAttribute("href"));
        HasUiIds(cut, "admin.client-agents", "admin.client-agents.notice", "admin.client-agents.notice.policy", "admin.client-agents.notice.dismiss",
            "admin.client-agents.overview");

        cut.Find("[data-testid='agent-notice-dismiss']").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='agent-admin-notice']")));
        Assert.Equal(["dismiss-notice"], dashboard.Calls);
    }

    [Fact]
    public void The_notice_is_not_shown_once_dismissed_or_switched_on()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true);
        var cut = RenderAdmin();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-admin-overview']")));
        Assert.Empty(cut.FindAll("[data-testid='agent-admin-notice']"));
    }

    [Fact]
    public async Task The_administrator_sees_every_device_metadata_only_and_revokes_one()
    {
        var bobs = Device("bob-laptop", owner: "u-bob");
        dashboard.Admin = AdminView(showNotice: false, [Device("alice-pc"), bobs], enabled: true);
        var host = context.Render<ConfirmHost>();
        var cut = RenderAdmin("devices");
        cut.WaitForAssertion(() => Assert.Contains("bob-laptop", cut.Find("[data-testid='agent-admin-devices']").TextContent, StringComparison.Ordinal));
        Assert.Contains("Bob", cut.Find("[data-testid='agent-admin-devices']").TextContent, StringComparison.Ordinal);
        HasUiIds(cut, "admin.client-agents.devices", "admin.client-agents.devices.filter", "admin.client-agents.devices.revoke");

        var revoke = cut.FindAll("[data-testid='agent-admin-revoke']")[1];
        await cut.InvokeAsync(() => revoke.Click());
        host.WaitForAssertion(() => Assert.Contains("bob-laptop of Bob", host.Find("dialog").TextContent, StringComparison.Ordinal));
        host.FindAll("dialog button").Single(b => b.TextContent.Trim() == "Revoke").Click();
        cut.WaitForAssertion(() => Assert.Equal([$"revoke:{bobs.Id}"], dashboard.Calls));
        cut.WaitForAssertion(() => Assert.DoesNotContain("bob-laptop", cut.Find("[data-testid='agent-admin-devices']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void The_policy_form_shows_the_defaults_and_saves_the_changes()
    {
        dashboard.Admin = AdminView(showNotice: true, []);
        var cut = RenderAdmin("policy");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-policy-form']")));
        Assert.False(cut.Find("#agent-policy-enabled").HasAttribute("checked"));
        Assert.Equal("5120", cut.Find("#agent-policy-quota").GetAttribute("value"));
        Assert.Equal("50", cut.Find("#agent-policy-max-file").GetAttribute("value"));
        Assert.Equal("15", cut.Find("#agent-policy-code-minutes").GetAttribute("value"));
        HasUiIds(cut, "admin.client-agents.policy", "admin.client-agents.policy.enabled", "admin.client-agents.policy.allowed-roles", "admin.client-agents.policy.quota", "admin.client-agents.policy.group-quotas",
            "admin.client-agents.policy.max-devices", "admin.client-agents.policy.secret-scan", "admin.client-agents.policy.code-lifetime",
            "admin.client-agents.policy.personal-indexing.cpu");
        Assert.Empty(cut.FindAll("[data-testid='agent-policy-save']"));

        cut.Find("#agent-policy-enabled").Change(true);
        cut.Find("#agent-policy-groups").Input("developers\nqa");
        cut.Find("#agent-policy-group-quotas").Input("developers = 20480");
        // Only a changed form shows the save bar (save, discard, the number of field errors).
        cut.WaitForElement("[data-testid='agent-policy-save']");
        HasUiIds(cut, "admin.client-agents.policy.save-bar", "admin.client-agents.policy.save", "admin.client-agents.policy.discard");
        cut.Find("[data-testid='agent-policy-save']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(dashboard.Saved));
        Assert.True(dashboard.Saved!.Enabled);
        Assert.Equal(["developers", "qa"], dashboard.Saved.AllowedGroups);
        Assert.Equal(5 * ClientAgentPolicy.GiB, dashboard.Saved.QuotaBytesPerUser);
        Assert.Equal(20 * ClientAgentPolicy.GiB, Assert.Single(dashboard.Saved.GroupQuotaBytes, q => q.Key == "developers").Value);
        // Saving switched the feature on: the notice is gone.
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='agent-admin-notice']")));
    }

    [Fact]
    public void A_group_quota_line_that_is_not_group_and_MB_is_not_saved()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true);
        var cut = RenderAdmin("policy");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-policy-form']")));
        cut.Find("#agent-policy-group-quotas").Input("developers");
        cut.WaitForElement("[data-testid='agent-policy-save']").Click();
        cut.WaitForAssertion(() => Assert.Contains("group = MB, each group once", cut.Find("#agent-policy-group-quotas").Closest(".ci-field")!.TextContent,
            StringComparison.Ordinal));
        Assert.Null(dashboard.Saved);
    }

    [Fact]
    public void A_rejected_policy_shows_the_field_error_and_keeps_the_input()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true);
        dashboard.SaveErrors = new Dictionary<string, string[]> { ["MaxDevicesPerUser"] = ["The value must be between 1 and 50."] };
        var cut = RenderAdmin("policy");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-policy-form']")));
        cut.Find("#agent-policy-max-devices").Input("99");
        cut.WaitForElement("[data-testid='agent-policy-save']").Click();
        cut.WaitForAssertion(() => Assert.Contains("between 1 and 50", cut.Find("#agent-policy-max-devices").Closest(".ci-field")!.TextContent,
            StringComparison.Ordinal));
        Assert.Equal("99", cut.Find("#agent-policy-max-devices").GetAttribute("value"));
        Assert.Null(dashboard.Saved);
    }

    // ------------------------------------------------------------------------------------------------ /account/agent/connect

    private static AgentConnectRequestInfo ConnectRequest() =>
        new(Guid.NewGuid(), "ABCD-EFGH", "build-laptop", "linux-x64", "Ubuntu 24.04", "1.0.0", "198.51.100.9", Now.AddMinutes(-1), Now.AddMinutes(14));

    private IRenderedComponent<ClientAgentConnectPage> RenderConnect(string? code)
    {
        var navigation = context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        navigation.NavigateTo("/account/agent/connect" + (code is null ? "" : "?code=" + code));
        return context.Render<ClientAgentConnectPage>();
    }

    [Fact]
    public void The_approval_page_shows_the_request_of_the_code_and_approves_it_after_confirmation()
    {
        dashboard.ConnectRequest = ConnectRequest();
        var cut = RenderConnect("ABCD-EFGH");
        cut.WaitForAssertion(() => Assert.Equal("build-laptop", cut.Find("[data-testid='agent-approve-device']").TextContent.Trim()));
        Assert.Equal("ABCD-EFGH", cut.Find("[data-testid='agent-approve-user-code']").TextContent.Trim());
        Assert.Contains("198.51.100.9", cut.Find("[data-testid='agent-approve-request']").TextContent, StringComparison.Ordinal);
        HasUiIds(cut, "account.agent.approve", "account.agent.approve.code", "account.agent.approve.request", "account.agent.approve.approve",
            "account.agent.approve.deny", "account.agent.approve.back");

        // Approving asks first.
        cut.Find("[data-testid='agent-approve-approve']").Click();
        Assert.DoesNotContain(dashboard.Calls, c => c.StartsWith("approve-connect", StringComparison.Ordinal));
        cut.WaitForElement("[data-testid='agent-approve-confirm']").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-approve-outcome']")));
        Assert.Equal(["find-connect:ABCD-EFGH", "approve-connect:ABCD-EFGH"], dashboard.Calls);
        Assert.Contains("build-laptop", cut.Find("[data-testid='agent-approve-outcome']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_approval_page_denies_a_request_and_says_when_a_code_is_unknown()
    {
        var cut = RenderConnect(null);
        Assert.Empty(cut.FindAll("[data-testid='agent-approve-request']"));
        cut.Find("#agent-approve-code").Input("WXYZ-2345");
        cut.Find("[data-testid='agent-approve-find']").Click();
        cut.WaitForAssertion(() => Assert.Contains("find-connect:WXYZ-2345", dashboard.Calls));
        Assert.Empty(cut.FindAll("[data-testid='agent-approve-request']"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ci-field-error")));

        dashboard.ConnectRequest = ConnectRequest();
        cut.Find("#agent-approve-code").Input("abcd efgh");
        cut.Find("[data-testid='agent-approve-find']").Click();
        cut.WaitForElement("[data-testid='agent-approve-deny']").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-approve-outcome']")));
        Assert.Contains("deny-connect:ABCD-EFGH", dashboard.Calls);
    }

    [Fact]
    public void The_settings_file_names_the_server_and_only_a_requested_code()
    {
        var plain = System.Text.Json.JsonDocument.Parse(ClientAgentPage.SettingsFile("https://ci.example.org", null)).RootElement;
        Assert.Equal("https://ci.example.org", plain.GetProperty("server").GetString());
        Assert.False(plain.TryGetProperty("enrollmentCode", out _));
        var withCode = System.Text.Json.JsonDocument.Parse(ClientAgentPage.SettingsFile("https://ci.example.org", "ABCD-EFGH-JKMN")).RootElement;
        Assert.Equal("ABCD-EFGH-JKMN", withCode.GetProperty("enrollmentCode").GetString());
    }

    [Fact]
    public void The_downloads_tab_of_the_administration_explains_a_server_without_the_package_service()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true);
        var cut = RenderAdmin("downloads");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-admin-packages']")));
        HasUiIds(cut, "admin.client-agents.downloads", "admin.client-agents.downloads.fetch", "admin.client-agents.downloads.import");
    }

    // ------------------------------------------------------------------------------------------------ personal areas and diagnostics (P2-06, P2-08)

    internal static PersonalAreaMetadata Area(string owner, string name, DateTimeOffset? suspendedAt = null, string? reason = null, DateTimeOffset? deletionDue = null) =>
        new(owner, 2, 3, 1, 1200, 80 * ClientAgentPolicy.MiB, 60 * ClientAgentPolicy.MiB, null, Now.AddHours(-2), [], 5 * ClientAgentPolicy.GiB, suspendedAt, reason,
            deletionDue, 70 * ClientAgentPolicy.MiB, name);

    [Fact]
    public async Task The_areas_tab_suspends_resumes_and_deletes_an_area_after_asking()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true) with
        {
            Areas = [Area("u-alice", "Alice"), Area("u-bob", "Bob", Now.AddDays(-1), PersonalAreaSuspensions.Offboarding)],
        };
        var host = context.Render<ConfirmHost>();
        var cut = RenderAdmin("areas");
        cut.WaitForAssertion(() => Assert.Contains("Alice", cut.Find("[data-testid='agent-admin-areas']").TextContent, StringComparison.Ordinal));
        var table = cut.Find("[data-testid='agent-admin-areas']").TextContent;
        Assert.Contains("Suspended (owner disabled)", table, StringComparison.Ordinal);
        HasUiIds(cut, "admin.client-agents.areas", "admin.client-agents.areas.diagnostics", "admin.client-agents.areas.quota", "admin.client-agents.areas.suspend",
            "admin.client-agents.areas.resume", "admin.client-agents.areas.delete");

        await cut.InvokeAsync(() => cut.Find("[data-testid='agent-area-suspend']").Click());
        host.WaitForAssertion(() => Assert.Contains("Alice", host.Find("dialog").TextContent, StringComparison.Ordinal));
        host.FindAll("dialog button").Single(b => b.TextContent.Trim() == "Suspend").Click();
        cut.WaitForAssertion(() => Assert.Equal(["suspend:u-alice"], dashboard.Calls));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid='agent-area-resume']").Count));

        await cut.InvokeAsync(() => cut.FindAll("[data-testid='agent-area-resume']")[1].Click());
        cut.WaitForAssertion(() => Assert.Contains("resume:u-bob", dashboard.Calls));

        await cut.InvokeAsync(() => cut.FindAll("[data-testid='agent-area-delete']")[0].Click());
        host.WaitForAssertion(() => Assert.Contains("cannot be undone", host.Find("dialog").TextContent, StringComparison.Ordinal));
        host.FindAll("dialog button").Single(b => b.TextContent.Trim() == "Delete").Click();
        cut.WaitForAssertion(() => Assert.Contains("delete-area:u-alice", dashboard.Calls));
        cut.WaitForAssertion(() => Assert.DoesNotContain("Alice", cut.Find("[data-testid='agent-admin-areas']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void An_area_waiting_for_its_deletion_shows_the_date_and_cannot_be_resumed()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true) with
        {
            Areas = [Area("u-gone", "u-gone", Now.AddDays(-2), PersonalAreaSuspensions.Offboarding, new DateTimeOffset(2027, 1, 9, 0, 0, 0, TimeSpan.Zero))],
        };
        var cut = RenderAdmin("areas");
        cut.WaitForAssertion(() => Assert.Contains("Deleted on", cut.Find("[data-testid='agent-admin-areas']").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("[data-testid='agent-area-resume']"));
        Assert.Empty(cut.FindAll("[data-testid='agent-area-suspend']"));
    }

    [Fact]
    public void The_areas_say_where_each_quota_comes_from()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true) with
        {
            Areas =
            [
                Area("u-alice", "Alice") with { QuotaSource = ClientAgentQuotaSources.User },
                Area("u-bob", "Bob") with { QuotaSource = ClientAgentQuotaSources.Group, QuotaGroup = "developers" },
                Area("u-carol", "Carol"),
            ],
        };
        var cut = RenderAdmin("areas");
        cut.WaitForAssertion(() => Assert.Equal(["Own quota of this user", "Quota of the group developers", "Quota of the policy"],
            cut.FindAll("[data-testid='agent-area-quota-source']").Select(e => e.TextContent.Trim())));
    }

    [Fact]
    public void The_quota_dialog_sets_an_own_quota_or_the_policy_again()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true) with { Areas = [Area("u-alice", "Alice")] };
        var cut = RenderAdmin("areas");
        cut.WaitForElement("[data-testid='agent-area-quota']").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-ui-id='admin.client-agents.areas.quota-dialog']")));
        cut.Find("#agent-quota-policy").Change(false);
        cut.WaitForElement("#agent-quota-mb").Input("20480");
        HasUiIds(cut, "admin.client-agents.areas.quota-dialog.use-policy", "admin.client-agents.areas.quota-dialog.quota", "admin.client-agents.areas.quota-dialog.save");
        cut.Find("[data-testid='agent-quota-save']").Click();
        cut.WaitForAssertion(() => Assert.Equal([$"quota:u-alice:{20480 * ClientAgentPolicy.MiB}"], dashboard.Calls));
    }

    [Fact]
    public void The_device_diagnostics_list_the_problems_and_the_sessions()
    {
        var device = Device("alice-pc");
        dashboard.Admin = AdminView(showNotice: false, [device], enabled: true);
        dashboard.DeviceDiagnostics = new ClientAgentDeviceDiagnostics(device, 20, 3, true, true, "1.2.0",
            [new ClientAgentFolderDiagnostics(Guid.NewGuid(), "u-abcdefghij", ClientSourceStates.Active, 4, 120, 4096, Now.AddDays(-20), null, 0)],
            new ClientAgentSessionStats(3, 1, 0, 0, 2048, Now.AddDays(-20), [new ClientAgentErrorCount("quota-exceeded", 1)]),
            [
                new ClientAgentProblem(ClientAgentProblemCodes.DeviceStale, "warning", device.Id),
                new ClientAgentProblem(ClientAgentProblemCodes.AgentOutdated, "warning", device.Id),
            ]);
        var cut = RenderAdmin("devices");
        cut.WaitForElement("[data-testid='agent-device-diagnostics']").Click();
        cut.WaitForAssertion(() => Assert.Contains("not called the server", cut.Find("[data-testid='agent-diagnostics']").TextContent, StringComparison.Ordinal));
        var text = cut.Find("[data-testid='agent-diagnostics']").TextContent;
        Assert.Contains("older than the minimum", text, StringComparison.Ordinal);
        Assert.Contains("quota-exceeded", text, StringComparison.Ordinal);
        Assert.Contains("u-abcdefghij", text, StringComparison.Ordinal);
        HasUiIds(cut, "admin.client-agents.devices.diagnostics", "admin.client-agents.diagnostics", "admin.client-agents.diagnostics.problems",
            "admin.client-agents.diagnostics.device", "admin.client-agents.diagnostics.sessions", "admin.client-agents.diagnostics.folders");
        Assert.Equal([$"device-diagnostics:{device.Id}"], dashboard.Calls);
    }

    [Fact]
    public void The_user_diagnostics_show_the_account_policy_and_quota()
    {
        var area = Area("u-alice", "Alice");
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true) with { Areas = [area] };
        dashboard.UserDiagnostics = new ClientAgentUserDiagnostics("u-alice", "Alice", true, false, false, null, area, 95, [],
            new ClientAgentSessionStats(0, 0, 0, 0, 0, null, []),
            [
                new ClientAgentProblem(ClientAgentProblemCodes.OwnerDisabled, "warning"),
                new ClientAgentProblem(ClientAgentProblemCodes.QuotaNear, "warning"),
            ]);
        var cut = RenderAdmin("areas");
        cut.WaitForElement("[data-testid='agent-area-diagnostics']").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-ui-id='admin.client-agents.diagnostics.account']")));
        var text = cut.Find("[data-testid='agent-diagnostics']").TextContent;
        Assert.Contains("Not allowed by the policy", text, StringComparison.Ordinal);
        Assert.Contains("No groups recorded yet", text, StringComparison.Ordinal);
        Assert.Contains("The owner's account is disabled", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_policy_form_saves_the_notification_thresholds()
    {
        dashboard.Admin = AdminView(showNotice: false, [], enabled: true);
        var cut = RenderAdmin("policy");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-policy-form']")));
        Assert.Equal("14", cut.Find("#agent-policy-stale-days").GetAttribute("value"));
        Assert.Equal("90", cut.Find("#agent-policy-quota-warning").GetAttribute("value"));
        HasUiIds(cut, "admin.client-agents.policy.notifications", "admin.client-agents.policy.stale-device-days", "admin.client-agents.policy.quota-warning");
        cut.Find("#agent-policy-stale-days").Input("30");
        cut.Find("#agent-policy-quota-warning").Input("80");
        cut.WaitForElement("[data-testid='agent-policy-save']").Click();
        cut.WaitForAssertion(() => Assert.NotNull(dashboard.Saved));
        Assert.Equal(30, dashboard.Saved!.StaleDeviceDays);
        Assert.Equal(80, dashboard.Saved.QuotaWarningPercent);
    }

    [Fact]
    public void The_account_page_tells_the_owner_that_the_area_is_suspended()
    {
        dashboard.Account = AccountView(ClientAgentAvailability.Available, [Device("laptop")]) with { AreaSuspended = true };
        var cut = RenderAccount();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-area-suspended']")));
        Assert.Contains("suspended", cut.Find("[data-testid='agent-area-suspended']").TextContent, StringComparison.Ordinal);
        HasUiIds(cut, "account.agent.suspended");
    }
}
