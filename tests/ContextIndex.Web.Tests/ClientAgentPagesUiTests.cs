// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
    public void While_the_feature_is_off_the_administrator_sees_the_notice_and_can_dismiss_it()
    {
        dashboard.Admin = AdminView(showNotice: true, []);
        var cut = RenderAdmin();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='agent-admin-notice']")));
        var notice = cut.Find("[data-testid='agent-admin-notice']");
        Assert.Contains("stays off until you switch it on", notice.TextContent, StringComparison.Ordinal);
        Assert.Equal("/admin/client-agents?tab=policy", cut.Find("[data-testid='agent-notice-policy']").GetAttribute("href"));
        HasUiIds(cut, "admin.client-agents", "admin.client-agents.notice", "admin.client-agents.notice.policy", "admin.client-agents.notice.dismiss",
            "admin.client-agents.overview", "admin.client-agents.areas");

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
        HasUiIds(cut, "admin.client-agents.policy", "admin.client-agents.policy.enabled", "admin.client-agents.policy.allowed-roles", "admin.client-agents.policy.quota",
            "admin.client-agents.policy.max-devices", "admin.client-agents.policy.secret-scan", "admin.client-agents.policy.code-lifetime",
            "admin.client-agents.policy.personal-indexing.cpu");
        Assert.Empty(cut.FindAll("[data-testid='agent-policy-save']"));

        cut.Find("#agent-policy-enabled").Change(true);
        cut.Find("#agent-policy-groups").Input("developers\nqa");
        // Only a changed form shows the save bar (save, discard, the number of field errors).
        cut.WaitForElement("[data-testid='agent-policy-save']");
        HasUiIds(cut, "admin.client-agents.policy.save-bar", "admin.client-agents.policy.save", "admin.client-agents.policy.discard");
        cut.Find("[data-testid='agent-policy-save']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(dashboard.Saved));
        Assert.True(dashboard.Saved!.Enabled);
        Assert.Equal(["developers", "qa"], dashboard.Saved.AllowedGroups);
        Assert.Equal(5 * ClientAgentPolicy.GiB, dashboard.Saved.QuotaBytesPerUser);
        // Saving switched the feature on: the notice is gone.
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='agent-admin-notice']")));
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
}
