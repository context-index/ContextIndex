// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The user codes of the browser connect: 8 Crockford base32 characters shown as <c>XXXX-XXXX</c> (40 random bits; a code lives for minutes,
/// and only signed-in users can try codes, under the API rate limit). Input is forgiving like <see cref="EnrollmentCodes"/>.
/// </summary>
public static class ConnectUserCodes
{
    public const int Length = 8;

    public static string Generate()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++) chars[i] = EnrollmentCodes.Alphabet[RandomNumberGenerator.GetInt32(EnrollmentCodes.Alphabet.Length)];
        return Display(new string(chars));
    }

    /// <summary>The 8 code characters of <paramref name="input"/> in upper case, or null when it is not a well-formed user code.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 30) return null;
        var normalized = new StringBuilder(Length);
        foreach (var raw in input)
        {
            if (raw is '-' or ' ' or '\t') continue;
            var c = char.ToUpperInvariant(raw) switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                var other => other,
            };
            if (EnrollmentCodes.Alphabet.IndexOf(c) < 0 || normalized.Length == Length) return null;
            normalized.Append(c);
        }
        return normalized.Length == Length ? normalized.ToString() : null;
    }

    public static string Display(string normalized) => $"{normalized[..4]}-{normalized[4..]}";

    /// <summary>The stored hash (SHA-256 of the normalized code with a purpose prefix, so it never equals an enrollment code's hash).</summary>
    public static string Hash(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("connect-user:" + normalized)));

    /// <summary>A new polling secret of the agent (32 random bytes, Base64url).</summary>
    public static string NewDeviceCode() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string HashDeviceCode(string deviceCode) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("connect-device:" + deviceCode)));
}

