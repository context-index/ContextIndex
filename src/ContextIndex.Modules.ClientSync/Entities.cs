// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// Persistence surface of the client agent module (implemented by the shared database context). Manifests and file contents are never rows:
/// they live in the per-user content store; the database keeps devices, codes, ownership, pointers and counters only.
/// </summary>
public interface IClientSyncDb
{
    DbSet<AgentDevice> AgentDevices { get; }
    DbSet<AgentEnrollmentCode> AgentEnrollmentCodes { get; }
    DbSet<AgentConnectRequest> AgentConnectRequests { get; }
    DbSet<PersonalProject> PersonalProjects { get; }
    DbSet<ClientSource> ClientSources { get; }
    DbSet<ClientSyncSession> ClientSyncSessions { get; }
    DbSet<ClientStorageUsage> ClientStorage { get; }
    DbSet<SettingEntry> Settings { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Inserts <paramref name="row"/> unless a row with its key exists, in one atomic statement; true when this call inserted it. Runs at once
    /// and does not use the change tracker.
    /// </summary>
    Task<bool> InsertIfMissingAsync<TEntity>(TEntity row, CancellationToken cancellationToken = default) where TEntity : class;
}

/// <summary>Column sizes of the client agent tables (shared by the model configuration and the services that validate input).</summary>
public static class ClientSyncLimits
{
    public const int UserIdLength = 450;
    public const int ActorLength = 256;
    public const int DeviceNameLength = 64;
    public const int PlatformLength = 32;
    public const int OsDescriptionLength = 128;
    public const int AgentVersionLength = 32;
    public const int IpAddressLength = 45;
    public const int TokenPrefixLength = 12;
    /// <summary>A SHA-256 in lower-case hex.</summary>
    public const int HashLength = 64;
    public const int ReasonLength = 200;
    public const int PublicKeyLength = 1024;
    public const int DisplayNameLength = 120;
    public const int GitRemoteLength = 500;
    public const int ErrorLength = 200;
    /// <summary>The short state and kind values (<see cref="ClientSourceStates"/>, <see cref="ClientSyncSessionStates"/>, ...).</summary>
    public const int StateLength = 24;
    /// <summary>The JSON array of a user's identity-provider groups (longer lists are cut at a whole entry).</summary>
    public const int GroupsLength = 8000;
}

/// <summary>How a device was enrolled (<see cref="AgentDevice.EnrolledVia"/>).</summary>
public static class AgentEnrollmentMethods
{
    /// <summary>A one-time code created on the dashboard.</summary>
    public const string Code = "code";
    /// <summary>A longer-lived installer code passed to an installer (MSI property, settings file).</summary>
    public const string Installer = "installer";
    /// <summary>The browser approval (the agent shows a user code; the signed-in user approves it).</summary>
    public const string Browser = "browser";

    public static readonly IReadOnlyList<string> All = [Code, Installer, Browser];
}

/// <summary>What an enrollment code is for (<see cref="AgentEnrollmentCode.Purpose"/>).</summary>
public static class AgentEnrollmentPurposes
{
    /// <summary>Typed or pasted by the user (default lifetime 15 minutes).</summary>
    public const string Interactive = "interactive";
    /// <summary>Handed to an installer (lifetime up to a few days).</summary>
    public const string Installer = "installer";

    public static readonly IReadOnlyList<string> All = [Interactive, Installer];
}

/// <summary>States of a synced folder (<see cref="ClientSource.State"/>).</summary>
public static class ClientSourceStates
{
    public const string Active = "active";
    /// <summary>Paused by its owner: the agent does not sync it.</summary>
    public const string Paused = "paused";
    /// <summary>Suspended by an administrator or by offboarding.</summary>
    public const string Suspended = "suspended";
    /// <summary>The owner's storage quota is used up: commits are refused until space is freed.</summary>
    public const string QuotaExceeded = "quota-exceeded";
    /// <summary>Content of the current manifest is missing on the server (for example after a restore): the agent sends everything again.</summary>
    public const string ResyncRequired = "resync-required";

    public static readonly IReadOnlyList<string> All = [Active, Paused, Suspended, QuotaExceeded, ResyncRequired];
}

/// <summary>Kinds of sync sessions (<see cref="ClientSyncSession.Mode"/>).</summary>
public static class ClientSyncSessionModes
{
    /// <summary>The agent sends the full manifest of the folder.</summary>
    public const string Full = "full";
    /// <summary>The agent sends the changes since <see cref="ClientSyncSession.BaseGeneration"/>.</summary>
    public const string Delta = "delta";

