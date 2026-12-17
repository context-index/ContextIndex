// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Serialization;

namespace ContextIndex.Core.ClientAgents;

/// <summary>
/// Constants of the client agent sync protocol (<c>/api/agent/v1</c>): routes, the device token format, limits and the content types of
/// the bodies. The request and response bodies are the records of this namespace; JSON uses camelCase names
/// (<see cref="ClientAgentJsonContext"/>), manifest lines the short names <c>p</c>, <c>h</c>, <c>s</c>, <c>m</c>.
/// </summary>
public static class ClientAgentProtocol
{
    /// <summary>The protocol version of this build; part of every route.</summary>
    public const int Version = 1;

    /// <summary>The base path of every agent endpoint.</summary>
    public const string BasePath = "/api/agent/v1";

    /// <summary>The prefix of a device token (<c>cid_</c> followed by 32 random bytes, Base64url).</summary>
    public const string DeviceTokenPrefix = "cid_";

    /// <summary>The number of leading token characters stored for lookup (like API keys).</summary>
    public const int DeviceTokenLookupLength = 12;

    /// <summary>The content type of manifest and change bodies: one JSON object per line.</summary>
    public const string NdjsonContentType = "application/x-ndjson";

    /// <summary>The content type of a pack body (<see cref="PackFrame"/>).</summary>
    public const string PackContentType = "application/vnd.contextindex.pack";

    /// <summary>Default limits a server announces in <see cref="ClientSyncLimits"/>.</summary>
    public static class Defaults
    {
        public const long MaxPackBytes = 32L * 1024 * 1024;
        public const long PartBytes = 8L * 1024 * 1024;
        public const long LargeFileThreshold = 8L * 1024 * 1024;
        public const int MissingPageSize = 10_000;
    }

    /// <summary>Routes below <see cref="BasePath"/> (the values in braces are route parameters).</summary>
    public static class Routes
    {
        public const string Enroll = "/enroll";
        public const string Hello = "/hello";
        public const string TokenConfirm = "/token/confirm";
        public const string Logout = "/logout";
        public const string Sources = "/sources";
        public const string Source = "/sources/{sourceId}";
        public const string SourceTakeover = "/sources/{sourceId}/takeover";
        public const string SourceStatus = "/sources/{sourceId}/status";
        public const string Sessions = "/sources/{sourceId}/sessions";
        public const string Session = "/sessions/{sessionId}";
        public const string SessionManifest = "/sessions/{sessionId}/manifest";
        public const string SessionChanges = "/sessions/{sessionId}/changes";
        public const string SessionMissing = "/sessions/{sessionId}/missing";
        public const string SessionCommit = "/sessions/{sessionId}/commit";
        public const string Packs = "/blobs/packs";
        public const string Uploads = "/blobs/uploads";
        public const string Upload = "/blobs/uploads/{uploadId}";
        public const string UploadPart = "/blobs/uploads/{uploadId}/parts/{partNumber}";
        public const string UploadComplete = "/blobs/uploads/{uploadId}/complete";
        /// <summary>Browser connect: the agent asks to be connected and gets a user code to approve in the browser.</summary>
        public const string Connect = "/connect";
        /// <summary>Browser connect: the agent asks whether its request was approved (and receives its device token once).</summary>
        public const string ConnectPoll = "/connect/poll";
    }

    /// <summary>The dashboard page where a signed-in user approves a browser connect request (<c>?code=</c> carries the user code).</summary>
    public const string ConnectPagePath = "/account/agent/connect";

    /// <summary>True when the text has the shape of a device token (prefix and plausible length); says nothing about its validity.</summary>
    public static bool LooksLikeDeviceToken(string? token) =>
        token is { Length: >= 20 and <= 200 } && token.StartsWith(DeviceTokenPrefix, StringComparison.Ordinal);

    /// <summary>True when the text is a SHA-256 in lower-case hex (the content hashes of manifests and blobs).</summary>
    public static bool IsContentHash(string? hash) => hash is { Length: 64 } && IsLowerHex(hash);

    /// <summary>
    /// Git-aware sync: the query parameter of <c>PUT …/manifest</c> and <c>PUT …/changes</c> that names a commit the folder's working copy is
    /// based on (repeatable, at most <see cref="MaxGitBases"/>). When a company repository with the folder's Git remote, readable by the
    /// owner, has that commit on its indexed branch (else: the branch's tip), files whose content equals the committed one are taken from the
    /// server's copy of the repository instead of being uploaded (<see cref="ClientManifestResult.Seeded"/>).
    /// </summary>
    public const string GitBaseParameter = "gitBase";

