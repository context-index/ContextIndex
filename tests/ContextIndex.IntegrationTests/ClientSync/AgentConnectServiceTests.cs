// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The browser connect of the client agent (P2-04): the agent starts a request, a signed-in user approves or denies it by its user code, and the
/// agent's next poll receives the device token once. Expiry, single use, slow-down, the device limit, the policy switch, audit and meters.
/// </summary>
public sealed class AgentConnectServiceTests
{
    private const string Page = "https://contextindex.example.org/account/agent/connect";
    private static readonly Dictionary<string, string?> Central = new() { ["ContextIndex:DeploymentMode"] = "Central" };

    private sealed class Fixture(TestEnvironment env, ManualTimeProvider clock, AccessScope alice, AccessScope bob) : IAsyncDisposable
    {
        public TestEnvironment Env { get; } = env;
        public ManualTimeProvider Clock { get; } = clock;
        public AccessScope Alice { get; } = alice;
        public AccessScope Bob { get; } = bob;
        public FeatureUsageCounters Usage => Env.Services.GetRequiredService<FeatureUsageCounters>();

        public async Task<T> RunAsync<T>(Func<AgentConnectService, Task<T>> action)
        {
            using var scope = Env.Services.CreateScope();
            var devices = ActivatorUtilities.CreateInstance<AgentDeviceService>(scope.ServiceProvider, Clock);
            return await action(ActivatorUtilities.CreateInstance<AgentConnectService>(scope.ServiceProvider, Clock, devices));
        }

        public Task<AgentConnectStartResponse> StartAsync(string name = "laptop") =>
            RunAsync(s => s.StartAsync(new AgentConnectStartRequest(name, "linux-x64", "1.0.0") { OsDescription = "Ubuntu 24.04" }, "10.0.0.7", Page,
                CancellationToken.None));

        public Task<AgentConnectPollResponse> PollAsync(string deviceCode) =>
            RunAsync(s => s.PollAsync(new AgentConnectPollRequest(deviceCode), "10.0.0.7", CancellationToken.None));

        public Task<AgentConnectRequestInfo> ApproveAsync(AccessScope caller, string userCode) =>
            RunAsync(s => s.ApproveAsync(caller, userCode, null, CancellationToken.None));

        public Task<AgentConnectRequestInfo> DenyAsync(AccessScope caller, string userCode) => RunAsync(s => s.DenyAsync(caller, userCode, CancellationToken.None));

        public Task<AgentConnectRequestInfo?> FindAsync(AccessScope caller, string userCode) => RunAsync(s => s.FindPendingAsync(caller, userCode, CancellationToken.None));

        public Task SavePolicyAsync(ClientAgentPolicy policy) =>
            Env.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(policy, "admin", null, CancellationToken.None);

        public Task<List<AuditEvent>> AuditAsync(string action) =>
            Env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync());

