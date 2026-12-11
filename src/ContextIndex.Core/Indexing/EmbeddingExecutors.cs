// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Indexing;

/// <summary>
/// Where the embedding stage of an indexing run sends its batches: one model instance on one device with a pool of sessions (batches computed
/// at the same time). The indexer keeps up to <see cref="EmbeddingExecutorCapacity.MaxConcurrentBatches"/> batches in flight per executor, so
/// the device works on one batch while the next one is tokenized and the previous one is pooled and stored (double buffering).
/// </summary>
/// <remarks>
/// <para>
/// Contract (version <see cref="EmbeddingExecutorContract.Version"/>), kept minimal on purpose so the embedding provider side can implement
/// it without the indexer knowing about devices, ONNX sessions or servers:
/// </para>
/// <list type="bullet">
/// <item><see cref="EmbedPassagesAsync"/> is thread-safe and may be called <see cref="EmbeddingExecutorCapacity.MaxConcurrentBatches"/> times
/// at once; results are returned in input order; vectors of one model key must be numerically consistent whichever session computed them.</item>
/// <item><see cref="Capacity"/> may change while a run works (a session pool that grows or shrinks with free memory); the indexer reads it
/// before every dispatch.</item>
/// <item>Cancellation stops the call; a batch that was cancelled or failed is retried or reported by the indexer (writes are idempotent).</item>
/// </list>
/// The built-in default wraps any <see cref="IEmbeddingProvider"/> (<c>ProviderEmbeddingExecutorFactory</c>); a provider with real device
/// sessions (the local ONNX runtime) contributes its own <see cref="IEmbeddingExecutorFactory"/> with a higher priority.
/// </remarks>
public interface IEmbeddingExecutor
{
    /// <summary>Stable id within a run ("default", "gpu:0", "gpu:1#2", ...): the scheduler routes batches by it.</summary>
    string Id { get; }

    /// <summary>What the executor can take now.</summary>
    EmbeddingExecutorCapacity Capacity { get; }

    /// <summary>Embeds passages (documents, not queries) with the tokens sent to the model.</summary>
    Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}

/// <summary>Version of the executor contract (<see cref="IEmbeddingExecutor"/>, <see cref="IEmbeddingExecutorFactory"/>).</summary>
public static class EmbeddingExecutorContract
{
    public const int Version = 1;
}

/// <summary>Device kinds of <see cref="EmbeddingExecutorCapacity.DeviceKind"/>.</summary>
public static class EmbeddingDeviceKinds
{
    public const string Cpu = "cpu";
    public const string Gpu = "gpu";
    /// <summary>A server (Ollama, OpenAI-compatible): the work runs elsewhere.</summary>
    public const string Remote = "remote";
    /// <summary>Not reported by the provider (treated like the CPU for the automatic overlap).</summary>
    public const string Unknown = "unknown";
}

/// <summary>What an executor can take.</summary>
/// <param name="MaxConcurrentBatches">Batches the indexer may have in flight at once (the session pool size; at least 1).</param>
/// <param name="PreferredBatchSize">Texts per batch the executor works best with (null: the provider's preferred size).</param>
/// <param name="DeviceKind"><see cref="EmbeddingDeviceKinds"/>.</param>
/// <param name="DeviceName">Shown in progress and status ("NVIDIA GeForce RTX 5080 Laptop GPU", "CPU (12 threads)").</param>
/// <param name="Sessions">Model sessions behind the executor (diagnostics).</param>
/// <param name="FreeDeviceMemoryBytes">Free memory of the device after the sessions were created (null: unknown).</param>
public sealed record EmbeddingExecutorCapacity(int MaxConcurrentBatches, int? PreferredBatchSize = null, string DeviceKind = EmbeddingDeviceKinds.Unknown,
    string? DeviceName = null, int Sessions = 1, long? FreeDeviceMemoryBytes = null);

/// <summary>
/// The administrator's session pool settings for one embedding stage (settings EmbeddingSessionsPerDevice, EmbeddingSessionsMin/Max).
/// </summary>
/// <param name="SessionsPerDevice">Fixed sessions per device; null = automatic between <paramref name="MinSessions"/> and <paramref name="MaxSessions"/>.</param>
public sealed record EmbeddingSessionPoolOptions(int? SessionsPerDevice = null, int MinSessions = 1, int MaxSessions = 4)
{
    /// <summary>The automatic default of the built-in executor: 2 (double buffering) when memory allows, clamped to the bounds.</summary>
    public int Resolve(int automatic) => Math.Clamp(SessionsPerDevice ?? automatic, Math.Max(1, MinSessions), Math.Max(Math.Max(1, MinSessions), MaxSessions));
}