    public const int MaxGitBases = 3;

    /// <summary>True when the text is a Git commit id in lower-case hex (SHA-1, or SHA-256 repositories).</summary>
    public static bool IsCommitId(string? id) => id is { Length: 40 or 64 } && IsLowerHex(id);

    private static bool IsLowerHex(string text)
    {
        foreach (var c in text)
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) return false;
        return true;
    }
}

/// <summary>The frame layout of a pack (<c>POST /blobs/packs</c>): <c>[32-byte SHA-256][u64 length, big endian][bytes]</c>, repeated.</summary>
public static class PackFrame
{
    public const int HashBytes = 32;
    public const int LengthBytes = 8;
    public const int HeaderBytes = HashBytes + LengthBytes;
}

/// <summary>Machine-readable error codes of agent responses (the <c>code</c> of a problem body).</summary>
public static class ClientAgentErrorCodes
{
    public const string InvalidCode = "invalid-code";
    public const string DeviceRevoked = "device-revoked";
    public const string PolicyDisabled = "policy-disabled";
    public const string NotAllowed = "not-allowed";
    public const string SourceTakenOver = "source-taken-over";
    public const string SourceNotActive = "source-not-active";
    public const string SessionOpen = "session-open";
    public const string SessionExpired = "session-expired";
    public const string GenerationConflict = "generation-conflict";
    public const string MissingBlobs = "missing-blobs";
    public const string QuotaExceeded = "quota-exceeded";
    public const string InsufficientStorage = "insufficient-storage";
    public const string ServerBusy = "server-busy";
    public const string TooLarge = "too-large";
    public const string Limit = "limit";
    public const string AgentTooOld = "agent-too-old";
    /// <summary>A token rotation was confirmed with a token other than the new one.</summary>
    public const string TokenNotCurrent = "token-not-current";
    /// <summary>The device token is unknown or malformed.</summary>
    public const string InvalidToken = "invalid-token";
    /// <summary>The device's owner is disabled, locked out or deleted.</summary>
    public const string OwnerDisabled = "owner-disabled";
}

/// <summary>Why a manifest entry was rejected (<see cref="ClientRejectedEntry.Reason"/>).</summary>
public static class ClientRejectionReasons
{
    public const string InvalidPath = "invalid-path";
    public const string InvalidHash = "invalid-hash";
    public const string TooLarge = "too-large";
    public const string Excluded = "excluded";
    public const string CaseConflict = "case-conflict";
    public const string UnicodeConflict = "unicode-conflict";
    public const string Duplicate = "duplicate";
    public const string Limit = "limit";
}

/// <summary>The states of a synced folder on the server.</summary>
public static class ClientSourceStates
{
    public const string Active = "active";
    public const string Paused = "paused";
    public const string Suspended = "suspended";
    public const string QuotaExceeded = "quota-exceeded";
    public const string ResyncRequired = "resync-required";
}

/// <summary>What the agent does with a file that contains a secret-like value (<see cref="SecretPatterns"/>).</summary>
public static class SecretScanModes
{
    /// <summary>The file is not uploaded and is reported as skipped (default).</summary>
    public const string Skip = "skip";
    /// <summary>The file is uploaded and reported.</summary>
    public const string Warn = "warn";
    /// <summary>No scan.</summary>
    public const string Off = "off";

    public static bool IsValid(string? mode) => mode is Skip or Warn or Off;
}

/// <summary>Kinds of sync session.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ClientSyncMode>))]
public enum ClientSyncMode
{
    /// <summary>The agent sends the whole manifest; entries missing from it are deleted.</summary>
    [JsonStringEnumMemberName("full")] Full,
    /// <summary>The agent sends changes against the base generation.</summary>
    [JsonStringEnumMemberName("delta")] Delta,
}

/// <summary>Operations of a delta change line.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ClientChangeOperation>))]
public enum ClientChangeOperation
{
    [JsonStringEnumMemberName("upsert")] Upsert,
    [JsonStringEnumMemberName("delete")] Delete,
    [JsonStringEnumMemberName("rename")] Rename,
}

// ---- Enrollment and handshake -------------------------------------------------------------------------------------------------------

/// <summary>
/// <c>POST /connect</c> (browser connect, no code needed): the agent describes itself; the server answers with a user code that the person at
/// the computer approves in the browser, signed in to their account (with single sign-on, passkeys or two-step verification as usual).
/// </summary>
public sealed record AgentConnectStartRequest(string DeviceName, string Platform, string AgentVersion)
{
    /// <summary>The operating system description (<c>RuntimeInformation.OSDescription</c>), at most 128 characters.</summary>
    public string? OsDescription { get; init; }
}

