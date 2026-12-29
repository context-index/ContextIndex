// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>A new enrollment code; <see cref="Code"/> is shown only this once (only its hash is stored).</summary>
public sealed record CreatedEnrollmentCode(Guid Id, string Code, string Purpose, string OwnerUserId, DateTimeOffset ExpiresAt);

/// <summary>A device as its owner and administrators see it: metadata only, never a token or a hash.</summary>
public sealed record AgentDeviceInfo(Guid Id, string OwnerUserId, string? OwnerName, string Name, string Platform, string? OsDescription, string? AgentVersion,
    string EnrolledVia, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt, DateTimeOffset TokenIssuedAt, DateTimeOffset? RevokedAt, string? RevokedReason);

/// <summary>Why a device was revoked (the meter and the reason stored with the device).</summary>
public enum DeviceRevocation
{
    /// <summary>Its owner revoked it (also the agent's own logout).</summary>
    Self,
    /// <summary>An administrator revoked another user's device.</summary>
    Admin,
    /// <summary>Its owner was deleted.</summary>
    Offboarding,
    /// <summary>A superseded token was used after the rotation grace period.</summary>
    TokenReuse,
    /// <summary>The device was not seen for the policy's inactivity period.</summary>
    Inactive,
    /// <summary>Queued from the ContextIndex Cloud dashboard (the account's owner or an admin member); authorized there.</summary>
    Cloud,
}

/// <summary>A device as the cloud dashboard reports it: name, operating system, last-seen time and connection status only.</summary>
public sealed record AgentDeviceCloudReport(Guid Id, string Name, string? OperatingSystem, DateTimeOffset LastSeenAt, bool Online, DateTimeOffset EnrolledAt, bool Revoked);

/// <summary>An authenticated device request: the device, its owner and whether the request used the previous token of a pending rotation.</summary>
public sealed record AgentAuthentication(AgentDevice Device, AgentUser Owner, bool PreviousToken);

/// <summary>The outcome of checking a device token: <see cref="Authentication"/> on success, otherwise the failure code and reason.</summary>
public sealed record AgentAuthenticationResult(AgentAuthentication? Authentication, string? FailureCode = null, string? FailureReason = null)
{
    public const string InvalidToken = ClientAgentErrorCodes.InvalidToken;
    public const string OwnerDisabled = ClientAgentErrorCodes.OwnerDisabled;
}