/// <summary>
/// Creates the executors of a provider for one embedding stage. Factories are asked in descending <see cref="Priority"/>; the first that
/// returns executors wins. The built-in factory (priority 0) accepts every provider.
/// </summary>
public interface IEmbeddingExecutorFactory
{
    int Priority { get; }

    /// <summary>The executors for <paramref name="provider"/> (one per device or replica), or null when this factory does not handle it.</summary>
    IReadOnlyList<IEmbeddingExecutor>? TryCreate(IEmbeddingProvider provider, EmbeddingSessionPoolOptions options);
}

/// <summary>
/// Optional: a provider that knows where it computes (reported to the indexer through the built-in executor). Used by the automatic overlap
/// (embedding during the file stage only on a GPU or a server) and shown in the progress.
/// </summary>
public interface IEmbeddingDeviceInfo
{
    /// <summary><see cref="EmbeddingDeviceKinds"/>.</summary>
    string DeviceKind { get; }

    /// <summary>Display name of the device (null: unknown).</summary>
    string? DeviceName { get; }
}

/// <summary>
/// Optional: a provider that can run its model on several devices at once for one embedding stage (a device pool; the local ONNX runtime).
/// The indexer opens a pool only for a scheduler that plans one (<see cref="IEmbeddingDevicePoolScheduler"/>); the provider's own placement
/// keeps serving queries meanwhile.
/// </summary>
public interface IEmbeddingDevicePoolSource
{
    /// <summary>Whether this provider can open device pools now (a decorator answers for the provider it wraps).</summary>
    bool SupportsDevicePools => true;

    /// <summary>
    /// The pool device (<see cref="EmbeddingPoolDevice.Id"/>) the provider's own loaded sessions compute on now (null: not loaded, several
    /// devices, or unknown). When it is known, the indexer starts a pool stage at once on the provider's own executors and adds the pool's
    /// devices when they are open, instead of waiting for the pool before the first batch.
    /// </summary>
    string? OwnPoolDeviceId => null;

    /// <summary>Frees a device pool the provider keeps for the next stage (the configured scheduler no longer plans one).</summary>
    void ReleasePools()
    {
    }

    /// <summary>The devices the model could run on now, with what the vector-space guard knows about each.</summary>
    Task<EmbeddingPoolCandidates> ListPoolDevicesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Opens one executor per device (its own sessions; probe vectors checked against the vector space first). Devices that cannot be opened
    /// or whose vectors differ are refused with the reason. Dispose the pool when the stage ends (a provider may keep it for the next stage of
    /// the same devices and hand it out again).
    /// </summary>
    Task<IEmbeddingDevicePool> OpenPoolAsync(IReadOnlyList<EmbeddingPoolDeviceUse> devices, CancellationToken cancellationToken);
}

/// <summary>What a provider offers for device pools: the model and the devices it can run on now.</summary>
public sealed record EmbeddingPoolCandidates(string Model, string? Precision, double ConsistencyThreshold, IReadOnlyList<EmbeddingPoolDevice> Devices);

/// <summary>An open device pool: its executors (one per device) and the devices it refused.</summary>
public interface IEmbeddingDevicePool : IDisposable
{
    IReadOnlyList<IEmbeddingDeviceExecutor> Executors { get; }
    IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused { get; }
}

/// <summary>An executor of a device pool: the device it runs on.</summary>
public interface IEmbeddingDeviceExecutor : IEmbeddingExecutor
{
    /// <summary><see cref="EmbeddingPoolDevice.Id"/>.</summary>
    string DeviceId { get; }

    /// <summary><see cref="EmbeddingPoolDeviceKinds"/>.</summary>
    string PoolDeviceKind { get; }
}

/// <summary>
/// An executor's device failed while it worked (driver reset, device removed, out of memory): the indexer takes the executor out of the run and
/// reroutes its batch to the others.
/// </summary>
public sealed class EmbeddingDeviceFailedException(string deviceId, string message, Exception? inner = null) : Exception(message, inner)
{
    public string DeviceId { get; } = deviceId;
}