/// <summary>The answer to <see cref="AgentConnectStartRequest"/>.</summary>
/// <param name="DeviceCode">The agent's secret for polling (only its hash is stored); never shown to the user.</param>
/// <param name="UserCode">The short code the user compares and approves (<c>XXXX-XXXX</c>).</param>
/// <param name="VerificationUri">The page that approves requests (<see cref="ClientAgentProtocol.ConnectPagePath"/>).</param>
/// <param name="VerificationUriComplete">The same page with the user code filled in.</param>
/// <param name="ExpiresAt">When the request expires unless it was approved.</param>
/// <param name="IntervalSeconds">How long the agent waits between two polls.</param>
public sealed record AgentConnectStartResponse(string DeviceCode, string UserCode, string VerificationUri, string VerificationUriComplete, DateTimeOffset ExpiresAt,
    int IntervalSeconds);

/// <summary><c>POST /connect/poll</c>: the agent asks whether its request was approved.</summary>
public sealed record AgentConnectPollRequest(string DeviceCode);

/// <summary>The answer to <see cref="AgentConnectPollRequest"/>: the <see cref="AgentConnectStatuses">status</see> and, once approved, the enrollment.</summary>
/// <param name="IntervalSeconds">The interval to wait before the next poll (grows after a poll that came too early).</param>
/// <param name="Enrollment">Set once, with <see cref="AgentConnectStatuses.Approved"/>: the device token (shown only this once).</param>
public sealed record AgentConnectPollResponse(string Status, int IntervalSeconds, AgentEnrollResponse? Enrollment = null);

/// <summary>The states a browser connect request reports to its agent.</summary>
public static class AgentConnectStatuses
{
    /// <summary>Not approved or denied yet: poll again after the interval.</summary>
    public const string Pending = "pending";
    /// <summary>The poll came before the interval had passed: wait longer (the interval grew).</summary>
    public const string SlowDown = "slow-down";
    /// <summary>Approved: the answer carries the device token (only this once).</summary>
    public const string Approved = "approved";
    /// <summary>The user denied the request.</summary>
    public const string Denied = "denied";
    /// <summary>The request expired, or its device token was already delivered.</summary>
    public const string Expired = "expired";

    public static readonly IReadOnlyList<string> All = [Pending, SlowDown, Approved, Denied, Expired];
}

/// <summary><c>POST /enroll</c>: exchanges a one-time enrollment code for a device token.</summary>
public sealed record AgentEnrollRequest(string Code, string DeviceName, string Platform, string AgentVersion)
{
    /// <summary>The operating system description (<c>RuntimeInformation.OSDescription</c>), at most 128 characters.</summary>
    public string? OsDescription { get; init; }
}

/// <summary>The answer to <see cref="AgentEnrollRequest"/>; <see cref="Token"/> is shown only this once.</summary>
public sealed record AgentEnrollResponse(Guid DeviceId, string Token, string AccountName, DateTimeOffset ServerTime);

/// <summary><c>POST /hello</c>: the handshake at start and periodically (heartbeat).</summary>
public sealed record AgentHelloRequest(string AgentVersion, string Platform, string? OsDescription, string DeviceName)
{
    /// <summary>The agent runs from its background start (Scheduled Task, LaunchAgent, systemd user unit) and says so for the first time
    /// on this device: the server counts the meter <c>agent.autostart.installed</c> once per device.</summary>
    public bool AutostartInstalled { get; init; }
    /// <summary>AI tools (<c>claude</c>, <c>vscode</c>, <c>cursor</c>) that <c>tools setup</c> set up on this device and that were not reported
    /// yet: the server counts the meter <c>agent.ai-tool.&lt;tool&gt;</c> once per device and tool.</summary>
    public IReadOnlyList<string>? AiToolsSetUp { get; init; }
    /// <summary>The tray icon showed the status on this device and that was not reported yet: the server counts the meter
    /// <c>agent.tray.shown</c> once per device.</summary>
    public bool TrayShown { get; init; }
}