        public Task<List<AgentConnectRequest>> RequestsAsync() =>
            Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentConnectRequests.AsNoTracking().ToListAsync());

        public Task<List<AgentDevice>> DevicesAsync() => Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentDevices.AsNoTracking().ToListAsync());

        public long Count(string meter) => Usage.Snapshot().GetValueOrDefault("feature:" + meter);

        public ValueTask DisposeAsync() => Env.DisposeAsync();
    }

    private static async Task<Fixture> CreateAsync(TestDatabase database, bool central = true)
    {
        var env = await TestEnvironment.CreateAsync(database: database, settingsOverrides: central ? Central : null);
        var alice = await CreateUserAsync(env, "alice");
        var bob = await CreateUserAsync(env, "bob");
        var start = new DateTimeOffset(DateTimeOffset.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var fixture = new Fixture(env, new ManualTimeProvider(start), alice, bob);
        fixture.Usage.Enabled = true;
        await fixture.SavePolicyAsync(new ClientAgentPolicy { Enabled = true });
        return fixture;
    }

    private static async Task<AccessScope> CreateUserAsync(TestEnvironment env, string name)
    {
        var id = await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name, DisplayName = name.ToUpperInvariant() };
            Assert.True((await users.CreateAsync(user, "Agent-password-1")).Succeeded);
            await users.AddToRoleAsync(user, Roles.Reader);
            return user.Id;
        });
        return new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name.ToUpperInvariant() };
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task An_approved_request_delivers_the_device_token_once_to_the_polling_agent(TestDatabase database)
    {
        await using var f = await CreateAsync(database);
        var started = await f.StartAsync();
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}$", started.UserCode);
        Assert.Equal((Page, Page + "?code=" + started.UserCode), (started.VerificationUri, started.VerificationUriComplete));
        Assert.Equal((f.Clock.GetUtcNow().AddMinutes(15), AgentConnectService.DefaultIntervalSeconds), (started.ExpiresAt, started.IntervalSeconds));

        // Only hashes are stored: neither the user code nor the polling secret.
        var row = Assert.Single(await f.RequestsAsync());
        Assert.NotEqual(started.UserCode, row.UserCodeHash);
        Assert.NotEqual(started.DeviceCode, row.DeviceCodeHash);
        Assert.Equal(("laptop", "linux-x64", "Ubuntu 24.04", "10.0.0.7"), (row.DeviceName, row.Platform, row.OsDescription, row.RequestIp));

        Assert.Equal(AgentConnectStatuses.Pending, (await f.PollAsync(started.DeviceCode)).Status);

        // The page finds the request by its code (forgiving input) and shows what the agent reported.
        var found = await f.FindAsync(f.Alice, started.UserCode.Replace("-", "").ToLowerInvariant());
        Assert.Equal((started.UserCode, "laptop", "1.0.0"), (found!.UserCode, found.DeviceName, found.AgentVersion));
        await f.ApproveAsync(f.Alice, started.UserCode);
        Assert.Null(await f.FindAsync(f.Alice, started.UserCode));

        f.Clock.Advance(TimeSpan.FromSeconds(5));
        var approved = await f.PollAsync(started.DeviceCode);
        Assert.Equal(AgentConnectStatuses.Approved, approved.Status);
        Assert.StartsWith("cid_", approved.Enrollment!.Token, StringComparison.Ordinal);
        Assert.Equal("ALICE", approved.Enrollment.AccountName);
        var device = Assert.Single(await f.DevicesAsync());
        Assert.Equal((approved.Enrollment.DeviceId, f.Alice.UserId, AgentEnrollmentMethods.Browser), (device.Id, device.OwnerUserId, device.EnrolledVia));
        row = Assert.Single(await f.RequestsAsync());
        Assert.Equal((AgentConnectRequestStates.Completed, f.Alice.UserId, (Guid?)device.Id), (row.State, row.DecidedByUserId, row.DeviceId));

        // Single use: the next poll gets no second token.
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        var again = await f.PollAsync(started.DeviceCode);
        Assert.Equal(AgentConnectStatuses.Expired, again.Status);
        Assert.Null(again.Enrollment);
        Assert.Single(await f.DevicesAsync());

        var audit = Assert.Single(await f.AuditAsync("agent.connect-approved"));
        Assert.Equal((f.Alice.UserId, "laptop"), (audit.ActorId, audit.Target));
        Assert.DoesNotContain(started.UserCode, audit.Details ?? "", StringComparison.Ordinal);
        var enrolled = Assert.Single(await f.AuditAsync("agent.device-enrolled"));
        Assert.Contains("browser", enrolled.Details ?? "", StringComparison.Ordinal);
        Assert.All(new[] { "agent.connect-approved", "agent.connect-denied" }, a => Assert.NotNull(AuditActions.Find(a)));
        Assert.Equal((1, 1), (f.Count(ClientAgentUsage.ConnectApproved), f.Count(ClientAgentUsage.EnrollBrowser)));
    }

    [Fact]
    public async Task A_denied_request_stops_the_agent_and_cannot_be_approved_afterwards()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var started = await f.StartAsync();
        await f.DenyAsync(f.Bob, started.UserCode);
        Assert.Equal(AgentConnectStatuses.Denied, (await f.PollAsync(started.DeviceCode)).Status);
        await Assert.ThrowsAsync<NotFoundException>(() => f.ApproveAsync(f.Alice, started.UserCode));
        await Assert.ThrowsAsync<NotFoundException>(() => f.DenyAsync(f.Alice, started.UserCode));
        Assert.Empty(await f.DevicesAsync());
        var audit = Assert.Single(await f.AuditAsync("agent.connect-denied"));
        Assert.Equal(f.Bob.UserId, audit.ActorId);
        Assert.Equal(1, f.Count(ClientAgentUsage.ConnectDenied));
    }

    [Fact]
    public async Task An_expired_request_is_neither_found_nor_approved_and_the_agent_hears_expired()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var started = await f.StartAsync();
        f.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Null(await f.FindAsync(f.Alice, started.UserCode));
        await Assert.ThrowsAsync<NotFoundException>(() => f.ApproveAsync(f.Alice, started.UserCode));
        Assert.Equal(AgentConnectStatuses.Expired, (await f.PollAsync(started.DeviceCode)).Status);

        // Unknown and malformed codes look the same as expired ones.
        Assert.Null(await f.FindAsync(f.Alice, "ABCD-EFGH"));
        Assert.Null(await f.FindAsync(f.Alice, "not a code"));
        var unknown = await Assert.ThrowsAsync<ClientAgentException>(() => f.PollAsync("unknown-device-code"));
        Assert.Equal((400, ClientAgentErrorCodes.InvalidCode), (unknown.Status, unknown.Code));

        // Cleanup removes requests a day after they expired.
        f.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(1, await f.RunAsync(s => s.CleanupAsync(CancellationToken.None)));
        Assert.Empty(await f.RequestsAsync());
    }

    [Fact]
    public async Task Polling_faster_than_the_interval_answers_slow_down_and_grows_the_interval()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var started = await f.StartAsync();
        Assert.Equal(AgentConnectStatuses.Pending, (await f.PollAsync(started.DeviceCode)).Status);
        var early = await f.PollAsync(started.DeviceCode);
        Assert.Equal((AgentConnectStatuses.SlowDown, 10), (early.Status, early.IntervalSeconds));
        f.Clock.Advance(TimeSpan.FromSeconds(10));
        var waited = await f.PollAsync(started.DeviceCode);
        Assert.Equal((AgentConnectStatuses.Pending, 10), (waited.Status, waited.IntervalSeconds));
        for (var i = 0; i < 20; i++) await f.PollAsync(started.DeviceCode);
        Assert.Equal(AgentConnectService.MaxIntervalSeconds, (await f.PollAsync(started.DeviceCode)).IntervalSeconds);
    }

    [Fact]
    public async Task Approval_respects_the_device_limit_the_policy_switch_and_sign_in()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = true, MaxDevicesPerUser = 1 });
        var first = await f.StartAsync();
        await f.ApproveAsync(f.Alice, first.UserCode);
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(AgentConnectStatuses.Approved, (await f.PollAsync(first.DeviceCode)).Status);

        var second = await f.StartAsync("desktop");
        var limit = await Assert.ThrowsAsync<ClientAgentException>(() => f.ApproveAsync(f.Alice, second.UserCode));
        Assert.Equal((409, ClientAgentErrorCodes.Limit), (limit.Status, limit.Code));

        // Another user may approve it for themselves: the device belongs to whoever approves.
        await f.ApproveAsync(f.Bob, second.UserCode);
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        var bobs = await f.PollAsync(second.DeviceCode);
        Assert.Equal("BOB", bobs.Enrollment!.AccountName);

        await Assert.ThrowsAsync<AccessDeniedException>(() => f.ApproveAsync(new AccessScope(), second.UserCode));

        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = false });
        var off = await Assert.ThrowsAsync<ClientAgentException>(() => f.StartAsync());
        Assert.Equal((403, ClientAgentErrorCodes.PolicyDisabled), (off.Status, off.Code));
    }

    [Fact]
    public async Task A_request_approved_while_the_policy_is_switched_off_before_delivery_gives_no_token()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var started = await f.StartAsync();
        await f.ApproveAsync(f.Alice, started.UserCode);
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = false });
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        var refused = await Assert.ThrowsAsync<ClientAgentException>(() => f.PollAsync(started.DeviceCode));
        Assert.Equal(403, refused.Status);
        Assert.Empty(await f.DevicesAsync());
        Assert.Single(await f.AuditAsync("agent.enrollment-failed"));
        Assert.Equal(AgentConnectStatuses.Expired, (await f.PollAsync(started.DeviceCode)).Status);
    }

    [Fact]
    public void User_codes_are_well_formed_and_input_is_forgiving()
    {
        var code = ConnectUserCodes.Generate();
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}$", code);
        Assert.Equal(code.Replace("-", ""), ConnectUserCodes.Normalize(" " + code.ToLowerInvariant() + " "));
        Assert.Equal("10000000", ConnectUserCodes.Normalize("lOOO-oooo"));
        Assert.Null(ConnectUserCodes.Normalize("ABCD-EFGH-J"));
        Assert.Null(ConnectUserCodes.Normalize("ABC"));
        Assert.Null(ConnectUserCodes.Normalize("ABCD-EFG!"));
        Assert.NotEqual(ConnectUserCodes.Hash("ABCDEFGH"), EnrollmentCodes.Hash("ABCDEFGH"));
        Assert.NotEqual(ConnectUserCodes.NewDeviceCode(), ConnectUserCodes.NewDeviceCode());
    }
}
