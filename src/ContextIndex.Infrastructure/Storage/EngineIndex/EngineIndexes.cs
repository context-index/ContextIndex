// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Engine.Storage;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>A rebuilt index that differs from the knowledge tables: it is deleted and never used.</summary>
public sealed class EngineIndexValidationException(IReadOnlyList<StorageValidationCheck> checks)
    : InvalidOperationException(ServiceMessages.Format(ServiceMessages.JobValidationFailed,
        string.Join(" ", checks.Where(c => !c.Passed).Select(c => $"{c.Name}: {c.Detail}"))))
{
    public IReadOnlyList<StorageValidationCheck> Checks { get; } = checks;
}

/// <summary>
/// The search indexes of ContextIndex Engine of this process (docs/design/ENGINE-ADOPTION.md, slice 7). An index is a derived copy of a project's
/// chunks, keyword text and vectors. The knowledge tables stay the only source of truth and are never changed here. A search uses the index only
/// while it has exactly the version of the tables; before that, and after any error, the same search runs on the tables.
/// </summary>
/// <remarks>
/// Every use happens inside a lease of the project database (<see cref="KnowledgeStorePool"/>); when the pool closes the database, its index is
/// closed too.
/// </remarks>
public sealed class EngineIndexes : IAsyncDisposable
{
    private static readonly TimeSpan OpenRetry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MinCatchUpInterval = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Guid, Slot> slots = new();
    private readonly KnowledgeStorePool pool;
    private readonly ProjectStorageOptions options;
    private readonly bool catchUp;
    private readonly TimeProvider time;
    private readonly ILogger<EngineIndexes> logger;
    private readonly ITimer trimmer;
    private volatile bool disposed;