/// <summary>The answer to <see cref="AgentHelloRequest"/>: the effective rules, limits, quota and the device's sources.</summary>
public sealed record AgentHelloResponse
{
    public required Guid DeviceId { get; init; }
    public required string AccountName { get; init; }
    public required DateTimeOffset ServerTime { get; init; }
    /// <summary>The server's file selection; the agent selects with <see cref="FileSelectionRules"/> built from it.</summary>
    public required ClientSyncRules Rules { get; init; }
    public required ClientSyncLimits Limits { get; init; }
    public required ClientQuota Quota { get; init; }
    public IReadOnlyList<ClientSourceInfo> Sources { get; init; } = [];
    /// <summary>The oldest agent version the server accepts; an older agent stops with <see cref="ClientAgentErrorCodes.AgentTooOld"/>.</summary>
    public string? MinimumAgentVersion { get; init; }
    public string? RecommendedAgentVersion { get; init; }
    /// <summary>A new token when the current one is due for rotation; the agent stores it and confirms it (<c>POST /token/confirm</c>).</summary>
    public AgentTokenRotation? RotateToken { get; init; }
}

/// <summary>A rotated device token; the previous one keeps working until <see cref="PreviousValidUntil"/>.</summary>
public sealed record AgentTokenRotation(string Token, DateTimeOffset PreviousValidUntil);

/// <summary>
/// The effective selection and scanning rules of the server: the file selection (<see cref="FileSelectionSettings"/>, to which the agent
/// adds a folder's <see cref="ClientSourceInfo.Kind"/>), the policy's extra exclusions and the secret scan mode.
/// </summary>
public sealed record ClientSyncRules
{
    public required FileSelectionSettings Selection { get; init; }
    /// <summary>Exclusions of the client agent policy, applied after the server's global patterns.</summary>
    public IReadOnlyList<string> ExtraExcludePatterns { get; init; } = [];
    /// <summary>One of <see cref="SecretScanModes"/>.</summary>
    public string SecretScan { get; init; } = SecretScanModes.Skip;
    public bool RespectGitIgnore { get; init; } = true;
}

/// <summary>Size and count limits for uploads.</summary>
public sealed record ClientSyncLimits
{
    public long MaxFileBytes { get; init; }
    public int MaxFilesPerSource { get; init; }
    public int MaxSourcesPerUser { get; init; }
    public long MaxPackBytes { get; init; } = ClientAgentProtocol.Defaults.MaxPackBytes;
    public long PartBytes { get; init; } = ClientAgentProtocol.Defaults.PartBytes;
    /// <summary>Files from this size on are uploaded in resumable parts instead of in packs.</summary>
    public long LargeFileThreshold { get; init; } = ClientAgentProtocol.Defaults.LargeFileThreshold;
}

/// <summary>The owner's storage use.</summary>
public sealed record ClientQuota(long UsedBytes, long LimitBytes);

/// <summary><c>POST /token/confirm</c>: the agent stored the rotated token (sent with the new token).</summary>
public sealed record AgentTokenConfirmRequest(string TokenPrefix);

// ---- Sources --------------------------------------------------------------------------------------------------------------------------

/// <summary><c>POST /sources</c>: registers a local folder of this device.</summary>
/// <param name="RootId">The agent's stable id of the local folder (the server never sees the local path).</param>
/// <param name="DisplayName">The folder's leaf name.</param>
public sealed record CreateClientSourceRequest(Guid RootId, string DisplayName)
{
    /// <summary>The sanitized Git remote (no credentials), when the folder is a repository.</summary>
    public string? GitRemote { get; init; }
    /// <summary>The name of the new personal project (default: <see cref="CreateClientSourceRequest.DisplayName"/>).</summary>
    public string? ProjectName { get; init; }
    /// <summary>Adds the folder to one of the owner's personal projects instead of creating one.</summary>
    public string? ExistingProjectId { get; init; }
}

/// <summary>A synced folder as the server knows it.</summary>
public sealed record ClientSourceInfo
{
    public required Guid SourceId { get; init; }
    public required string ProjectId { get; init; }
    public required string DisplayName { get; init; }
    public required Guid RootId { get; init; }
    public long Generation { get; init; }
    public Guid? ActiveDeviceId { get; init; }
    /// <summary>One of <see cref="ClientSourceStates"/>.</summary>
    public string State { get; init; } = ClientSourceStates.Active;
    /// <summary>The detected kind, once the first manifest is committed (<c>Documentation</c>, <c>Code</c> or <c>Mixed</c>).</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<Projects.SourceKind>))]
    public Projects.SourceKind? Kind { get; init; }
    public int FileCount { get; init; }
    public long TotalBytes { get; init; }
    public DateTimeOffset? LastCommitAt { get; init; }
}

/// <summary><c>GET /sources/{id}/status</c>: the folder's generation and its last index run, without paths or server data.</summary>
public sealed record ClientSourceStatus
{
    public required Guid SourceId { get; init; }
    public long Generation { get; init; }
    public string State { get; init; } = ClientSourceStates.Active;
    /// <summary>The state of the last index run (<c>queued</c>, <c>running</c>, <c>succeeded</c>, …), null before the first.</summary>
    public string? RunState { get; init; }
    public DateTimeOffset? RunFinishedAt { get; init; }
    public int FilesIndexed { get; init; }
    public int DiagnosticCount { get; init; }
}

