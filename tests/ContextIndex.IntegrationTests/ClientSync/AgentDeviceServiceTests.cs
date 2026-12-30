// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
/// Devices of the client agent: one-time enrollment codes (hashed, single use, short-lived, bound to their owner), enrollment, device tokens
/// (checked against the database on every request), rotation with grace period and reuse detection, revocation (owner, administrator,
/// inactivity, offboarding), the device limit and the policy switch. Audited and counted.
/// </summary>
public sealed class AgentDeviceServiceTests
{
    private static readonly Dictionary<string, string?> Central = new() { ["ContextIndex:DeploymentMode"] = "Central" };

    private sealed class Fixture(TestEnvironment env, ManualTimeProvider clock, AccessScope alice, AccessScope bob) : IAsyncDisposable
    {
        public TestEnvironment Env { get; } = env;
        public ManualTimeProvider Clock { get; } = clock;
        public AccessScope Alice { get; } = alice;
        public AccessScope Bob { get; } = bob;
        public static AccessScope Admin => TestEnvironment.Admin;
        public FeatureUsageCounters Usage => Env.Services.GetRequiredService<FeatureUsageCounters>();

        public async Task<T> RunAsync<T>(Func<AgentDeviceService, Task<T>> action)
        {
            using var scope = Env.Services.CreateScope();
            return await action(ActivatorUtilities.CreateInstance<AgentDeviceService>(scope.ServiceProvider, Clock));
        }

        public Task RunAsync(Func<AgentDeviceService, Task> action) => RunAsync(async s => { await action(s); return 0; });

        public Task SavePolicyAsync(ClientAgentPolicy policy) =>
            Env.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(policy, "admin", null, CancellationToken.None);

        public Task<CreatedEnrollmentCode> CodeAsync(AccessScope caller, string? owner = null, string? purpose = null) =>
            RunAsync(s => s.CreateCodeAsync(caller, owner, purpose, null, CancellationToken.None));

        public Task<AgentEnrollResponse> EnrollAsync(string code, string name = "laptop", string platform = "win-x64") =>
            RunAsync(s => s.EnrollAsync(new AgentEnrollRequest(code, name, platform, "1.0.0") { OsDescription = "Windows 11" }, "10.0.0.5", CancellationToken.None));

        public async Task<AgentEnrollResponse> EnrollNewAsync(AccessScope owner, string name = "laptop") => await EnrollAsync((await CodeAsync(owner)).Code, name);

        public Task<AgentAuthenticationResult> AuthenticateAsync(string token) => RunAsync(s => s.AuthenticateAsync(token, "10.0.0.5", CancellationToken.None));

        /// <summary>Authenticates and runs the handshake in one request scope, like the endpoint.</summary>
        public Task<AgentHelloResponse> HelloAsync(string token, bool autostartInstalled = false, string[]? aiTools = null) => RunAsync(async s =>
        {
            var auth = await s.AuthenticateAsync(token, "10.0.0.5", CancellationToken.None);
            Assert.True(auth.Authentication is not null, auth.FailureReason);
            return await s.HelloAsync(auth.Authentication!, new AgentHelloRequest("1.0.1", "win-x64", "Windows 11", "laptop") { AutostartInstalled = autostartInstalled, AiToolsSetUp = aiTools },
                "10.0.0.5", CancellationToken.None);
        });

        public Task ConfirmAsync(string token, string prefix) => RunAsync(async s =>
        {
            var auth = await s.AuthenticateAsync(token, "10.0.0.5", CancellationToken.None);
            Assert.True(auth.Authentication is not null, auth.FailureReason);
            await s.ConfirmTokenAsync(auth.Authentication!, new AgentTokenConfirmRequest(prefix), CancellationToken.None);
        });

        public Task<AgentDevice> DeviceAsync(Guid id) =>
            Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentDevices.AsNoTracking().SingleAsync(d => d.Id == id));

