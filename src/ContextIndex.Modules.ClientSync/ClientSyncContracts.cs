// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Events;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// A sync session committed a new generation of a synced folder. The indexing of personal projects handles it (a debounced index run of
/// the project with the trigger <c>client-sync</c>).
/// </summary>
public sealed record ClientSourceCommitted(string ProjectId, Guid SourceId, string OwnerUserId, long Generation) : IDomainEvent
{
    public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Manifest generations that something still reads (an index run scanning a generation pins it until it ends). The content cleanup keeps
/// their manifests and blobs. Implemented by the indexing of personal projects; without an implementation nothing is pinned.
/// </summary>
public interface IClientSyncPins
{
    Task<IReadOnlyCollection<(Guid SourceId, long Generation)>> PinnedAsync(CancellationToken cancellationToken);
}

/// <summary>The meters of the sync protocol (feature usage, category <c>feature</c>): counts only, never a user, device, folder or path.</summary>
public static class ClientSyncUsage
{
    /// <summary>A sync session with a full manifest was committed.</summary>
    public const string SyncFull = "agent.sync.full";
    /// <summary>A sync session with changes against the base generation was committed.</summary>
    public const string SyncDelta = "agent.sync.delta";
    /// <summary>A manifest's missing contents were taken from a company repository the owner can read (git-aware sync), not uploaded.</summary>
    public const string SyncGitSeeded = "agent.sync.git-seeded";
    /// <summary>A session or commit met a newer generation (another commit came first).</summary>
    public const string SyncConflict = "agent.sync.conflict";
    /// <summary>A session was refused because the owner's quota would be exceeded.</summary>
    public const string SyncRejectedQuota = "agent.sync.rejected.quota";
    /// <summary>A session was refused, or entries of a manifest were refused, by the policy (switched off, suspended, size or count limits).</summary>
    public const string SyncRejectedPolicy = "agent.sync.rejected.policy";
    /// <summary>Another device of the owner took a synced folder over.</summary>
    public const string SourceTakenOver = "agent.source.taken-over";

    public static readonly IReadOnlyList<string> All = [SyncFull, SyncDelta, SyncGitSeeded, SyncConflict, SyncRejectedQuota, SyncRejectedPolicy, SourceTakenOver];
}

/// <summary>The audit actions of the sync protocol (area <c>agent</c>).</summary>
public static class ClientSyncAuditActions
{
    public const string SyncStarted = "agent.sync-started";
    public const string SyncCommitted = "agent.sync-committed";
    public const string SyncRejected = "agent.sync-rejected";
    public const string SyncAborted = "agent.sync-aborted";
    public const string BlobsCollected = "agent.blobs-collected";
    public const string SourceTakenOver = "agent.source-taken-over";
}
