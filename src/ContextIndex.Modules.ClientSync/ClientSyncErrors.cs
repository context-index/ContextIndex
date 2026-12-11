// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.ClientSync;

/// <summary>The authenticated client agent of a sync request: its device and the device's owner (from the device token).</summary>
public sealed record ClientSyncCaller(Guid DeviceId, string OwnerUserId);

/// <summary>
/// A refusal of the sync protocol: the HTTP status, the machine-readable code of <c>ClientAgentErrorCodes</c> (the agent decides by it) and
/// an English text for the agent's log. <see cref="RetryAfter"/> is sent as the <c>Retry-After</c> header (backpressure).
/// <see cref="Missing"/> lists the hashes still missing on a commit (<c>missing-blobs</c>).
/// </summary>
public sealed class ClientSyncException(int status, string code, string message) : InvalidOperationException(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public TimeSpan? RetryAfter { get; init; }
    public IReadOnlyList<string>? Missing { get; init; }
}

/// <summary>
/// The texts of the protocol's refusals. They are written for the agent's log and its console (a machine protocol: the agent acts on the
/// code, not on the text), like the messages of the agent itself.
/// </summary>
internal static class ClientSyncMessages
{
    public const string PolicyDisabled = "The client agent is switched off on this server.";
    public const string DeviceRevoked = "The device was revoked. Enroll the agent again.";
    public const string SourceNotFound = "The synced folder does not exist (it was removed, or it belongs to another account).";
    public const string SourceTakenOver = "Another device of your account took this folder over; this device no longer syncs it.";
    public const string SourcePaused = "The synced folder is paused.";
    public const string SourceSuspended = "An administrator suspended the synced folders of your account.";
    public const string SessionNotFound = "The sync session does not exist.";
    public const string SessionOpen = "Another sync session of this folder is still open; abort it or wait until it expires.";
    public const string SessionClosed = "The sync session is closed or expired; open a new one.";
    public const string NoManifest = "The sync session has no manifest yet: send the manifest or the changes first.";
    public const string NoOpenSession = "Content is accepted only while a sync session of this device is open.";
    public const string GenerationConflict = "The folder changed on the server since the base generation of this session (another commit came first).";
    public const string ResyncRequired = "The server needs the full manifest of this folder (content was missing on the server): send a full sync.";
    public const string MissingBlobs = "Content referenced by the manifest is missing on the server; upload it and commit again.";
    public const string QuotaExceeded = "The storage quota of your account would be exceeded.";
    public const string InsufficientStorage = "The server does not have enough free disk space for this upload.";
    public const string ServerBusy = "The server is busy; retry later.";
    public const string TooLarge = "The request is larger than the server accepts.";
    public const string InvalidBody = "The request body is not valid for the sync protocol.";
    public const string InvalidHash = "The content hash is not a lower-case SHA-256.";
    public const string UploadNotFound = "The upload does not exist (it was completed, expired, or belongs to another account).";
    public const string UploadIncomplete = "Parts of the upload are still missing.";
    public const string UploadHashMismatch = "The uploaded content does not match its hash; the upload was discarded.";
    public const string InvalidPart = "The part number or the part's length is not valid for this upload.";
    public const string SameDevice = "This device already syncs the folder.";
    public const string InvalidSource = "A synced folder needs the agent's folder id and a display name of at most 120 characters.";
    public const string SourceLimit = "Your account syncs the most folders the server allows; remove one first.";
    public const string ProjectNotFound = "The personal project does not exist (it was deleted, or it belongs to another account).";
    public const string ProjectFull = "The personal project has the most folders a project can have.";
    public const string RemoveNotActiveDevice = "Only the device that syncs the folder can remove it; take it over first.";
}