    /// <param name="catchUp">Whether this process brings an index up to date in the background (the server; not the command line).</param>
    public EngineIndexes(KnowledgeStorePool pool, ContextIndexOptions options, ILogger<EngineIndexes> logger, bool catchUp = false, TimeProvider? time = null)
    {
        this.pool = pool;
        this.options = options.Storage;
        this.catchUp = catchUp;
        this.logger = logger;
        this.time = time ?? TimeProvider.System;
        pool.Closing = CloseAsync;
        using var flow = ExecutionContext.SuppressFlow();
        trimmer = this.time.CreateTimer(_ => Trim(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    /// <summary><c>ContextIndex:Storage:EngineIndex</c>.</summary>
    public bool Enabled => options.EngineIndex;

    /// <summary>Searches answered by an engine index in this process (tests, diagnostics).</summary>
    public long Searches => Interlocked.Read(ref searches);
    private long searches;

    private sealed class Slot
    {
        /// <summary>Held while a store is opened: short.</summary>
        public readonly SemaphoreSlim Opening = new(1, 1);
        /// <summary>Held by the one that writes: a rebuild, a catch-up, the switch and the way back.</summary>
        public readonly SemaphoreSlim Writing = new(1, 1);
        public readonly CancellationTokenSource Closing = new();
        public volatile OpenIndex? Open;
        public string? FailedBuild;
        public long FailedAt;
        public long LastCatchUp;
        public TimeSpan CatchUpPause = TimeSpan.Zero;
        public int CatchingUp;
    }

    private sealed record OpenIndex(string Build, IndexStoreBase Store, IEngineIndexHost Host);

    // ------------------------------------------------------------------ searches

    /// <summary>The hits of the engine index, or null: the caller searches the knowledge tables.</summary>
    public Task<IReadOnlyList<ChunkScore>?> TryKeywordSearchAsync(IKnowledgeStore store, ProjectDatabase? database, KeywordSearchRequest request, CancellationToken cancellationToken) =>
        TryAsync(store, database, request.Filter, request.Limit, engine => EngineIndexQueries.KeywordAsync(engine, request, cancellationToken), cancellationToken);

    /// <summary>The hits of the engine index, or null: the caller searches the knowledge tables.</summary>
    public Task<IReadOnlyList<ChunkScore>?> TryVectorSearchAsync(IKnowledgeStore store, ProjectDatabase? database, VectorSearchRequest request, CancellationToken cancellationToken) =>
        TryAsync(store, database, request.Filter, request.Limit, engine => EngineIndexQueries.VectorAsync(engine, request, cancellationToken), cancellationToken);

    /// <summary>Loads the vectors of the model into memory. False: the caller prepares the knowledge tables.</summary>
    public async Task<bool> TryPrepareVectorSearchAsync(IKnowledgeStore store, ProjectDatabase? database, VectorSearchRequest request, CancellationToken cancellationToken) =>
        await TryAsync<object>(store, database, request.Filter, request.Limit, async engine =>
        {
            // Any stored vector will do: the search loads all of them.
            var first = await engine.ReadVectorsAsync(request.Filter.ProjectIds.First(), request.ModelKey, null, 1, cancellationToken);
            if (first.Items.Count > 0) await EngineIndexQueries.VectorAsync(engine, request with { Vector = first.Items[0].Vector.ToArray(), Limit = 1 }, cancellationToken);
            return engine;
        }, cancellationToken) is not null;

    private async Task<T?> TryAsync<T>(IKnowledgeStore store, ProjectDatabase? database, KnowledgeFilter filter, int limit, Func<IndexStoreBase, Task<T>> search,
        CancellationToken cancellationToken) where T : class
    {
        if (!Enabled || disposed || database is null || !EngineIndexQueries.Supports(filter, database.ProjectId, limit)) return null;
        try
        {
            if (await CurrentAsync(store, database, cancellationToken) is not { } engine) return null;
            var result = await search(engine);
            Interlocked.Increment(ref searches);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The index is a copy: the knowledge tables answer the same question.
            logger.LogWarning(ex, "The search index of project {Project} failed; the project database answers the search", LogText.OneLine(database.ProjectId));
            return null;
        }
    }

    private async Task<IndexStoreBase?> CurrentAsync(IKnowledgeStore store, ProjectDatabase database, CancellationToken cancellationToken)
    {
        if (store is not IKnowledgeIndexSource source || store is not IEngineIndexHost host) return null;
        var head = await source.GetIndexHeadAsync(cancellationToken);
        if (EngineIndexState.Parse(head.State).Active is not { } active)
        {
            // Another process may have gone back to the knowledge tables: release the files.
            if (slots.TryGetValue(database.Id, out var unused) && unused.Open is not null) await CloseOpenAsync(unused);
            return null;
        }
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        if (await OpenActiveAsync(slot, host, active, database, cancellationToken) is not { } engine) return null;
        if (string.Equals(await engine.GetMetaAsync(EngineIndexSync.VersionKey, cancellationToken), head.Version, StringComparison.Ordinal)) return engine;
        RequestCatchUp(database);
        return null;
    }

    /// <summary>The open store of the active build. Null when it cannot be opened (it is missing, replaced or of another engine version).</summary>
    private async Task<IndexStoreBase?> OpenActiveAsync(Slot slot, IEngineIndexHost host, EngineIndexBuildState active, ProjectDatabase database, CancellationToken cancellationToken)
    {
        if (slot.Open is { } ready && ready.Build == active.Build) return ready.Store;
        await slot.Opening.WaitAsync(cancellationToken);
        try
        {
            if (slot.Open is { } open)
            {
                if (open.Build == active.Build) return open.Store;
                slot.Open = null;
                await DisposeQuietlyAsync(open.Store);
            }
            if (slot.FailedBuild == active.Build && time.GetElapsedTime(slot.FailedAt) < OpenRetry) return null;
            try
            {
                var engine = await OpenBuildAsync(host, active, cancellationToken);
                slot.FailedBuild = null;
                slot.Open = new OpenIndex(active.Build, engine, host);
                return engine;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                slot.FailedBuild = active.Build;
                slot.FailedAt = time.GetTimestamp();
                logger.LogWarning(ex, "The search index {Build} of project {Project} cannot be opened; the project database answers searches until it is rebuilt",
                    active.Build, LogText.OneLine(database.ProjectId));
                return null;
            }
        }
        finally
        {
            slot.Opening.Release();
        }
    }

    /// <summary>Opens an existing build. It is never created or reset here: that would be an empty index that looks valid.</summary>
    private static async Task<IndexStoreBase> OpenBuildAsync(IEngineIndexHost host, EngineIndexBuildState state, CancellationToken cancellationToken)
    {
        var engine = host.CreateEngineStore(state.Build);
        try
        {
            var info = await engine.OpenAsync(StoreOpenMode.ReadWrite, StoreUpgradePolicy.NoUpgrades, cancellationToken);
            if (info.InstanceId != state.InstanceId) throw new InvalidOperationException("The search index was replaced by another one.");
            return engine;
        }
        catch
        {
            await DisposeQuietlyAsync(engine);
            throw;
        }
    }

    // ------------------------------------------------------------------ catch-up

    /// <summary>Starts a catch-up in the background when this process does them, none runs, and the last one was long enough ago.</summary>
    public void RequestCatchUp(ProjectDatabase database)
    {
        if (!catchUp || !Enabled || disposed) return;
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        if (slot.LastCatchUp != 0 && time.GetElapsedTime(slot.LastCatchUp) < slot.CatchUpPause) return;
        if (Interlocked.Exchange(ref slot.CatchingUp, 1) != 0) return;
        using var flow = ExecutionContext.SuppressFlow();
        _ = Task.Run(async () =>
        {
            var started = time.GetTimestamp();
            var pause = MinCatchUpInterval;
            try
            {
                await CatchUpAsync(database, slot.Closing.Token);
                // A catch-up compares every document: with a large project it takes at most about a tenth of the time.
                var taken = time.GetElapsedTime(started) * 10;
                if (taken > pause) pause = taken;
            }
            catch (OperationCanceledException)
            {
                // The project database is being closed.
            }
            catch (Exception ex)
            {
                pause = OpenRetry;
                logger.LogWarning(ex, "Bringing the search index of project {Project} up to date failed; the project database answers searches", LogText.OneLine(database.ProjectId));
            }
            finally
            {
                slot.CatchUpPause = pause;
                slot.LastCatchUp = time.GetTimestamp();
                Volatile.Write(ref slot.CatchingUp, 0);
            }
        });
    }

    /// <summary>Copies what changed since the last time into the active index. False when there is none, or the knowledge kept changing.</summary>
    public async Task<bool> CatchUpAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        using var lease = await pool.AcquireAsync(database, cancellationToken);
        if (lease.Store is not IKnowledgeIndexSource source || lease.Store is not IEngineIndexHost host) return false;
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        await slot.Writing.WaitAsync(cancellationToken);
        try
        {
            if (EngineIndexState.Parse((await source.GetIndexHeadAsync(cancellationToken)).State).Active is not { } active) return false;
            if (await OpenActiveAsync(slot, host, active, database, cancellationToken) is not { } engine) return false;
            return await EngineIndexSync.RunAsync(source, engine, database.ProjectId, null, cancellationToken) is not null;
        }
        finally
        {
            slot.Writing.Release();
        }
    }

    // ------------------------------------------------------------------ rebuild, switch, way back

    /// <summary>
    /// Builds a new index beside whatever is in use and compares it with the knowledge tables. Only when every check passes it becomes the
    /// candidate that <see cref="ConfirmAsync"/> can switch to. On any failure the new index is deleted; nothing else was touched.
    /// </summary>
    public async Task<IReadOnlyList<StorageValidationCheck>> RebuildAsync(ProjectDatabase database, Func<EngineIndexProgress, Task>? progress, Func<Task>? validating,
        CancellationToken cancellationToken)
    {
        using var lease = await pool.AcquireAsync(database, cancellationToken);
        var (source, host) = Parts(lease.Store);
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, slot.Closing.Token);
        var token = linked.Token;
        await slot.Writing.WaitAsync(token);
        try
        {
            await DropUnusedAsync(source, host, database, token);
            var build = EngineIndexBuild.New();
            IndexStoreBase? engine = null;
            try
            {
                await host.PrepareEngineBuildAsync(build, token);
                engine = host.CreateEngineStore(build);
                var info = await engine.OpenAsync(StoreOpenMode.ReadWrite, StoreUpgradePolicy.AllowUpgrades, token);
                if (await EngineIndexSync.RunAsync(source, engine, database.ProjectId, progress, token) is null)
                    throw new InvalidOperationException(ServiceMessages.EngineIndexKeptChanging);
                if (validating is not null) await validating();
                var checks = await EngineIndexValidation.RunAsync(lease.Store, source, engine, database.ProjectId, token);
                if (checks.Any(c => !c.Passed)) throw new EngineIndexValidationException(checks);
                await DisposeQuietlyAsync(engine);
                engine = null;
                var state = EngineIndexState.Parse((await source.GetIndexHeadAsync(token)).State);
                await SaveAsync(lease.Store, database, state with { Candidate = new EngineIndexBuildState(build, info.InstanceId!, time.GetUtcNow()) }, token);
                await DropUnusedAsync(source, host, database, CancellationToken.None);
                return checks;
            }
            catch
            {
                if (engine is not null) await DisposeQuietlyAsync(engine);
                await DropQuietlyAsync(host, build, database);
                throw;
            }
        }
        finally
        {
            slot.Writing.Release();
        }
    }

    /// <summary>
    /// The switch: brings the candidate up to date, compares it once more and lets searches use it. The knowledge tables stay as they are.
    /// </summary>
    public async Task<EngineIndexBuildState> ConfirmAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        using var lease = await pool.AcquireAsync(database, cancellationToken);
        var (source, host) = Parts(lease.Store);
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        await slot.Writing.WaitAsync(cancellationToken);
        try
        {
            if (EngineIndexState.Parse((await source.GetIndexHeadAsync(cancellationToken)).State).Candidate is not { } candidate)
                throw new InvalidOperationException(ServiceMessages.EngineIndexNothingToConfirm);
            await using (var engine = await OpenBuildAsync(host, candidate, cancellationToken))
            {
                if (await EngineIndexSync.RunAsync(source, engine, database.ProjectId, null, cancellationToken) is null)
                    throw new InvalidOperationException(ServiceMessages.EngineIndexKeptChanging);
                var checks = await EngineIndexValidation.RunAsync(lease.Store, source, engine, database.ProjectId, cancellationToken);
                if (checks.Any(c => !c.Passed)) throw new EngineIndexValidationException(checks);
            }
            var active = candidate with { ConfirmedAt = time.GetUtcNow() };
            await SaveAsync(lease.Store, database, new EngineIndexState(active, null), cancellationToken);
            // The next search opens the new build; the previous one goes.
            await CloseOpenAsync(slot);
            await DropUnusedAsync(source, host, database, CancellationToken.None);
            return active;
        }
        finally
        {
            slot.Writing.Release();
        }
    }