    public static readonly IReadOnlyList<string> All = [Full, Delta];
}

/// <summary>States of a sync session (<see cref="ClientSyncSession.State"/>).</summary>
public static class ClientSyncSessionStates
{
    public const string Open = "open";
    public const string Committed = "committed";
    public const string Aborted = "aborted";
    public const string Expired = "expired";

    public static readonly IReadOnlyList<string> All = [Open, Committed, Aborted, Expired];
}

/// <summary>
/// An enrolled client agent: one installation for one operating-system user on one computer. Only the prefix and the SHA-256 of its device
/// token are stored; after a rotation the previous hash stays valid for a short grace period.
/// </summary>
public sealed class AgentDevice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The user the device uploads for.</summary>
    public string OwnerUserId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The .NET runtime identifier of the agent (win-x64, osx-arm64, linux-x64, ...).</summary>
    public string Platform { get; set; } = "";
    public string? OsDescription { get; set; }
    public string? AgentVersion { get; set; }
    /// <summary><see cref="AgentEnrollmentMethods"/>.</summary>
    public string EnrolledVia { get; set; } = AgentEnrollmentMethods.Code;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public string? LastSeenIp { get; set; }
    public string TokenPrefix { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTimeOffset TokenIssuedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>The hash of the token before the last rotation (accepted until <see cref="PreviousTokenValidUntil"/>).</summary>
    public string? PreviousTokenHash { get; set; }
    public DateTimeOffset? PreviousTokenValidUntil { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public string? RevokedReason { get; set; }
    /// <summary>A per-device public key for request signing (later; null until then).</summary>
    public string? PublicKey { get; set; }
}

/// <summary>A one-time enrollment code (only its SHA-256 is stored), bound to the user who may enroll with it.</summary>
public sealed class AgentEnrollmentCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerUserId { get; set; } = "";
    public string CodeHash { get; set; } = "";
    /// <summary><see cref="AgentEnrollmentPurposes"/>.</summary>
    public string Purpose { get; set; } = AgentEnrollmentPurposes.Interactive;
    /// <summary>Who created the code (the owner, or an administrator for a help-desk code).</summary>
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public Guid? UsedByDeviceId { get; set; }
}

/// <summary>The states of a browser connect request (<see cref="AgentConnectRequest.State"/>).</summary>
public static class AgentConnectRequestStates
{
    /// <summary>Waiting for a signed-in user to approve or deny it.</summary>
    public const string Pending = "pending";
    /// <summary>Approved: the next poll of the agent receives the device token.</summary>
    public const string Approved = "approved";
    /// <summary>Denied by the user who opened it.</summary>
    public const string Denied = "denied";
    /// <summary>The device token was delivered: the request cannot be used again.</summary>
    public const string Completed = "completed";

