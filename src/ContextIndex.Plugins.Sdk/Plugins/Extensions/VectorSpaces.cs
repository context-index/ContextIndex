// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Builds a new vector space of a project in the background while the active one keeps serving searches (extension point
/// <c>vector-space-builder</c>, the zero-downtime embedding model switch). The core keeps the versions of every project's vector spaces, embeds
/// on request (<see cref="IVectorSpaceBuildHost.EmbedNextBatchAsync"/>), swaps the active version atomically and keeps the previous one for a
/// rollback; the plugin decides when and how fast to build, when to activate and what to retry.
/// </summary>
public interface IVectorSpaceBuilder : IPluginExtension
{
    /// <summary>
    /// Builds the version (state <see cref="VectorSpaceStates.Building"/>) until it is complete, then marks it ready (and optionally activates
    /// it). Called on a background thread; returns when the build ended. Cancellation means the host stops (the version stays building and is
    /// offered again at the next start) or an administrator cancelled the build.
    /// </summary>
    Task BuildAsync(VectorSpaceBuildRequest request, IVectorSpaceBuildHost host, CancellationToken cancellationToken);
}

/// <summary>The states of a vector space version.</summary>
public static class VectorSpaceStates
{
    /// <summary>Vectors are being created; searches use the active version.</summary>
    public const string Building = "building";
    /// <summary>Every chunk has a vector; it can be activated.</summary>
    public const string Ready = "ready";
    /// <summary>Searches and indexing of the project use it.</summary>
    public const string Active = "active";
    /// <summary>Replaced by a newer version; its vectors are kept for a rollback until it is removed.</summary>
    public const string Retired = "retired";
    /// <summary>The build failed or was cancelled.</summary>
    public const string Failed = "failed";

    public static IReadOnlyList<string> All { get; } = [Building, Ready, Active, Retired, Failed];
}

/// <summary>A version of a project's vector space: an embedding profile (model) and the vectors made with it.</summary>
/// <param name="Id">Stable id of the version.</param>
/// <param name="Version">1, 2, ... per project.</param>
/// <param name="ProfileId">The embedding profile whose model makes the vectors.</param>
/// <param name="ModelKey">The vector-space identity of that model (vectors of different keys are never compared).</param>
/// <param name="Embedded">Texts with a vector (last report).</param>
/// <param name="Total">Texts of the project (last report).</param>
public sealed record VectorSpaceVersionInfo(string Id, string ProjectId, int Version, string ProfileId, string ModelKey, string State,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadyAt, DateTimeOffset? ActivatedAt, DateTimeOffset? RetiredAt, long? Embedded, long? Total, string? Note);

/// <summary>The input of <see cref="IVectorSpaceBuilder.BuildAsync"/>.</summary>
/// <param name="Version">The version to build.</param>
/// <param name="Active">The version searches use now (null when the project has none yet).</param>
public sealed record VectorSpaceBuildRequest(VectorSpaceVersionInfo Version, VectorSpaceVersionInfo? Active);

/// <summary>What the core does for a vector space builder. Every state change is audited by the host.</summary>
public interface IVectorSpaceBuildHost
{
    /// <summary>Texts of the project that have no vector of the version's model yet.</summary>
    Task<long> CountPendingAsync(string versionId, CancellationToken cancellationToken);

    /// <summary>
    /// Embeds up to <paramref name="maxTexts"/> pending texts with the version's model and stores the vectors (under the indexing CPU budget).
    /// Returns how many were embedded; 0 when nothing is pending.
    /// </summary>
    Task<int> EmbedNextBatchAsync(string versionId, int maxTexts, CancellationToken cancellationToken);

    /// <summary>Records the progress shown to administrators.</summary>
    Task ReportProgressAsync(string versionId, long embedded, long total, CancellationToken cancellationToken);

    /// <summary>Marks the version ready (refused while texts are pending).</summary>
    Task MarkReadyAsync(string versionId, CancellationToken cancellationToken);

    /// <summary>Marks the version failed with a reason (no content, no secrets).</summary>
    Task MarkFailedAsync(string versionId, string reason, CancellationToken cancellationToken);

    /// <summary>Activates a ready version atomically: the project's embedding profile becomes the version's; the previous version is retired.</summary>
    Task ActivateAsync(string versionId, CancellationToken cancellationToken);
}