    /// <summary>The way back: searches use the knowledge tables again at once, and every engine index of the project is deleted. False when there was none.</summary>
    public async Task<bool> RevertAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        using var lease = await pool.AcquireAsync(database, cancellationToken);
        var (source, host) = Parts(lease.Store);
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        await slot.Writing.WaitAsync(cancellationToken);
        try
        {
            var state = EngineIndexState.Parse((await source.GetIndexHeadAsync(cancellationToken)).State);
            if (state != EngineIndexState.None) await SaveAsync(lease.Store, database, EngineIndexState.None, cancellationToken);
            await CloseOpenAsync(slot);
            await DropUnusedAsync(source, host, database, CancellationToken.None);
            return state != EngineIndexState.None;
        }
        finally
        {
            slot.Writing.Release();
        }
    }

    /// <summary>Deletes what an interrupted rebuild left behind.</summary>
    public async Task DropUnusedAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        using var lease = await pool.AcquireAsync(database, cancellationToken);
        if (lease.Store is not IKnowledgeIndexSource source || lease.Store is not IEngineIndexHost host) return;
        var slot = slots.GetOrAdd(database.Id, _ => new Slot());
        await slot.Writing.WaitAsync(cancellationToken);
        try
        {
            await DropUnusedAsync(source, host, database, cancellationToken);
        }
        finally
        {
            slot.Writing.Release();
        }
    }

    private async Task DropUnusedAsync(IKnowledgeIndexSource source, IEngineIndexHost host, ProjectDatabase database, CancellationToken cancellationToken)
    {
        var state = EngineIndexState.Parse((await source.GetIndexHeadAsync(cancellationToken)).State);
        foreach (var build in await host.ListEngineBuildsAsync(cancellationToken))
            if (!state.Uses(build)) await DropQuietlyAsync(host, build, database);
    }

    private async Task DropQuietlyAsync(IEngineIndexHost host, string build, ProjectDatabase database)
    {
        try
        {
            if (await host.DropEngineBuildAsync(build, CancellationToken.None)) return;
            logger.LogWarning("The search index {Build} of project {Project} is still in use; it is deleted with the next rebuild", build, LogText.OneLine(database.ProjectId));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Deleting the search index {Build} of project {Project} failed; it is deleted with the next rebuild", build, LogText.OneLine(database.ProjectId));
        }
    }

    /// <summary>What a project database has, for the status view.</summary>
    public async Task<EngineIndexDetails> DescribeAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        using var lease = await pool.AcquireAsync(database, cancellationToken);
        var (source, host) = Parts(lease.Store);
        var head = await source.GetIndexHeadAsync(cancellationToken);
        var state = EngineIndexState.Parse(head.State);
        return new EngineIndexDetails(await DescribeAsync(host, state.Active, head, database, cancellationToken), await DescribeAsync(host, state.Candidate, head, database, cancellationToken));
    }

    private async Task<EngineIndexBuildDetails?> DescribeAsync(IEngineIndexHost host, EngineIndexBuildState? state, KnowledgeIndexHead head, ProjectDatabase database,
        CancellationToken cancellationToken)
    {
        if (state is null) return null;
        try
        {
            await using var engine = await OpenBuildAsync(host, state, cancellationToken);
            var statistics = await engine.GetStatisticsAsync(database.ProjectId, cancellationToken);
            var current = await engine.GetMetaAsync(EngineIndexSync.VersionKey, cancellationToken) == head.Version;
            return new EngineIndexBuildDetails(state, true, current, statistics.Documents, statistics.Chunks, statistics.Vectors ?? 0, statistics.SizeBytes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "The search index {Build} of project {Project} cannot be read", state.Build, LogText.OneLine(database.ProjectId));
            return new EngineIndexBuildDetails(state, false, false, 0, 0, 0, null);
        }
    }

    private static (IKnowledgeIndexSource Source, IEngineIndexHost Host) Parts(IKnowledgeStore store) =>
        (store as IKnowledgeIndexSource ?? throw new NotSupportedException("The knowledge store cannot feed a search index."),
            store as IEngineIndexHost ?? throw new NotSupportedException("The knowledge store cannot hold a search index."));

    private static Task SaveAsync(IKnowledgeStore store, ProjectDatabase database, EngineIndexState state, CancellationToken cancellationToken) =>
        store.SetMetaAsync(database.ProjectId, KnowledgeIndexMeta.State, state == EngineIndexState.None ? "" : state.Serialize(), cancellationToken);

    // ------------------------------------------------------------------ closing

    private async Task CloseAsync(Guid storageId)
    {
        if (!slots.TryRemove(storageId, out var slot)) return;
        await slot.Closing.CancelAsync();
        await CloseOpenAsync(slot);
    }

    private static async Task CloseOpenAsync(Slot slot)
    {
        await slot.Opening.WaitAsync();
        try
        {
            if (slot.Open is not { } open) return;
            slot.Open = null;
            // A search that still runs on it fails and is answered by the knowledge tables.
            await DisposeQuietlyAsync(open.Store);
        }
        finally
        {
            slot.Opening.Release();
        }
    }

    private static async Task DisposeQuietlyAsync(IndexStoreBase engine)
    {
        try
        {
            await engine.DisposeAsync();
        }
        catch (Exception)
        {
            // Closed while a read still ran.
        }
    }

    private void Trim()
    {
        var memory = GC.GetGCMemoryInfo();
        var pressure = memory.HighMemoryLoadThresholdBytes > 0 && memory.MemoryLoadBytes >= memory.HighMemoryLoadThresholdBytes;
        foreach (var slot in slots.Values)
        {
            if (slot.Open is not { } open) continue;
            try
            {
                open.Host.TrimEngineStore(open.Store, pressure);
            }
            catch (ObjectDisposedException)
            {
                // Closed at the same moment.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await trimmer.DisposeAsync();
        foreach (var id in slots.Keys) await CloseAsync(id);
    }
}

/// <param name="Usable">False when the index is missing or was written by another engine version: it must be rebuilt.</param>
/// <param name="Current">Whether it has the version of the knowledge tables, so that searches use it.</param>
public sealed record EngineIndexBuildDetails(EngineIndexBuildState State, bool Usable, bool Current, long Documents, long Chunks, long Vectors, long? SizeBytes);

public sealed record EngineIndexDetails(EngineIndexBuildDetails? Active, EngineIndexBuildDetails? Candidate);