    public static readonly IReadOnlyList<string> All = [Pending, Approved, Denied, Completed];
}

/// <summary>
/// A browser connect request (the device-authorization equivalent of plan ticket P2-04): an agent without an enrollment code asks to be
/// connected and shows a short user code; a signed-in user approves it on <c>/account/agent/connect</c> and the agent receives its device
/// token with its next poll. Only the SHA-256 of the agent's polling secret (device code) and of the user code are stored; the device token
/// is created when it is delivered, so it is never stored. Single use, short-lived (the policy's code lifetime).
/// </summary>
public sealed class AgentConnectRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>SHA-256 of the agent's polling secret.</summary>
    public string DeviceCodeHash { get; set; } = "";
    /// <summary>SHA-256 of the normalized user code (<c>XXXX-XXXX</c>).</summary>
    public string UserCodeHash { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string Platform { get; set; } = "";
    public string? OsDescription { get; set; }
    public string? AgentVersion { get; set; }
    /// <summary>The address the agent asked from (shown on the approval page, so the user can tell their own computer's request).</summary>
    public string? RequestIp { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>The seconds the agent waits between polls (grows when it polls too early).</summary>
    public int IntervalSeconds { get; set; }
    public DateTimeOffset? LastPolledAt { get; set; }
    /// <summary><see cref="AgentConnectRequestStates"/>.</summary>
    public string State { get; set; } = AgentConnectRequestStates.Pending;
    /// <summary>The user who approved or denied the request (the device's owner after an approval).</summary>
    public string? DecidedByUserId { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    /// <summary>The device created when the token was delivered.</summary>
    public Guid? DeviceId { get; set; }
}

/// <summary>
/// Makes a project personal: its owner is the only reader, and nobody else (also no administrator, no "all projects" grant) reads its content.
/// The project row itself is a normal project; deleting it deletes this row.
/// </summary>
public sealed class PersonalProject
{
    public string ProjectId { get; set; } = "";
    public string OwnerUserId { get; set; } = "";
    public Guid? CreatedByDeviceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SuspendedAt { get; set; }
    public string? SuspendedBy { get; set; }
    /// <summary>After the owner was deleted: the area is deleted at this time unless it is promoted.</summary>
    public DateTimeOffset? RetainUntil { get; set; }
}

/// <summary>
/// A folder on an employee's computer that the agent syncs into a personal project (one row per source folder of the project). The current
/// manifest is a content-store object; <see cref="Generation"/> grows by one with every commit.
/// </summary>
public sealed class ClientSource
{
    /// <summary>The source folder of the project (<c>SourceFolder.Id</c>).</summary>
    public Guid FolderId { get; set; }
    public string ProjectId { get; set; } = "";
    public string OwnerUserId { get; set; } = "";
    /// <summary>The device that syncs the folder now (another device of the owner can take it over).</summary>
    public Guid DeviceId { get; set; }
    /// <summary>The agent's own id of the folder (stable across renames of the local folder).</summary>
    public Guid RootId { get; set; }
    public string DisplayName { get; set; } = "";
    /// <summary>The folder's Git remote without credentials, when the agent reported one.</summary>
    public string? GitRemote { get; set; }
    public long Generation { get; set; }
    public string? ManifestHash { get; set; }
    public long FileCount { get; set; }
    public long TotalBytes { get; set; }
    public DateTimeOffset? LastCommitAt { get; set; }
    /// <summary><see cref="ClientSourceStates"/>.</summary>
    public string State { get; set; } = ClientSourceStates.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>One sync of a folder: the manifest or changes the agent sent, what was missing, and the outcome. Counts and bytes only, never paths.</summary>
public sealed class ClientSyncSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The synced folder (<see cref="ClientSource.FolderId"/>).</summary>
    public Guid SourceId { get; set; }
    public Guid DeviceId { get; set; }
    public long BaseGeneration { get; set; }
    /// <summary><see cref="ClientSyncSessionModes"/>.</summary>
    public string Mode { get; set; } = ClientSyncSessionModes.Full;
    /// <summary><see cref="ClientSyncSessionStates"/>.</summary>
    public string State { get; set; } = ClientSyncSessionStates.Open;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? CommittedAt { get; set; }
    public int Added { get; set; }
    public int Changed { get; set; }
    public int Deleted { get; set; }
    public int Renamed { get; set; }
    public int MissingCount { get; set; }
    public long MissingBytes { get; set; }
    public long UploadedBytes { get; set; }
    /// <summary>Why the session was rejected or aborted (a reason code, never a path).</summary>
    public string? Error { get; set; }
}

/// <summary>Why a user's personal area is suspended (<see cref="ClientStorageUsage.SuspensionReason"/>).</summary>
public static class PersonalAreaSuspensions
{
    /// <summary>An administrator suspended the area; only an administrator resumes it.</summary>
    public const string Administrator = "admin";
    /// <summary>The owner was disabled (resumed when the owner is enabled again) or deleted (deleted after the retention period).</summary>
    public const string Offboarding = "offboarding";

    public static readonly IReadOnlyList<string> All = [Administrator, Offboarding];
}

/// <summary>
/// The per-user record of a personal area: the storage it uses in the content store and the space reserved by open sessions, the
/// administrator's quota override, the suspension and the offboarding schedule, and the identity-provider groups of the owner's last browser
/// session (device requests carry no sign-in claims, so a policy that allows groups is evaluated against this snapshot).
/// </summary>
public sealed class ClientStorageUsage
{
    public string OwnerUserId { get; set; } = "";
    public long BlobCount { get; set; }
    /// <summary>The size of the stored files before compression.</summary>
    public long RawBytes { get; set; }
    /// <summary>The size on disk.</summary>
    public long StoredBytes { get; set; }
    public long ReservedBytes { get; set; }
    /// <summary>An administrator's quota for this user instead of the policy's (null: the policy).</summary>
    public long? QuotaOverrideBytes { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>When the area was suspended (null: not suspended). A suspended area accepts no sync and no new synced folder.</summary>
    public DateTimeOffset? SuspendedAt { get; set; }
    public string? SuspendedBy { get; set; }
    /// <summary><see cref="PersonalAreaSuspensions"/>.</summary>
    public string? SuspensionReason { get; set; }
    /// <summary>Offboarding: the owner was deleted, the area (projects, folders, content) is deleted at this time.</summary>
    public DateTimeOffset? DeletionDueAt { get; set; }
    /// <summary>The owner's identity-provider groups as a JSON array (null: never recorded).</summary>
    public string? Groups { get; set; }
    /// <summary>When <see cref="Groups"/> was recorded (code creation or browser sign-in).</summary>
    public DateTimeOffset? GroupsUpdatedAt { get; set; }
}