/// <summary>
/// Devices of the client agent: one-time enrollment codes (hashed, single use, short-lived, bound to their owner), enrollment, device tokens
/// (<c>cid_</c>, stored as prefix and SHA-256 like API keys, checked against the database on every request so a revocation works at once),
/// rotation with a 24-hour grace period and reuse detection, rename, revocation (owner, administrator, offboarding, inactivity) and the
/// handshake. Every change is audited (area <c>agent</c>) and counted (<see cref="ClientAgentUsage"/>); tokens are never logged or returned
/// twice.
/// </summary>
public sealed class AgentDeviceService(
    IClientSyncDb db,
    ClientAgentPolicyService policies,
    ClientAgentDeployment deployment,
    IAgentUserDirectory users,
    IAuditLog audit,
    TimeProvider time,
    ISettingsStore? settings = null,
    FeatureUsageCounters? usage = null,
    ClientAgentAlerts? alerts = null) : IUserDeletionParticipant
{
    /// <summary>How long the previous token keeps working after a rotation (until the agent confirms the new one).</summary>
    public static readonly TimeSpan RotationGrace = TimeSpan.FromHours(24);

    /// <summary>The last-seen time of a device is written at most this often by ordinary requests (the handshake always writes it).</summary>
    public static readonly TimeSpan LastSeenResolution = TimeSpan.FromMinutes(5);

    // ------------------------------------------------------------------------------------------------------------------- enrollment codes

    /// <summary>
    /// Creates a one-time code for <paramref name="ownerUserId"/> (null: the caller). Only administrators create codes for other users (the help
    /// desk). <paramref name="purpose"/>: interactive (default, minutes) or installer (days). <paramref name="callerGroups"/>: the identity-provider
    /// groups of the caller's session, for a policy that allows groups.
    /// </summary>
    public async Task<CreatedEnrollmentCode> CreateCodeAsync(AccessScope caller, string? ownerUserId, string? purpose, IReadOnlyCollection<string>? callerGroups,
        CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var ownerId = string.IsNullOrWhiteSpace(ownerUserId) ? caller.UserId : ownerUserId;
        if (ownerId != caller.UserId && !caller.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AgentCodeOtherUsersAdminOnly);
        purpose = string.IsNullOrWhiteSpace(purpose) ? AgentEnrollmentPurposes.Interactive : purpose.Trim().ToLowerInvariant();
        if (!AgentEnrollmentPurposes.All.Contains(purpose))
            throw ValidationException.For("purpose", ServiceMessages.Format(ServiceMessages.AgentPolicyOptionInvalid, purpose, string.Join(", ", AgentEnrollmentPurposes.All)));
        var policy = await policies.GetAsync(cancellationToken);
        ClientAgentAccess.EnsureAvailable(deployment, policy);
        var owner = await users.FindAsync(ownerId, cancellationToken) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (!owner.IsActive || !ClientAgentAccess.IsAllowed(policy, owner, ownerId == caller.UserId ? callerGroups ?? [] : null))
            throw new ClientAgentException(403, ClientAgentErrorCodes.NotAllowed, ServiceMessages.AgentUserNotAllowed);
        var now = time.GetUtcNow();
        var code = EnrollmentCodes.Generate();
        var row = new AgentEnrollmentCode
        {
            OwnerUserId = owner.Id, CodeHash = EnrollmentCodes.Hash(EnrollmentCodes.Normalize(code)!), Purpose = purpose, CreatedBy = Limit(caller.DisplayName, ClientSyncLimits.ActorLength),
            CreatedAt = now,
            ExpiresAt = purpose == AgentEnrollmentPurposes.Installer ? now.AddDays(policy.InstallerCodeDays) : now.AddMinutes(policy.EnrollmentCodeMinutes),
        };
        db.AgentEnrollmentCodes.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        // The groups of the owner's own browser session: the policy's allowed groups are evaluated against them for the owner's devices.
        if (owner.Id == caller.UserId && callerGroups is not null) await PersonalAreaAdministration.RecordGroupsAsync(db, owner.Id, callerGroups, now, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = caller.DisplayName, ActorId = caller.UserId, Action = "agent.code-created", Target = row.Id.ToString(),
            Details = (owner.Id != caller.UserId ? $"owner: {owner.UserName}; " : "") + $"purpose: {purpose}; expires: {Iso(row.ExpiresAt)}",
        }, cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.CodeCreated);
        return new CreatedEnrollmentCode(row.Id, code, purpose, owner.Id, row.ExpiresAt);
    }

    /// <summary>Withdraws an unused code (its owner or an administrator); a used or expired code stays as it is.</summary>
    public async Task RevokeCodeAsync(AccessScope caller, Guid id, CancellationToken cancellationToken)
    {
        var row = await db.AgentEnrollmentCodes.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new NotFoundException(ServiceMessages.AgentCodeNotFound);
        if (row.OwnerUserId != caller.UserId && !caller.IsAdministrator) throw new NotFoundException(ServiceMessages.AgentCodeNotFound);
        var now = time.GetUtcNow();
        if (row.UsedAt is not null || row.ExpiresAt <= now) return;
        row.ExpiresAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = caller.DisplayName, ActorId = caller.UserId, Action = "agent.code-revoked", Target = row.Id.ToString() },
            cancellationToken);
    }

    // ------------------------------------------------------------------------------------------------------------------------ enrollment

    /// <summary>
    /// Exchanges a one-time code for a device token (shown once). Refused when the feature is off, the code is unknown, expired or used, its
    /// owner is disabled or not allowed, or the owner has the maximum number of devices; every refusal is audited as
    /// <c>agent.enrollment-failed</c> and never says which of the code checks failed.
    /// </summary>
    public async Task<AgentEnrollResponse> EnrollAsync(AgentEnrollRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = await policies.GetAsync(cancellationToken);
        try
        {
            ClientAgentAccess.EnsureAvailable(deployment, policy);
        }
        catch (ClientAgentException ex)
        {
            throw await EnrollFailedAsync(ex, null, null, "policy off", cancellationToken);
        }
        var name = DeviceName(request.DeviceName, "deviceName");
        var platform = Field(request.Platform, "platform", ClientSyncLimits.PlatformLength);
        var version = Field(request.AgentVersion, "agentVersion", ClientSyncLimits.AgentVersionLength);
        var invalid = new ClientAgentException(400, ClientAgentErrorCodes.InvalidCode, ServiceMessages.AgentCodeInvalid);
        if (EnrollmentCodes.Normalize(request.Code) is not { } normalized) throw await EnrollFailedAsync(invalid, null, null, "malformed code", cancellationToken);
        var hash = EnrollmentCodes.Hash(normalized);
        var now = time.GetUtcNow();
        var code = await db.AgentEnrollmentCodes.AsNoTracking().FirstOrDefaultAsync(c => c.CodeHash == hash, cancellationToken);
        if (code is null) throw await EnrollFailedAsync(invalid, null, null, "unknown code", cancellationToken);
        var owner = await users.FindAsync(code.OwnerUserId, cancellationToken);
        if (code.UsedAt is not null) throw await EnrollFailedAsync(invalid, owner, code.Id, "code already used", cancellationToken);
        if (code.ExpiresAt <= now) throw await EnrollFailedAsync(invalid, owner, code.Id, "code expired", cancellationToken);
        if (owner is null || !owner.IsActive) throw await EnrollFailedAsync(invalid, owner, code.Id, "owner disabled or deleted", cancellationToken);
        if (!ClientAgentAccess.IsAllowed(policy, owner, await PersonalAreaAdministration.GroupsAsync(db, owner.Id, cancellationToken)))
            throw await EnrollFailedAsync(new ClientAgentException(403, ClientAgentErrorCodes.NotAllowed, ServiceMessages.AgentUserNotAllowed), owner, code.Id,
                "owner not allowed by the policy", cancellationToken);
        var active = await db.AgentDevices.CountAsync(d => d.OwnerUserId == owner.Id && d.RevokedAt == null, cancellationToken);
        if (active >= policy.MaxDevicesPerUser)
            throw await EnrollFailedAsync(new ClientAgentException(409, ClientAgentErrorCodes.Limit,
                ServiceMessages.Format(ServiceMessages.AgentDeviceLimit, policy.MaxDevicesPerUser)), owner, code.Id, $"device limit {policy.MaxDevicesPerUser} reached", cancellationToken);

        var (device, token) = NewDevice(owner, name, platform, version, request.OsDescription,
            code.Purpose == AgentEnrollmentPurposes.Installer ? AgentEnrollmentMethods.Installer : AgentEnrollmentMethods.Code, ipAddress, now);
        // Single use, also when two agents present the same code at once: only the request that marks it used goes on.
        var deviceId = device.Id;
        var claimed = await db.AgentEnrollmentCodes.Where(c => c.Id == code.Id && c.UsedAt == null && c.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now).SetProperty(c => c.UsedByDeviceId, deviceId), cancellationToken);
        if (claimed == 0) throw await EnrollFailedAsync(invalid, owner, code.Id, "code already used", cancellationToken);
        return await AddDeviceAsync(device, token, owner, now, cancellationToken);
    }

    /// <summary>
    /// Creates the device of an approved browser connect request (<see cref="AgentConnectService"/>): the owner must still be active and allowed
    /// and below the device limit. The refusals are audited as <c>agent.enrollment-failed</c>.
    /// </summary>
    internal async Task<AgentEnrollResponse> EnrollApprovedAsync(AgentConnectRequest request, AgentUser? owner, string? ipAddress, CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        try
        {
            ClientAgentAccess.EnsureAvailable(deployment, policy);
        }
        catch (ClientAgentException ex)
        {
            throw await EnrollFailedAsync(ex, owner, request.Id, "policy off", cancellationToken);
        }
        if (owner is null || !owner.IsActive)
            throw await EnrollFailedAsync(new ClientAgentException(403, ClientAgentErrorCodes.NotAllowed, ServiceMessages.AgentUserNotAllowed), owner, request.Id,
                "owner disabled or deleted", cancellationToken);
        if (!ClientAgentAccess.IsAllowed(policy, owner, null))
            throw await EnrollFailedAsync(new ClientAgentException(403, ClientAgentErrorCodes.NotAllowed, ServiceMessages.AgentUserNotAllowed), owner, request.Id,
                "owner not allowed by the policy", cancellationToken);
        var active = await db.AgentDevices.CountAsync(d => d.OwnerUserId == owner.Id && d.RevokedAt == null, cancellationToken);
        if (active >= policy.MaxDevicesPerUser)
            throw await EnrollFailedAsync(new ClientAgentException(409, ClientAgentErrorCodes.Limit,
                ServiceMessages.Format(ServiceMessages.AgentDeviceLimit, policy.MaxDevicesPerUser)), owner, request.Id, $"device limit {policy.MaxDevicesPerUser} reached", cancellationToken);
        var now = time.GetUtcNow();
        var (device, token) = NewDevice(owner, request.DeviceName, request.Platform, request.AgentVersion ?? "unknown", request.OsDescription,
            AgentEnrollmentMethods.Browser, ipAddress ?? request.RequestIp, now);
        request.DeviceId = device.Id;
        return await AddDeviceAsync(device, token, owner, now, cancellationToken);
    }

    private static (AgentDevice Device, string Token) NewDevice(AgentUser owner, string name, string platform, string version, string? osDescription, string method,
        string? ipAddress, DateTimeOffset now)
    {
        var token = DeviceTokens.Generate();
        return (new AgentDevice
        {
            OwnerUserId = owner.Id, Name = name, Platform = platform, AgentVersion = version, OsDescription = Optional(osDescription, ClientSyncLimits.OsDescriptionLength),
            EnrolledVia = method, CreatedAt = now, LastSeenAt = now, LastSeenIp = Optional(ipAddress, ClientSyncLimits.IpAddressLength),
            TokenPrefix = DeviceTokens.Prefix(token), TokenHash = DeviceTokens.Hash(token), TokenIssuedAt = now,
        }, token);
    }

    private async Task<AgentEnrollResponse> AddDeviceAsync(AgentDevice device, string token, AgentUser owner, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.AgentDevices.Add(device);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = owner.DisplayName, ActorId = owner.Id, Channel = AuditChannels.Agent, Credential = Credential(device), Action = "agent.device-enrolled",
            Target = device.Name, Details = $"device {device.Id}; platform: {device.Platform}; agent: {device.AgentVersion}; via: {device.EnrolledVia}",
        }, cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, device.EnrolledVia switch
        {
            AgentEnrollmentMethods.Installer => ClientAgentUsage.EnrollInstaller,
            AgentEnrollmentMethods.Browser => ClientAgentUsage.EnrollBrowser,
            _ => ClientAgentUsage.EnrollCode,
        });
        if (ClientAgentUsage.Platform(device.Platform) is { } platformKey) usage?.Count(FeatureUsageKeys.Feature, platformKey);
        return new AgentEnrollResponse(device.Id, token, owner.DisplayName, now);
    }

    private async Task<ClientAgentException> EnrollFailedAsync(ClientAgentException refusal, AgentUser? owner, Guid? codeId, string reason, CancellationToken cancellationToken)
    {
        await audit.WriteAsync(new AuditEvent
        {
            Actor = owner?.DisplayName ?? "anonymous", ActorId = owner?.Id, Channel = AuditChannels.Agent, Action = "agent.enrollment-failed", Success = false,
            Target = codeId?.ToString(), Details = reason,
        }, cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.EnrollFailed);
        return refusal;
    }

    // ---------------------------------------------------------------------------------------------------------------- device tokens

    /// <summary>
    /// Checks a presented device token against the database (no cache: a revocation works with the next request). The previous token of a
    /// pending rotation works until its grace period ends; using it later revokes the device (<c>agent.token-reuse-detected</c>). A device not
    /// seen for the policy's inactivity period is revoked. A disabled or locked-out owner fails without revoking the device.
    /// </summary>
    public async Task<AgentAuthenticationResult> AuthenticateAsync(string? token, string? ipAddress, CancellationToken cancellationToken)
    {
        if (!ClientAgentProtocol.LooksLikeDeviceToken(token)) return new(null, AgentAuthenticationResult.InvalidToken, "malformed device token");
        var hash = DeviceTokens.Hash(token!);
        var prefix = DeviceTokens.Prefix(token!);
        var device = (await db.AgentDevices.Where(d => d.TokenPrefix == prefix).ToListAsync(cancellationToken)).FirstOrDefault(d => DeviceTokens.Matches(d.TokenHash, hash));
        var previous = false;
        if (device is null)
        {
            device = await db.AgentDevices.FirstOrDefaultAsync(d => d.PreviousTokenHash == hash, cancellationToken);
            previous = device is not null;
        }
        if (device is null) return new(null, AgentAuthenticationResult.InvalidToken, "unknown device token");
        var owner = await users.FindAsync(device.OwnerUserId, cancellationToken);
        if (device.RevokedAt is not null)
        {
            if (alerts is not null) await alerts.RevokedDeviceCallingAsync(device, owner?.DisplayName ?? device.OwnerUserId, cancellationToken);
            return new(null, ClientAgentErrorCodes.DeviceRevoked, "device revoked");
        }
        var now = time.GetUtcNow();
        if (previous && !(device.PreviousTokenValidUntil > now))
        {
            await RevokeCoreAsync(device, DeviceRevocation.TokenReuse, "system", null, cancellationToken, writeAudit: false);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = owner?.DisplayName ?? device.OwnerUserId, ActorId = device.OwnerUserId, Channel = AuditChannels.Agent, Credential = Credential(device),
                Action = "agent.token-reuse-detected", Success = false, Target = device.Name,
                Details = $"device {device.Id}; a superseded device token was used after its rotation; the device was revoked",
            }, cancellationToken);
            if (alerts is not null) await alerts.TokenReuseAsync(device, owner?.DisplayName ?? device.OwnerUserId, cancellationToken);
            return new(null, ClientAgentErrorCodes.DeviceRevoked, "superseded device token reused");
        }
        if (owner is null || !owner.IsActive) return new(null, AgentAuthenticationResult.OwnerDisabled, "owner disabled or deleted");
        var policy = await policies.GetAsync(cancellationToken);
        if (now - device.LastSeenAt > TimeSpan.FromDays(policy.DeviceInactiveDays))
        {
            await RevokeCoreAsync(device, DeviceRevocation.Inactive, "system", null, cancellationToken);
            return new(null, ClientAgentErrorCodes.DeviceRevoked, "device inactive");
        }
        if (now - device.LastSeenAt > LastSeenResolution)
        {
            device.LastSeenAt = now;
            device.LastSeenIp = Optional(ipAddress, ClientSyncLimits.IpAddressLength);
            await db.SaveChangesAsync(cancellationToken);
        }
        return new(new AgentAuthentication(device, owner, previous));
    }

    /// <summary>
    /// Throws the refusal when the device's owner may not use the agent now (Central mode, policy on, owner allowed): checked on every
    /// request of a device, so switching the policy off or removing a user from it stops their agents at once.
    /// </summary>
    public async Task EnsureAllowedAsync(AgentAuthentication authentication, CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        ClientAgentAccess.EnsureAvailable(deployment, policy);
        // The groups recorded at the owner's last browser sign-in or code creation (null: none recorded, the code creation checked them).
        if (!ClientAgentAccess.IsAllowed(policy, authentication.Owner, await PersonalAreaAdministration.GroupsAsync(db, authentication.Owner.Id, cancellationToken)))
            throw new ClientAgentException(403, ClientAgentErrorCodes.NotAllowed, ServiceMessages.AgentUserNotAllowed);
    }

    /// <summary>
    /// The handshake: records the agent's version and platform, refuses agents older than the policy's minimum, rotates a token that is due
    /// (or re-issues the rotation when the agent still uses the previous token: the new token of the last answer never arrived) and answers
    /// with the effective rules, limits, quota and the owner's synced folders.
    /// </summary>
    public async Task<AgentHelloResponse> HelloAsync(AgentAuthentication authentication, AgentHelloRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = await policies.GetAsync(cancellationToken);
        var version = Field(request.AgentVersion, "agentVersion", ClientSyncLimits.AgentVersionLength);
        var platform = Field(request.Platform, "platform", ClientSyncLimits.PlatformLength);
        if (policy.MinimumAgentVersion is { } minimum && SemanticVersion.TryParse(minimum, out var min)
            && (!SemanticVersion.TryParse(version, out var current) || current!.CompareTo(min) < 0))
            throw new ClientAgentException(403, ClientAgentErrorCodes.AgentTooOld, ServiceMessages.Format(ServiceMessages.AgentTooOld, version, minimum));
        var device = authentication.Device;
        var now = time.GetUtcNow();
        device.AgentVersion = version;
        device.Platform = platform;
        device.OsDescription = Optional(request.OsDescription, ClientSyncLimits.OsDescriptionLength) ?? device.OsDescription;
        device.LastSeenAt = now;
        device.LastSeenIp = Optional(ipAddress, ClientSyncLimits.IpAddressLength);
        AgentTokenRotation? rotation = null;
        if (authentication.PreviousToken || now - device.TokenIssuedAt >= TimeSpan.FromDays(policy.TokenRotationDays))
        {
            var token = DeviceTokens.Generate();
            if (!authentication.PreviousToken)
            {
                device.PreviousTokenHash = device.TokenHash;
                device.PreviousTokenValidUntil = now + RotationGrace;
            }
            device.TokenPrefix = DeviceTokens.Prefix(token);
            device.TokenHash = DeviceTokens.Hash(token);
            device.TokenIssuedAt = now;
            rotation = new AgentTokenRotation(token, device.PreviousTokenValidUntil ?? now);
        }
        await db.SaveChangesAsync(cancellationToken);
        if (request.AutostartInstalled) usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.AutostartInstalled);
        if (request.TrayShown) usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.TrayShown);
        foreach (var tool in (request.AiToolsSetUp ?? []).Distinct(StringComparer.Ordinal))
            if (ClientAgentUsage.AiTool(tool) is { } toolKey) usage?.Count(FeatureUsageKeys.Feature, toolKey);

        var storage = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == device.OwnerUserId, cancellationToken);
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.OwnerUserId == device.OwnerUserId).OrderBy(s => s.CreatedAt).ToListAsync(cancellationToken);
        var system = settings is null ? new SystemSettings() : await settings.GetAsync(cancellationToken);
        return new AgentHelloResponse
        {
            DeviceId = device.Id, AccountName = authentication.Owner.DisplayName, ServerTime = now,
            Rules = new ClientSyncRules
            {
                Selection = FileSelectionSettings.From(system), ExtraExcludePatterns = policy.ExtraExcludePatterns, SecretScan = policy.SecretScan,
                RespectGitIgnore = true,
            },
            Limits = new Core.ClientAgents.ClientSyncLimits
            {
                MaxFileBytes = policy.MaxFileBytes, MaxFilesPerSource = policy.MaxFilesPerSource, MaxSourcesPerUser = policy.MaxSourcesPerUser,
            },
            Quota = new ClientQuota(storage?.StoredBytes ?? 0, policy.QuotaFor(storage).Bytes),
            Sources = sources.Select(s => new ClientSourceInfo
            {
                SourceId = s.FolderId, ProjectId = s.ProjectId, DisplayName = s.DisplayName, RootId = s.RootId, Generation = s.Generation, ActiveDeviceId = s.DeviceId,
                State = s.State, FileCount = (int)Math.Min(s.FileCount, int.MaxValue), TotalBytes = s.TotalBytes, LastCommitAt = s.LastCommitAt,
            }).ToList(),
            MinimumAgentVersion = policy.MinimumAgentVersion,
            RotateToken = rotation,
        };
    }

    /// <summary>
    /// The agent stored its rotated token and confirms it with the new token: the previous token stops working at once (using it later revokes
    /// the device). Idempotent; refused when the request does not use the current token.
    /// </summary>
    public async Task ConfirmTokenAsync(AgentAuthentication authentication, AgentTokenConfirmRequest request, CancellationToken cancellationToken)
    {
        var device = authentication.Device;
        if (authentication.PreviousToken || !string.Equals(request?.TokenPrefix, device.TokenPrefix, StringComparison.Ordinal))
            throw new ClientAgentException(409, ClientAgentErrorCodes.TokenNotCurrent, ServiceMessages.AgentTokenNotCurrent);
        var now = time.GetUtcNow();
        if (device.PreviousTokenHash is null || !(device.PreviousTokenValidUntil > now)) return;
        device.PreviousTokenValidUntil = now;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = authentication.Owner.DisplayName, ActorId = device.OwnerUserId, Channel = AuditChannels.Agent, Credential = Credential(device),
            Action = "agent.token-rotated", Target = device.Name, Details = $"device {device.Id}; the previous token no longer works",
        }, cancellationToken);
    }

    /// <summary>The agent signs out (<c>contextindex-agent logout</c>): the device is revoked like by its owner.</summary>
    public Task LogoutAsync(AgentAuthentication authentication, CancellationToken cancellationToken) =>
        RevokeCoreAsync(authentication.Device, DeviceRevocation.Self, authentication.Owner.DisplayName, authentication.Owner.Id, cancellationToken, logout: true);

    // ---------------------------------------------------------------------------------------------------------------- device management

    /// <summary>The caller's devices, or with <paramref name="all"/> every user's (administrators). Revoked devices only with <paramref name="includeRevoked"/>.</summary>
    public async Task<IReadOnlyList<AgentDeviceInfo>> ListDevicesAsync(AccessScope caller, bool all, bool includeRevoked, string? ownerUserId,
        CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        if (all && !caller.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AgentCodeOtherUsersAdminOnly);
        var query = db.AgentDevices.AsNoTracking();
        if (!all) query = query.Where(d => d.OwnerUserId == caller.UserId);
        else if (!string.IsNullOrWhiteSpace(ownerUserId)) query = query.Where(d => d.OwnerUserId == ownerUserId);
        if (!includeRevoked) query = query.Where(d => d.RevokedAt == null);
        var devices = (await query.ToListAsync(cancellationToken)).OrderByDescending(d => d.LastSeenAt).ToList();
        var names = await users.NamesAsync(devices.Select(d => d.OwnerUserId).Distinct(StringComparer.Ordinal).ToList(), cancellationToken);
        return devices.Select(d => Info(d, names.GetValueOrDefault(d.OwnerUserId))).ToList();
    }

    /// <summary>Renames a device (its owner or an administrator).</summary>
    public async Task<AgentDeviceInfo> RenameDeviceAsync(AccessScope caller, Guid id, string? name, CancellationToken cancellationToken)
    {
        var device = await FindForCallerAsync(caller, id, cancellationToken);
        return await RenameCoreAsync(device, name, caller.DisplayName, caller.UserId, cancellationToken);
    }

    /// <summary>Revokes a device (its owner, or an administrator for any device): its token stops working with the next request.</summary>
    public async Task RevokeDeviceAsync(AccessScope caller, Guid id, CancellationToken cancellationToken)
    {
        var device = await FindForCallerAsync(caller, id, cancellationToken);
        if (device.RevokedAt is not null) return;
        await RevokeCoreAsync(device, device.OwnerUserId == caller.UserId ? DeviceRevocation.Self : DeviceRevocation.Admin, caller.DisplayName, caller.UserId,
            cancellationToken);
    }

    // ------------------------------------------------------------------------------------------------------------- ContextIndex Cloud

    /// <summary>
    /// This server's active devices as the cloud dashboard reports them (name, operating system, last-seen time, connection status): no
    /// owner identity, file name or content ever leaves this method. "Online" is this server's own live view of the device's connection
    /// (currently connected or seen within <see cref="OnlineReportWindow"/>), not the inactivity policy used to revoke stale devices.
    /// </summary>
    public static readonly TimeSpan OnlineReportWindow = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyList<AgentDeviceCloudReport>> ListForCloudReportAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var devices = await db.AgentDevices.AsNoTracking().ToListAsync(cancellationToken);
        return devices
            .Select(d => new AgentDeviceCloudReport(d.Id, d.Name, d.OsDescription ?? PlatformLabel(d.Platform), d.LastSeenAt, now - d.LastSeenAt <= OnlineReportWindow,
                d.CreatedAt, d.RevokedAt is not null))
            .ToList();
    }

    private static string? PlatformLabel(string? platform) => string.IsNullOrWhiteSpace(platform) ? null : platform;

    /// <summary>Applies a rename queued from the ContextIndex Cloud dashboard (authorized there: the account owner or an admin member).</summary>
    public async Task<AgentDeviceInfo> CloudRenameDeviceAsync(Guid id, string? name, CancellationToken cancellationToken)
    {
        var device = await db.AgentDevices.FirstOrDefaultAsync(d => d.Id == id, cancellationToken) ?? throw new NotFoundException(ServiceMessages.AgentDeviceNotFound);
        return await RenameCoreAsync(device, name, "ContextIndex Cloud", null, cancellationToken);
    }

    /// <summary>Applies a revoke queued from the ContextIndex Cloud dashboard.</summary>
    public async Task CloudRevokeDeviceAsync(Guid id, CancellationToken cancellationToken)
    {
        var device = await db.AgentDevices.FirstOrDefaultAsync(d => d.Id == id, cancellationToken) ?? throw new NotFoundException(ServiceMessages.AgentDeviceNotFound);
        if (device.RevokedAt is not null) return;
        await RevokeCoreAsync(device, DeviceRevocation.Cloud, "ContextIndex Cloud", null, cancellationToken);
    }

    private async Task<AgentDeviceInfo> RenameCoreAsync(AgentDevice device, string? name, string actor, string? actorId, CancellationToken cancellationToken)
    {
        var newName = DeviceName(name, "name");
        if (device.Name != newName)
        {
            var old = device.Name;
            device.Name = newName;
            await db.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor, ActorId = actorId, Action = "agent.device-renamed", Target = newName, Details = $"device {device.Id}; name: {old} → {newName}",
            }, cancellationToken);
            if (actorId is null && actor == "ContextIndex Cloud") usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.RenamedCloud);
        }
        var names = await users.NamesAsync([device.OwnerUserId], cancellationToken);
        return Info(device, names.GetValueOrDefault(device.OwnerUserId));
    }

    /// <summary>Revokes the devices that were not seen for the policy's inactivity period; returns how many.</summary>
    public async Task<int> RevokeInactiveAsync(CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        var limit = time.GetUtcNow().AddDays(-policy.DeviceInactiveDays);
        var stale = (await db.AgentDevices.Where(d => d.RevokedAt == null).ToListAsync(cancellationToken)).Where(d => d.LastSeenAt < limit).ToList();
        foreach (var device in stale) await RevokeCoreAsync(device, DeviceRevocation.Inactive, "system", null, cancellationToken);
        return stale.Count;
    }

    /// <summary>Offboarding: a deleted user's devices are revoked and their unused codes withdrawn.</summary>
    public async Task<string?> UserDeletingAsync(string userId, AccessScope deletedBy, CancellationToken cancellationToken)
    {
        var devices = await db.AgentDevices.Where(d => d.OwnerUserId == userId && d.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var device in devices) await RevokeCoreAsync(device, DeviceRevocation.Offboarding, deletedBy.DisplayName, deletedBy.UserId, cancellationToken);
        var now = time.GetUtcNow();
        var codes = await db.AgentEnrollmentCodes.Where(c => c.OwnerUserId == userId && c.UsedAt == null).ToListAsync(cancellationToken);
        foreach (var code in codes.Where(c => c.ExpiresAt > now)) code.ExpiresAt = now;
        // A browser connect request the user approved but whose agent has not collected its token yet is withdrawn.
        var approved = await db.AgentConnectRequests.Where(r => r.DecidedByUserId == userId && r.State == AgentConnectRequestStates.Approved).ToListAsync(cancellationToken);
        foreach (var request in approved) request.State = AgentConnectRequestStates.Denied;
        await db.SaveChangesAsync(cancellationToken);
        return devices.Count == 0 ? null : $"{devices.Count} client agent device(s) revoked";
    }

    private async Task<AgentDevice> FindForCallerAsync(AccessScope caller, Guid id, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var device = await db.AgentDevices.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        // Other users' devices do not exist for a caller who may not manage them.
        if (device is null || (device.OwnerUserId != caller.UserId && !caller.IsAdministrator)) throw new NotFoundException(ServiceMessages.AgentDeviceNotFound);
        return device;
    }

    private async Task RevokeCoreAsync(AgentDevice device, DeviceRevocation kind, string actor, string? actorId, CancellationToken cancellationToken,
        bool writeAudit = true, bool logout = false)
    {
        var reason = kind switch
        {
            DeviceRevocation.Self => logout ? "signed out by the agent" : "revoked by its owner",
            DeviceRevocation.Admin => "revoked by an administrator",
            DeviceRevocation.Offboarding => "owner deleted",
            DeviceRevocation.TokenReuse => "superseded device token reused",
            DeviceRevocation.Cloud => "revoked from the ContextIndex Cloud dashboard",
            _ => "inactive",
        };
        device.RevokedAt = time.GetUtcNow();
        device.RevokedBy = Limit(actor, ClientSyncLimits.ActorLength);
        device.RevokedReason = reason;
        await db.SaveChangesAsync(cancellationToken);
        if (writeAudit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor, ActorId = actorId, Action = "agent.device-revoked", Target = device.Name, Details = $"device {device.Id}; {reason}",
                Channel = logout ? AuditChannels.Agent : kind == DeviceRevocation.Inactive ? AuditChannels.System : null,
                Credential = logout ? Credential(device) : null,
            }, cancellationToken);
        var meter = kind switch
        {
            DeviceRevocation.Self => ClientAgentUsage.RevokedSelf,
            DeviceRevocation.Admin => ClientAgentUsage.RevokedAdmin,
            DeviceRevocation.Offboarding => ClientAgentUsage.RevokedOffboarding,
            DeviceRevocation.TokenReuse => ClientAgentUsage.RevokedTokenReuse,
            DeviceRevocation.Cloud => ClientAgentUsage.RevokedCloud,
            _ => null,
        };
        if (meter is not null) usage?.Count(FeatureUsageKeys.Feature, meter);
    }

    // ------------------------------------------------------------------------------------------------------------------------ helpers

    /// <summary>The audit credential of a device (<c>device:&lt;id&gt;</c>).</summary>
    public static string Credential(AgentDevice device) => "device:" + device.Id;

    private static AgentDeviceInfo Info(AgentDevice d, string? ownerName) =>
        new(d.Id, d.OwnerUserId, ownerName, d.Name, d.Platform, d.OsDescription, d.AgentVersion, d.EnrolledVia, d.CreatedAt, d.LastSeenAt, d.TokenIssuedAt,
            d.RevokedAt, d.RevokedReason);

    /// <summary>A device name: 1-64 characters without control characters (trimmed).</summary>
    internal static string DeviceName(string? value, string field)
    {
        var name = value?.Trim() ?? "";
        if (name.Length is 0 or > ClientSyncLimits.DeviceNameLength || name.Any(char.IsControl))
            throw ValidationException.For(field, ServiceMessages.AgentDeviceNameInvalid);
        return name;
    }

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
        return text.Length == 0 ? null : Limit(text, maxLength);
    }

    private static string Limit(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];

    private static string Iso(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture);
}