// ---- Sessions and manifests -----------------------------------------------------------------------------------------------------------

/// <summary><c>POST /sources/{id}/sessions</c>.</summary>
public sealed record OpenClientSyncSessionRequest(long BaseGeneration, ClientSyncMode Mode);

/// <summary>An open sync session.</summary>
public sealed record ClientSyncSessionInfo(Guid SessionId, Guid SourceId, long BaseGeneration, ClientSyncMode Mode, DateTimeOffset ExpiresAt);

/// <summary>One line of a full manifest (NDJSON).</summary>
/// <param name="Path">The relative path (<see cref="ClientPath"/> rules).</param>
/// <param name="Hash">The SHA-256 of the content, lower-case hex.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Modified">The last write time, Unix milliseconds (informational; never used for decisions).</param>
public sealed record ClientManifestEntry(
    [property: JsonPropertyName("p")] string Path,
    [property: JsonPropertyName("h")] string Hash,
    [property: JsonPropertyName("s")] long Size,
    [property: JsonPropertyName("m")] long Modified);

/// <summary>One line of a delta (NDJSON). <see cref="From"/> is the old path of a rename; deletes carry only the path.</summary>
public sealed record ClientChangeEntry(
    [property: JsonPropertyName("op")] ClientChangeOperation Operation,
    [property: JsonPropertyName("p")] string Path)
{
    [JsonPropertyName("h")] public string? Hash { get; init; }
    [JsonPropertyName("s")] public long? Size { get; init; }
    [JsonPropertyName("m")] public long? Modified { get; init; }
    [JsonPropertyName("from")] public string? From { get; init; }
}

/// <summary>A manifest entry the server did not accept.</summary>
/// <param name="Path">The path as sent.</param>
/// <param name="Reason">One of <see cref="ClientRejectionReasons"/>.</param>
public sealed record ClientRejectedEntry(
    [property: JsonPropertyName("p")] string Path,
    [property: JsonPropertyName("reason")] string Reason);

/// <summary>
/// The answer to a manifest or changes upload (and to <c>GET /sessions/{id}/missing</c>): the hashes the owner's store lacks, a page at a
/// time, and the rejected entries.
/// </summary>
public sealed record ClientManifestResult
{
    public IReadOnlyList<string> Missing { get; init; } = [];
    public int MissingCount { get; init; }
    public long MissingBytes { get; init; }
    /// <summary>The cursor of the next page of <see cref="Missing"/>; null on the last page.</summary>
    public string? NextPage { get; init; }
    public IReadOnlyList<ClientRejectedEntry> Rejected { get; init; } = [];
    /// <summary>Contents the server took from a company repository instead of asking for them (git-aware sync, <see cref="ClientAgentProtocol.GitBaseParameter"/>).</summary>
    public int Seeded { get; init; }
}

// ---- Blobs ----------------------------------------------------------------------------------------------------------------------------

/// <summary>The answer to a pack upload.</summary>
public sealed record ClientPackResult
{
    public IReadOnlyList<string> Stored { get; init; } = [];
    /// <summary>Frames whose content did not match their hash; they were not stored.</summary>
    public IReadOnlyList<string> Invalid { get; init; } = [];
}

/// <summary><c>POST /blobs/uploads</c>: starts (or resumes) a large-file upload.</summary>
public sealed record StartClientUploadRequest(
    [property: JsonPropertyName("h")] string Hash,
    [property: JsonPropertyName("size")] long Size);

/// <summary>A resumable upload: its part size and the parts already received.</summary>
public sealed record ClientUploadInfo(Guid UploadId, long PartBytes, IReadOnlyList<int> ReceivedParts);

// ---- Commit ---------------------------------------------------------------------------------------------------------------------------

/// <summary>The answer to <c>POST /sessions/{id}/commit</c>.</summary>
public sealed record ClientCommitResult
{
    public required long Generation { get; init; }
    public int Added { get; init; }
    public int Changed { get; init; }
    public int Deleted { get; init; }
    public int Renamed { get; init; }
    public long UploadedBytes { get; init; }
}

/// <summary>The body of a 409 <see cref="ClientAgentErrorCodes.MissingBlobs"/> on commit: blobs still missing from the store.</summary>
public sealed record ClientCommitMissing(IReadOnlyList<string> Missing);