        public Task<List<AuditEvent>> AuditAsync(string action) =>
            Env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync());

        public long Count(string meter) => Usage.Snapshot().GetValueOrDefault("feature:" + meter);

        public ValueTask DisposeAsync() => Env.DisposeAsync();
    }

    private static async Task<Fixture> CreateAsync(TestDatabase database, bool enabled = true, bool central = true)
    {
        var env = await TestEnvironment.CreateAsync(database: database, settingsOverrides: central ? Central : null);
        var alice = await CreateUserAsync(env, "alice", Roles.Reader);
        var bob = await CreateUserAsync(env, "bob", Roles.Reader);
        // Whole seconds: PostgreSQL stores microseconds.
        var start = new DateTimeOffset(DateTimeOffset.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var fixture = new Fixture(env, new ManualTimeProvider(start), alice, bob);
        fixture.Usage.Enabled = true;
        if (enabled) await fixture.SavePolicyAsync(new ClientAgentPolicy { Enabled = true });
        return fixture;
    }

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
        return new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name.ToUpperInvariant() };
    }

    private static async Task<ClientAgentException> RefusedAsync(Func<Task> action) => await Assert.ThrowsAsync<ClientAgentException>(action);

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_code_enrolls_one_device_once_and_its_token_authenticates(TestDatabase database)
    {
        await using var f = await CreateAsync(database);
        var code = await f.CodeAsync(f.Alice);
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$", code.Code);
        Assert.Equal((AgentEnrollmentPurposes.Interactive, f.Alice.UserId), (code.Purpose, code.OwnerUserId));
        Assert.Equal(f.Clock.GetUtcNow().AddMinutes(15), code.ExpiresAt);

        // Forgiving input: lower case without dashes.
        var enrolled = await f.EnrollAsync(code.Code.Replace("-", "").ToLowerInvariant());
        Assert.StartsWith("cid_", enrolled.Token, StringComparison.Ordinal);
        Assert.Equal("ALICE", enrolled.AccountName);

        // Only the hash and the lookup prefix are stored, never the token or the code.
        var device = await f.DeviceAsync(enrolled.DeviceId);
        Assert.Equal((f.Alice.UserId, "laptop", "win-x64", AgentEnrollmentMethods.Code), (device.OwnerUserId, device.Name, device.Platform, device.EnrolledVia));
        Assert.Equal(DeviceTokens.Prefix(enrolled.Token), device.TokenPrefix);
        Assert.NotEqual(enrolled.Token, device.TokenHash);
        var row = await f.Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentEnrollmentCodes.AsNoTracking().SingleAsync(c => c.Id == code.Id));
        Assert.NotEqual(code.Code, row.CodeHash);
        Assert.Equal(enrolled.DeviceId, row.UsedByDeviceId);

        var auth = await f.AuthenticateAsync(enrolled.Token);
        Assert.Equal((enrolled.DeviceId, f.Alice.UserId, false), (auth.Authentication!.Device.Id, auth.Authentication.Owner.Id, auth.Authentication.PreviousToken));
        Assert.Equal(AgentAuthenticationResult.InvalidToken, (await f.AuthenticateAsync(DeviceTokens.Generate())).FailureCode);
        Assert.Equal(AgentAuthenticationResult.InvalidToken, (await f.AuthenticateAsync("not-a-token")).FailureCode);

        // The code works once.
        var reused = await RefusedAsync(() => f.EnrollAsync(code.Code, "second"));
        Assert.Equal((400, ClientAgentErrorCodes.InvalidCode), (reused.Status, reused.Code));
        Assert.Single(await f.Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentDevices.AsNoTracking().ToListAsync()));

        var created = Assert.Single(await f.AuditAsync("agent.code-created"));
        Assert.Equal((f.Alice.UserId, code.Id.ToString()), (created.ActorId, created.Target));
        Assert.DoesNotContain(code.Code, created.Details ?? "", StringComparison.Ordinal);
        var audit = Assert.Single(await f.AuditAsync("agent.device-enrolled"));
        Assert.Equal((f.Alice.UserId, AuditChannels.Agent, "device:" + enrolled.DeviceId, "laptop"), (audit.ActorId, audit.Channel, audit.Credential, audit.Target));
        var failed = Assert.Single(await f.AuditAsync("agent.enrollment-failed"));
        Assert.Equal((false, "code already used", AuditChannels.Agent), (failed.Success, failed.Details, failed.Channel));
        Assert.All(new[] { "agent.code-created", "agent.device-enrolled", "agent.enrollment-failed" }, a => Assert.NotNull(AuditActions.Find(a)));
        Assert.Equal((1, 1, 1, 1), (f.Count(ClientAgentUsage.CodeCreated), f.Count(ClientAgentUsage.EnrollCode), f.Count(ClientAgentUsage.EnrollFailed),
            f.Count(ClientAgentUsage.PlatformWindows)));
    }

    [Fact]
    public async Task Expired_unknown_malformed_and_withdrawn_codes_are_refused_alike()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var code = await f.CodeAsync(f.Alice);
        f.Clock.Advance(TimeSpan.FromMinutes(16));
        foreach (var input in new[] { code.Code, EnrollmentCodes.Generate(), "nonsense" })
        {
            var refused = await RefusedAsync(() => f.EnrollAsync(input));
            Assert.Equal((400, ClientAgentErrorCodes.InvalidCode), (refused.Status, refused.Code));
        }
        Assert.Equal(["code expired", "malformed code", "unknown code"], (await f.AuditAsync("agent.enrollment-failed")).Select(a => a.Details).Order(StringComparer.Ordinal));

        var withdrawn = await f.CodeAsync(f.Alice);
        await f.RunAsync(s => s.RevokeCodeAsync(f.Alice, withdrawn.Id, CancellationToken.None));
        Assert.Single(await f.AuditAsync("agent.code-revoked"));
        Assert.Equal(ClientAgentErrorCodes.InvalidCode, (await RefusedAsync(() => f.EnrollAsync(withdrawn.Code))).Code);

        // An installer code lives for days and is recorded on the device.
        var installer = await f.CodeAsync(f.Alice, purpose: "installer");
        Assert.Equal(f.Clock.GetUtcNow().AddDays(7), installer.ExpiresAt);
        f.Clock.Advance(TimeSpan.FromDays(6));
        var enrolled = await f.EnrollAsync(installer.Code, "kiosk", "osx-arm64");
        Assert.Equal(AgentEnrollmentMethods.Installer, (await f.DeviceAsync(enrolled.DeviceId)).EnrolledVia);
        Assert.Equal((1, 1), (f.Count(ClientAgentUsage.EnrollInstaller), f.Count(ClientAgentUsage.PlatformMacOs)));
        await Assert.ThrowsAsync<ValidationException>(() => f.CodeAsync(f.Alice, purpose: "forever"));
    }

    [Fact]
    public async Task A_code_is_bound_to_its_owner_and_only_administrators_create_codes_for_others()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        await Assert.ThrowsAsync<AccessDeniedException>(() => f.CodeAsync(f.Bob, f.Alice.UserId));
        var code = await f.CodeAsync(f.Alice);
        // Another user cannot withdraw it: for them it does not exist.
        await Assert.ThrowsAsync<NotFoundException>(() => f.RunAsync(s => s.RevokeCodeAsync(f.Bob, code.Id, CancellationToken.None)));

        // Whoever presents the code, the device belongs to the code's owner.
        var enrolled = await f.EnrollAsync(code.Code);
        Assert.Equal(f.Alice.UserId, (await f.DeviceAsync(enrolled.DeviceId)).OwnerUserId);
        Assert.Empty(await f.RunAsync(s => s.ListDevicesAsync(f.Bob, false, false, null, CancellationToken.None)));
        Assert.Single(await f.RunAsync(s => s.ListDevicesAsync(f.Alice, false, false, null, CancellationToken.None)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => f.RunAsync(s => s.ListDevicesAsync(f.Bob, true, false, null, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => f.RunAsync(s => s.RenameDeviceAsync(f.Bob, enrolled.DeviceId, "mine", CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => f.RunAsync(s => s.RevokeDeviceAsync(f.Bob, enrolled.DeviceId, CancellationToken.None)));

        // The help desk: an administrator creates a code for alice (audited with the owner) and sees every device.
        var helpDesk = await f.CodeAsync(Fixture.Admin, f.Alice.UserId, "installer");
        Assert.Equal(f.Alice.UserId, helpDesk.OwnerUserId);
        Assert.Contains("owner: alice", (await f.AuditAsync("agent.code-created")).Single(a => a.Target == helpDesk.Id.ToString()).Details, StringComparison.Ordinal);
        var all = await f.RunAsync(s => s.ListDevicesAsync(Fixture.Admin, true, false, f.Alice.UserId, CancellationToken.None));
        Assert.Equal("ALICE", Assert.Single(all).OwnerName);
    }

    [Fact]
    public async Task Rename_is_validated_and_audited()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var enrolled = await f.EnrollNewAsync(f.Alice);
        var renamed = await f.RunAsync(s => s.RenameDeviceAsync(f.Alice, enrolled.DeviceId, "  work laptop ", CancellationToken.None));
        Assert.Equal("work laptop", renamed.Name);
        Assert.Equal("device " + enrolled.DeviceId + "; name: laptop → work laptop", Assert.Single(await f.AuditAsync("agent.device-renamed")).Details);
        await Assert.ThrowsAsync<ValidationException>(() => f.RunAsync(s => s.RenameDeviceAsync(f.Alice, enrolled.DeviceId, new string('x', 65), CancellationToken.None)));
        await Assert.ThrowsAsync<ValidationException>(() => f.RunAsync(s => s.RenameDeviceAsync(f.Alice, enrolled.DeviceId, "a\nb", CancellationToken.None)));
        var code = await f.CodeAsync(f.Alice);
        await Assert.ThrowsAsync<ValidationException>(() => f.EnrollAsync(code.Code, " "));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_user_has_at_most_five_devices(TestDatabase database)
    {
        await using var f = await CreateAsync(database);
        var devices = new List<AgentEnrollResponse>();
        for (var i = 0; i < 5; i++) devices.Add(await f.EnrollNewAsync(f.Alice, "device-" + i));
        var code = await f.CodeAsync(f.Alice);
        var refused = await RefusedAsync(() => f.EnrollAsync(code.Code, "sixth"));
        Assert.Equal((409, ClientAgentErrorCodes.Limit), (refused.Status, refused.Code));
        Assert.Contains("5", refused.Message, StringComparison.Ordinal);
        // The refused enrollment did not use the code: after revoking a device it enrolls.
        await f.RunAsync(s => s.RevokeDeviceAsync(f.Alice, devices[0].DeviceId, CancellationToken.None));
        await f.EnrollAsync(code.Code, "sixth");
        // Other users have their own limit.
        await f.EnrollNewAsync(f.Bob);
    }

    [Fact]
    public async Task The_switched_off_policy_and_local_mode_refuse_codes_enrollment_and_device_requests()
    {
        await using (var local = await CreateAsync(TestDatabase.Sqlite, enabled: true, central: false))
        {
            var refused = await RefusedAsync(() => local.CodeAsync(local.Alice));
            Assert.Equal((403, ClientAgentErrorCodes.PolicyDisabled), (refused.Status, refused.Code));
        }

        await using var f = await CreateAsync(TestDatabase.Sqlite, enabled: false);
        Assert.Equal(ClientAgentErrorCodes.PolicyDisabled, (await RefusedAsync(() => f.CodeAsync(f.Alice))).Code);
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = true });
        var enrolled = await f.EnrollNewAsync(f.Alice);
        var code = await f.CodeAsync(f.Alice);
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = false });
        Assert.Equal(ClientAgentErrorCodes.PolicyDisabled, (await RefusedAsync(() => f.EnrollAsync(code.Code))).Code);
        Assert.Equal("policy off", Assert.Single(await f.AuditAsync("agent.enrollment-failed")).Details);
        var device = await RefusedAsync(() => f.RunAsync(async s =>
            await s.EnsureAllowedAsync((await s.AuthenticateAsync(enrolled.Token, null, CancellationToken.None)).Authentication!, CancellationToken.None)));
        Assert.Equal((403, ClientAgentErrorCodes.PolicyDisabled), (device.Status, device.Code));

        // A user the policy does not allow cannot create codes, enroll or use a device.
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = true, AllowedUsers = ["bob"] });
        Assert.Equal(ClientAgentErrorCodes.NotAllowed, (await RefusedAsync(() => f.CodeAsync(f.Alice))).Code);
        Assert.Equal(ClientAgentErrorCodes.NotAllowed, (await RefusedAsync(() => f.EnrollAsync(code.Code))).Code);
        Assert.Equal(ClientAgentErrorCodes.NotAllowed, (await RefusedAsync(() => f.RunAsync(async s =>
            await s.EnsureAllowedAsync((await s.AuthenticateAsync(enrolled.Token, null, CancellationToken.None)).Authentication!, CancellationToken.None)))).Code);
        await f.EnrollNewAsync(f.Bob);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_handshake_that_reports_the_background_start_counts_it_once_per_report(TestDatabase database)
    {
        await using var f = await CreateAsync(database);
        var enrolled = await f.EnrollNewAsync(f.Alice);
        await f.HelloAsync(enrolled.Token);
        Assert.Equal(0, f.Count(ClientAgentUsage.AutostartInstalled));
        // The agent reports its background start in one handshake (it remembers that it did); the server counts that report.
        await f.HelloAsync(enrolled.Token, autostartInstalled: true);
        await f.HelloAsync(enrolled.Token);
        Assert.Equal(1, f.Count(ClientAgentUsage.AutostartInstalled));
        // The AI tools the agent reports as set up: each known one once per handshake, unknown names are ignored.
        await f.HelloAsync(enrolled.Token, aiTools: ["claude", "claude", "cursor", "emacs"]);
        Assert.Equal((1, 0, 1), (f.Count(ClientAgentUsage.AiToolClaude), f.Count(ClientAgentUsage.AiToolVsCode), f.Count(ClientAgentUsage.AiToolCursor)));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_due_token_is_rotated_confirmed_and_the_superseded_token_revokes_the_device_when_reused(TestDatabase database)
    {
        await using var f = await CreateAsync(database);
        var enrolled = await f.EnrollNewAsync(f.Alice);
        Assert.Null((await f.HelloAsync(enrolled.Token)).RotateToken);

        f.Clock.Advance(TimeSpan.FromDays(7));
        var hello = await f.HelloAsync(enrolled.Token);
        var rotated = hello.RotateToken!;
        Assert.NotEqual(enrolled.Token, rotated.Token);
        Assert.Equal(f.Clock.GetUtcNow() + AgentDeviceService.RotationGrace, rotated.PreviousValidUntil);
        Assert.Equal(enrolled.DeviceId, hello.DeviceId);
        Assert.Equal("1.0.1", (await f.DeviceAsync(enrolled.DeviceId)).AgentVersion);

        // The new token of that answer never arrived: the agent comes back with the previous one and gets another new token (same grace end).
        f.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True((await f.AuthenticateAsync(enrolled.Token)).Authentication!.PreviousToken);
        var again = (await f.HelloAsync(enrolled.Token)).RotateToken!;
        Assert.Equal(rotated.PreviousValidUntil, again.PreviousValidUntil);
        Assert.Equal(AgentAuthenticationResult.InvalidToken, (await f.AuthenticateAsync(rotated.Token)).FailureCode);

        // Confirming needs the current token and its prefix.
        var wrong = await RefusedAsync(() => f.ConfirmAsync(enrolled.Token, DeviceTokens.Prefix(again.Token)));
        Assert.Equal((409, ClientAgentErrorCodes.TokenNotCurrent), (wrong.Status, wrong.Code));
        Assert.Equal(ClientAgentErrorCodes.TokenNotCurrent, (await RefusedAsync(() => f.ConfirmAsync(again.Token, "cid_xxxxxxxx"))).Code);
        await f.ConfirmAsync(again.Token, DeviceTokens.Prefix(again.Token));
        await f.ConfirmAsync(again.Token, DeviceTokens.Prefix(again.Token));
        Assert.Single(await f.AuditAsync("agent.token-rotated"));
        Assert.NotNull((await f.AuthenticateAsync(again.Token)).Authentication);

        // The previous token after the confirmation: a stolen copy; the device is revoked for everyone.
        var reuse = await f.AuthenticateAsync(enrolled.Token);
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, reuse.FailureCode);
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(again.Token)).FailureCode);
        var detected = Assert.Single(await f.AuditAsync("agent.token-reuse-detected"));
        Assert.Equal((false, AuditChannels.Agent, "device:" + enrolled.DeviceId), (detected.Success, detected.Channel, detected.Credential));
        Assert.Equal("superseded device token reused", (await f.DeviceAsync(enrolled.DeviceId)).RevokedReason);
        Assert.Equal(1, f.Count(ClientAgentUsage.RevokedTokenReuse));
    }

    [Fact]
    public async Task An_unconfirmed_rotation_keeps_the_previous_token_for_its_grace_period_only()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var enrolled = await f.EnrollNewAsync(f.Alice);
        f.Clock.Advance(TimeSpan.FromDays(8));
        var rotated = (await f.HelloAsync(enrolled.Token)).RotateToken!;
        f.Clock.Advance(TimeSpan.FromHours(23));
        Assert.NotNull((await f.AuthenticateAsync(enrolled.Token)).Authentication);
        f.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(enrolled.Token)).FailureCode);
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(rotated.Token)).FailureCode);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_revoked_device_is_refused_with_its_next_request(TestDatabase database)
    {
        await using var f = await CreateAsync(database);
        var own = await f.EnrollNewAsync(f.Alice, "own");
        var other = await f.EnrollNewAsync(f.Alice, "other");
        var loggedOut = await f.EnrollNewAsync(f.Alice, "logout");
        Assert.NotNull((await f.AuthenticateAsync(own.Token)).Authentication);

        await f.RunAsync(s => s.RevokeDeviceAsync(f.Alice, own.DeviceId, CancellationToken.None));
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(own.Token)).FailureCode);
        await f.RunAsync(s => s.RevokeDeviceAsync(Fixture.Admin, other.DeviceId, CancellationToken.None));
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(other.Token)).FailureCode);
        await f.RunAsync(async s => await s.LogoutAsync((await s.AuthenticateAsync(loggedOut.Token, null, CancellationToken.None)).Authentication!, CancellationToken.None));
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(loggedOut.Token)).FailureCode);
        // Revoking again changes nothing.
        await f.RunAsync(s => s.RevokeDeviceAsync(f.Alice, own.DeviceId, CancellationToken.None));

        var audit = await f.AuditAsync("agent.device-revoked");
        Assert.Equal(3, audit.Count);
        Assert.Contains(audit, a => a.Details!.EndsWith("revoked by its owner", StringComparison.Ordinal) && a.ActorId == f.Alice.UserId);
        Assert.Contains(audit, a => a.Details!.EndsWith("revoked by an administrator", StringComparison.Ordinal));
        Assert.Contains(audit, a => a.Details!.EndsWith("signed out by the agent", StringComparison.Ordinal) && a.Channel == AuditChannels.Agent
                                    && a.Credential == "device:" + loggedOut.DeviceId);
        Assert.Equal((2, 1), (f.Count(ClientAgentUsage.RevokedSelf), f.Count(ClientAgentUsage.RevokedAdmin)));
        Assert.Empty(await f.RunAsync(s => s.ListDevicesAsync(f.Alice, false, false, null, CancellationToken.None)));
        Assert.Equal(3, (await f.RunAsync(s => s.ListDevicesAsync(f.Alice, false, true, null, CancellationToken.None))).Count(d => d.RevokedAt is not null));
    }

    [Fact]
    public async Task A_device_not_seen_for_the_inactivity_period_is_revoked()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        // No rotation in between (this test is about inactivity only).
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = true, TokenRotationDays = 90 });
        var used = await f.EnrollNewAsync(f.Alice, "used");
        var idle = await f.EnrollNewAsync(f.Alice, "idle");
        var swept = await f.EnrollNewAsync(f.Bob, "swept");
        f.Clock.Advance(TimeSpan.FromDays(60));
        await f.HelloAsync(used.Token);
        f.Clock.Advance(TimeSpan.FromDays(31));
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(idle.Token)).FailureCode);
        Assert.Equal(1, await f.RunAsync(s => s.RevokeInactiveAsync(CancellationToken.None)));
        Assert.Equal("inactive", (await f.DeviceAsync(swept.DeviceId)).RevokedReason);
        Assert.NotNull((await f.AuthenticateAsync(used.Token)).Authentication);
        Assert.All((await f.AuditAsync("agent.device-revoked")), a => Assert.Equal(AuditChannels.System, a.Channel));
    }

    [Fact]
    public async Task A_disabled_owner_s_devices_are_refused_at_once_and_a_deleted_owner_s_devices_are_revoked()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var enrolled = await f.EnrollNewAsync(f.Alice);
        var code = await f.CodeAsync(f.Alice);
        await SetEnabledAsync(f.Env, f.Alice.UserId!, false);
        Assert.Equal(AgentAuthenticationResult.OwnerDisabled, (await f.AuthenticateAsync(enrolled.Token)).FailureCode);
        Assert.Equal(ClientAgentErrorCodes.InvalidCode, (await RefusedAsync(() => f.EnrollAsync(code.Code))).Code);
        Assert.Null((await f.DeviceAsync(enrolled.DeviceId)).RevokedAt);
        await SetEnabledAsync(f.Env, f.Alice.UserId!, true);
        Assert.NotNull((await f.AuthenticateAsync(enrolled.Token)).Authentication);

        var unused = await f.CodeAsync(f.Alice);
        await f.Env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<UserService>().DeleteAsync(TestEnvironment.Admin, f.Alice.UserId!, CancellationToken.None);
            return 0;
        });
        var device = await f.DeviceAsync(enrolled.DeviceId);
        Assert.Equal("owner deleted", device.RevokedReason);
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(enrolled.Token)).FailureCode);
        Assert.Equal(1, f.Count(ClientAgentUsage.RevokedOffboarding));
        var deleted = Assert.Single(await f.AuditAsync("user.deleted"));
        Assert.Contains("1 client agent device(s) revoked", deleted.Details, StringComparison.Ordinal);
        var row = await f.Env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().AgentEnrollmentCodes.AsNoTracking().SingleAsync(c => c.Id == unused.Id));
        Assert.True(row.ExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(5));
    }

    private static Task SetEnabledAsync(TestEnvironment env, string userId, bool enabled) => env.WithScopeAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(userId))!;
        user.IsEnabled = enabled;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        return 0;
    });

    [Fact]
    public async Task The_handshake_refuses_an_agent_older_than_the_minimum_and_answers_with_rules_limits_quota_and_sources()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var enrolled = await f.EnrollNewAsync(f.Alice);
        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = true, MinimumAgentVersion = "1.2.0", QuotaBytesPerUser = 2 * ClientAgentPolicy.GiB, MaxSourcesPerUser = 3 });
        var old = await RefusedAsync(() => f.HelloAsync(enrolled.Token));
        Assert.Equal((403, ClientAgentErrorCodes.AgentTooOld), (old.Status, old.Code));
        Assert.Contains("1.2.0", old.Message, StringComparison.Ordinal);

        await f.SavePolicyAsync(new ClientAgentPolicy { Enabled = true, QuotaBytesPerUser = 2 * ClientAgentPolicy.GiB, MaxSourcesPerUser = 3, SecretScan = "warn" });
        var hello = await f.HelloAsync(enrolled.Token);
        Assert.Equal(("ALICE", 3, 2 * ClientAgentPolicy.GiB, 0L), (hello.AccountName, hello.Limits.MaxSourcesPerUser, hello.Quota.LimitBytes, hello.Quota.UsedBytes));
        Assert.Equal("warn", hello.Rules.SecretScan);
        Assert.NotNull(hello.Rules.Selection);
        Assert.Empty(hello.Sources);
    }

    [Fact]
    public async Task The_cloud_report_carries_only_the_four_approved_fields_and_reflects_online_status()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var enrolled = await f.EnrollNewAsync(f.Alice, "Alice's laptop");
        var report = Assert.Single(await f.RunAsync(s => s.ListForCloudReportAsync(CancellationToken.None)));
        Assert.Equal(enrolled.DeviceId, report.Id);
        Assert.Equal("Alice's laptop", report.Name);
        Assert.Equal("Windows 11", report.OperatingSystem);
        Assert.True(report.Online);
        Assert.False(report.Revoked);

        f.Clock.Advance(AgentDeviceService.OnlineReportWindow + TimeSpan.FromMinutes(1));
        var stale = Assert.Single(await f.RunAsync(s => s.ListForCloudReportAsync(CancellationToken.None)));
        Assert.False(stale.Online);
    }

    [Fact]
    public async Task A_cloud_queued_rename_and_revoke_apply_with_the_cloud_as_actor_and_are_audited_and_counted()
    {
        await using var f = await CreateAsync(TestDatabase.Sqlite);
        var enrolled = await f.EnrollNewAsync(f.Alice, "old name");
        await f.RunAsync(s => s.CloudRenameDeviceAsync(enrolled.DeviceId, "new name", CancellationToken.None));
        Assert.Equal("new name", (await f.DeviceAsync(enrolled.DeviceId)).Name);
        var renamed = Assert.Single(await f.AuditAsync("agent.device-renamed"));
        Assert.Equal("ContextIndex Cloud", renamed.Actor);
        Assert.Null(renamed.ActorId);
        Assert.Equal(1, f.Count(ClientAgentUsage.RenamedCloud));

        await f.RunAsync(s => s.CloudRevokeDeviceAsync(enrolled.DeviceId, CancellationToken.None));
        var device = await f.DeviceAsync(enrolled.DeviceId);
        Assert.NotNull(device.RevokedAt);
        Assert.Equal("revoked from the ContextIndex Cloud dashboard", device.RevokedReason);
        var revoked = Assert.Single(await f.AuditAsync("agent.device-revoked"));
        Assert.Equal("ContextIndex Cloud", revoked.Actor);
        Assert.Equal(1, f.Count(ClientAgentUsage.RevokedCloud));
        Assert.Equal(ClientAgentErrorCodes.DeviceRevoked, (await f.AuthenticateAsync(enrolled.Token)).FailureCode);
    }
}