/// <summary>A pending browser connect request as the approval page shows it (what the agent reported; never a secret).</summary>
public sealed record AgentConnectRequestInfo(Guid Id, string UserCode, string DeviceName, string Platform, string? OsDescription, string? AgentVersion,
    string? RequestIp, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>
/// The browser connect of the client agent (plan ticket P2-04, the device-authorization equivalent): the agent starts a request and shows its
/// user code; the person at the computer opens <c>/account/agent/connect</c>, signed in as usual (with single sign-on, passkeys or two-step
/// verification), compares the code and approves; the agent's next poll receives the device token, once. Requests expire after the policy's
/// code lifetime, polling faster than the interval answers <c>slow-down</c> and grows the interval, and every decision is audited
/// (<c>agent.connect-approved</c>, <c>agent.connect-denied</c>; the delivery writes <c>agent.device-enrolled</c> with <c>via: browser</c>).
/// </summary>
public sealed class AgentConnectService(
    IClientSyncDb db,
    ClientAgentPolicyService policies,
    ClientAgentDeployment deployment,
    IAgentUserDirectory users,
    AgentDeviceService devices,
    IAuditLog audit,
    TimeProvider time,
    FeatureUsageCounters? usage = null)
{
    /// <summary>The seconds an agent waits between two polls at first.</summary>
    public const int DefaultIntervalSeconds = 5;

    /// <summary>The interval grows by this much after a poll that came too early.</summary>
    public const int SlowDownSeconds = 5;

    public const int MaxIntervalSeconds = 60;

    /// <summary>Finished requests are deleted this long after they expired.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    /// <summary>
    /// Starts a request (anonymous; the endpoint is rate limited per address). Refused when the client agent is not offered or switched off.
    /// <paramref name="verificationUri"/>: the absolute address of the approval page.
    /// </summary>
    public async Task<AgentConnectStartResponse> StartAsync(AgentConnectStartRequest request, string? ipAddress, string verificationUri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = await policies.GetAsync(cancellationToken);
        ClientAgentAccess.EnsureAvailable(deployment, policy);
        var name = AgentDeviceService.DeviceName(request.DeviceName, "deviceName");
        var platform = Field(request.Platform, "platform", ClientSyncLimits.PlatformLength);
        var version = Field(request.AgentVersion, "agentVersion", ClientSyncLimits.AgentVersionLength);
        var now = time.GetUtcNow();
        var userCode = ConnectUserCodes.Generate();
        var deviceCode = ConnectUserCodes.NewDeviceCode();
        var row = new AgentConnectRequest
        {
            DeviceCodeHash = ConnectUserCodes.HashDeviceCode(deviceCode), UserCodeHash = ConnectUserCodes.Hash(ConnectUserCodes.Normalize(userCode)!),
            DeviceName = name, Platform = platform, AgentVersion = version, OsDescription = Optional(request.OsDescription, ClientSyncLimits.OsDescriptionLength),
            RequestIp = Optional(ipAddress, ClientSyncLimits.IpAddressLength), CreatedAt = now, ExpiresAt = now.AddMinutes(policy.EnrollmentCodeMinutes),
            IntervalSeconds = DefaultIntervalSeconds,
        };
        db.AgentConnectRequests.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        var complete = verificationUri + "?code=" + Uri.EscapeDataString(userCode);
        return new AgentConnectStartResponse(deviceCode, userCode, verificationUri, complete, row.ExpiresAt, row.IntervalSeconds);
    }

    /// <summary>
    /// The agent asks for the outcome. Pending, slow-down, denied and expired answers carry no token; the first poll after the approval creates
    /// the device and returns its token, and the request is used up (single use, also when two polls race).
    /// </summary>
    public async Task<AgentConnectPollResponse> PollAsync(AgentConnectPollRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request?.DeviceCode) || request.DeviceCode.Length > 100)
            throw new ClientAgentException(400, ClientAgentErrorCodes.InvalidCode, ServiceMessages.AgentConnectUnknown);
        var hash = ConnectUserCodes.HashDeviceCode(request.DeviceCode);
        var row = await db.AgentConnectRequests.FirstOrDefaultAsync(r => r.DeviceCodeHash == hash, cancellationToken)
                  ?? throw new ClientAgentException(400, ClientAgentErrorCodes.InvalidCode, ServiceMessages.AgentConnectUnknown);
        var now = time.GetUtcNow();
        if (row.State == AgentConnectRequestStates.Completed) return new(AgentConnectStatuses.Expired, row.IntervalSeconds);
        if (row.State == AgentConnectRequestStates.Denied) return new(AgentConnectStatuses.Denied, row.IntervalSeconds);
        if (row.ExpiresAt <= now && row.State == AgentConnectRequestStates.Pending) return new(AgentConnectStatuses.Expired, row.IntervalSeconds);
        if (row.State == AgentConnectRequestStates.Pending)
        {
            // Allow a second of jitter; a poll before that grows the interval (RFC 8628 slow_down).
            var early = row.LastPolledAt is { } last && now - last < TimeSpan.FromSeconds(row.IntervalSeconds - 1);
            row.LastPolledAt = now;
            if (early) row.IntervalSeconds = Math.Min(MaxIntervalSeconds, row.IntervalSeconds + SlowDownSeconds);
            await db.SaveChangesAsync(cancellationToken);
            return new(early ? AgentConnectStatuses.SlowDown : AgentConnectStatuses.Pending, row.IntervalSeconds);
        }
        // Approved: only the poll that marks the request completed receives the token (an approval outlives the request's expiry: the user
        // approved in time, and the delivery follows within one interval).
        var id = row.Id;
        var claimed = await db.AgentConnectRequests.Where(r => r.Id == id && r.State == AgentConnectRequestStates.Approved)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.State, AgentConnectRequestStates.Completed).SetProperty(r => r.LastPolledAt, now), cancellationToken);
        if (claimed == 0) return new(AgentConnectStatuses.Expired, row.IntervalSeconds);
        var owner = row.DecidedByUserId is null ? null : await users.FindAsync(row.DecidedByUserId, cancellationToken);
        var enrollment = await devices.EnrollApprovedAsync(row, owner, ipAddress, cancellationToken);
        row.State = AgentConnectRequestStates.Completed;
        await db.SaveChangesAsync(cancellationToken);
        return new(AgentConnectStatuses.Approved, row.IntervalSeconds, enrollment);
    }

    /// <summary>The pending request with this user code, for the approval page of a signed-in user; null when there is none (unknown, decided, expired).</summary>
    public async Task<AgentConnectRequestInfo?> FindPendingAsync(AccessScope caller, string? userCode, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var row = await FindPendingRowAsync(userCode, cancellationToken);
        return row is null ? null : Info(row, ConnectUserCodes.Display(ConnectUserCodes.Normalize(userCode)!));
    }

    /// <summary>
    /// Approves the request for the caller (an interactive browser session): the device will belong to the caller. Refused when the feature is
    /// off, the caller may not use it or has the maximum number of devices, or the code is unknown, decided or expired.
    /// </summary>
    public async Task<AgentConnectRequestInfo> ApproveAsync(AccessScope caller, string? userCode, IReadOnlyCollection<string>? callerGroups, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var policy = await policies.GetAsync(cancellationToken);
        ClientAgentAccess.EnsureAvailable(deployment, policy);
        var owner = await users.FindAsync(caller.UserId, cancellationToken) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (!owner.IsActive || !ClientAgentAccess.IsAllowed(policy, owner, callerGroups ?? []))
            throw new ClientAgentException(403, ClientAgentErrorCodes.NotAllowed, ServiceMessages.AgentUserNotAllowed);
        var active = await db.AgentDevices.CountAsync(d => d.OwnerUserId == owner.Id && d.RevokedAt == null, cancellationToken);
        if (active >= policy.MaxDevicesPerUser)
            throw new ClientAgentException(409, ClientAgentErrorCodes.Limit, ServiceMessages.Format(ServiceMessages.AgentDeviceLimit, policy.MaxDevicesPerUser));
        return await DecideAsync(caller, userCode, AgentConnectRequestStates.Approved, cancellationToken);
    }

    /// <summary>Denies the request: its agent stops polling with <c>denied</c>.</summary>
    public Task<AgentConnectRequestInfo> DenyAsync(AccessScope caller, string? userCode, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        return DecideAsync(caller, userCode, AgentConnectRequestStates.Denied, cancellationToken);
    }

    /// <summary>Deletes requests that expired more than <see cref="Retention"/> ago; returns how many.</summary>
    public async Task<int> CleanupAsync(CancellationToken cancellationToken)
    {
        var limit = time.GetUtcNow() - Retention;
        var old = (await db.AgentConnectRequests.ToListAsync(cancellationToken)).Where(r => r.ExpiresAt < limit).ToList();
        if (old.Count == 0) return 0;
        foreach (var row in old) db.AgentConnectRequests.Remove(row);
        await db.SaveChangesAsync(cancellationToken);
        return old.Count;
    }

    private async Task<AgentConnectRequestInfo> DecideAsync(AccessScope caller, string? userCode, string state, CancellationToken cancellationToken)
    {
        var row = await FindPendingRowAsync(userCode, cancellationToken) ?? throw new NotFoundException(ServiceMessages.AgentConnectUnknown);
        var now = time.GetUtcNow();
        var id = row.Id;
        var userId = caller.UserId;
        // One decision per request, also when two browsers decide at once.
        var decided = await db.AgentConnectRequests.Where(r => r.Id == id && r.State == AgentConnectRequestStates.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.State, state).SetProperty(r => r.DecidedByUserId, userId).SetProperty(r => r.DecidedAt, now), cancellationToken);
        if (decided == 0) throw new NotFoundException(ServiceMessages.AgentConnectUnknown);
        var approved = state == AgentConnectRequestStates.Approved;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = caller.DisplayName, ActorId = caller.UserId, Action = approved ? "agent.connect-approved" : "agent.connect-denied", Target = row.DeviceName,
            Details = $"request {row.Id}; platform: {row.Platform}; agent: {row.AgentVersion}; from: {row.RequestIp ?? "unknown"}",
        }, cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, approved ? ClientAgentUsage.ConnectApproved : ClientAgentUsage.ConnectDenied);
        return Info(row, ConnectUserCodes.Display(ConnectUserCodes.Normalize(userCode)!));
    }

    private async Task<AgentConnectRequest?> FindPendingRowAsync(string? userCode, CancellationToken cancellationToken)
    {
        if (ConnectUserCodes.Normalize(userCode) is not { } normalized) return null;
        var hash = ConnectUserCodes.Hash(normalized);
        var row = await db.AgentConnectRequests.AsNoTracking().FirstOrDefaultAsync(r => r.UserCodeHash == hash, cancellationToken);
        return row is { State: AgentConnectRequestStates.Pending } && row.ExpiresAt > time.GetUtcNow() ? row : null;
    }

    private static AgentConnectRequestInfo Info(AgentConnectRequest row, string userCode) =>
        new(row.Id, userCode, row.DeviceName, row.Platform, row.OsDescription, row.AgentVersion, row.RequestIp, row.CreatedAt, row.ExpiresAt);

    private static string Field(string? value, string field, int maxLength)
    {
        var text = value?.Trim() ?? "";
        if (text.Length is 0 || text.Length > maxLength || text.Any(char.IsControl))
            throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.AgentFieldInvalid, field, maxLength));
        return text;
    }

    private static string? Optional(string? value, int maxLength)
    {
        var text = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length == 0 ? null : text.Length <= maxLength ? text : text[..maxLength];
    }
}
