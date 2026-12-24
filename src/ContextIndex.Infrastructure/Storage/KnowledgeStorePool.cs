// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using System.Data.Common;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Resolves where project databases live and how to connect to them (connection strings never leave the server).</summary>
public sealed class ProjectDatabaseLocator(DataPaths paths, ContextIndexOptions options, IReadOnlyList<IDatabaseProviderModule> providers, IServiceScopeFactory scopeFactory)
{
    public string SqliteDirectory => string.IsNullOrWhiteSpace(options.Storage.SqliteDirectory)
        ? paths.ProjectDatabasesDirectory
        : Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.Storage.SqliteDirectory));

    public string SqliteFile(ProjectDatabase database) => Path.Combine(SqliteDirectory, Path.GetFileName(database.Location));

    public IDatabaseProviderModule Module(StorageProviderKind provider) =>
        providers.FirstOrDefault(p => p.Provider == (provider == StorageProviderKind.PostgreSql ? DatabaseProvider.PostgreSql : DatabaseProvider.Sqlite))
        ?? throw new ProjectStorageUnavailableException(ServiceMessages.Format(ServiceMessages.StorageProviderNotInBuild, provider));

    public bool IsAvailable(StorageProviderKind provider) =>
        providers.Any(p => p.Provider == (provider == StorageProviderKind.PostgreSql ? DatabaseProvider.PostgreSql : DatabaseProvider.Sqlite));

    /// <summary>Releases pooled connections for a local project file before deleting it.</summary>
    public void ReleaseSqliteConnections(string file) =>
        providers.FirstOrDefault(p => p.Provider == DatabaseProvider.Sqlite)?.ReleasePooledConnections(SqliteConnectionString(file));

    public static string SqliteConnectionString(string file) =>
        new DbConnectionStringBuilder { ["Data Source"] = file, ["Foreign Keys"] = "True" }.ConnectionString;

    /// <summary>Opens (does not initialize) the knowledge store of a project database.</summary>
    public async Task<IKnowledgeStore> CreateStoreAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        var module = Module(database.Provider);
        if (database.Provider == StorageProviderKind.Sqlite)
            return module.CreateKnowledgeStore(SqliteConnectionString(SqliteFile(database)), null, null);
        var (settings, driver) = await ConnectorAsync(database, cancellationToken);
        var runtime = driver.RuntimeConnectionString(settings, database.Location);
        var owner = settings.HasRuntimeRole ? driver.OwnerConnectionString(settings, database.Location) : null;
        return module.CreateKnowledgeStore(runtime, owner, Math.Clamp(options.Storage.PostgresMaxPoolSizePerDatabase, 1, 100));
    }

    public async Task<(ConnectorSettings Settings, IDatabaseServerConnector Driver)> ConnectorAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var connectors = scope.ServiceProvider.GetRequiredService<DatabaseConnectorService>();
        var settings = (database.ConnectorId is { } id ? await connectors.GetSettingsAsync(id, cancellationToken) : null)
                       ?? await connectors.GetSettingsAsync(ConnectorTypes.PostgreSql, cancellationToken)
                       ?? throw new ProjectStorageUnavailableException(
                           ServiceMessages.Format(ServiceMessages.StorageNoConnectorForProject, database.ProjectId),
                           database.ProjectId);
        return (settings, connectors.Driver(ConnectorTypes.PostgreSql));
    }
}

/// <summary>A borrowed project database; disposing it returns it to the pool.</summary>
public sealed class StoreLease : IDisposable
{
    private readonly KnowledgeStorePool.Entry entry;
    private int disposed;

    internal StoreLease(KnowledgeStorePool.Entry entry) => this.entry = entry;

    public IKnowledgeStore Store => entry.Store;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0) entry.Release();
    }
}

/// <param name="Connected">False when the idle server connections were closed (PostgreSQL connection budget).</param>
public sealed record OpenDatabaseInfo(Guid StorageId, string ProjectId, StorageProviderKind Provider, int Leases, DateTimeOffset LastUsed, bool Connected);

/// <summary>
/// Lazily opened project databases: a database is opened (and its schema checked once) on first use, shared by all callers,
/// closed after <see cref="ProjectStorageOptions.IdleCloseMinutes"/> without use, and the least recently used ones are closed
/// beyond <see cref="ProjectStorageOptions.MaxOpenDatabases"/>. Closing releases pooled connections, caches and the SQLite
/// in-memory vector snapshots, so inactive projects cost no resources. A database is never closed while it is leased.
/// </summary>
public sealed class KnowledgeStorePool : IAsyncDisposable
{
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, Entry> entries = [];
    private readonly ProjectDatabaseLocator locator;
    private readonly ProjectStorageOptions options;
    private readonly ILogger<KnowledgeStorePool> logger;
    private readonly TimeProvider time;
    private readonly ITimer sweeper;
    /// <summary>PostgreSQL project databases in use at the same time (each holds a bounded connection pool).</summary>
    private readonly SemaphoreSlim postgresSlots;
    /// <summary>Databases whose schema was checked by this process (re-opening after eviction skips the check).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> initialized = new();
    /// <summary>Whether this process may upgrade older knowledge schemas (web host) or only checks them (CLI, stdio MCP).</summary>
    private readonly KnowledgeSchemaPolicy schemaPolicy;
    private bool disposed;

    /// <summary>
    /// Called with the id of a database before (and, when leases were running, once more after) it is closed: what was opened beside it must let
    /// go of its files and connections (<see cref="EngineIndex.EngineIndexes"/>).
    /// </summary>
    internal Func<Guid, Task>? Closing { get; set; }

    public KnowledgeStorePool(ProjectDatabaseLocator locator, ContextIndexOptions options, ILogger<KnowledgeStorePool> logger, TimeProvider? time = null,
        KnowledgeSchemaPolicy? schemaPolicy = null)
    {
        this.locator = locator;
        this.schemaPolicy = schemaPolicy ?? KnowledgeSchemaPolicy.NoUpgrades;
        this.options = options.Storage;
        this.logger = logger;
        this.time = time ?? TimeProvider.System;
        sweeper = this.time.CreateTimer(_ => _ = SweepAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        postgresSlots = new SemaphoreSlim(PostgresLimit, PostgresLimit);
    }

    private readonly AsyncLocal<SqliteOperationLeases?> operation = new();

    internal IDisposable BeginOperation() => new SqliteOperationLeases(this.operation, Math.Max(1, this.options.MaxOpenDatabases));

    private int PostgresLimit => Math.Clamp(options.PostgresMaxOpenDatabases, 1, 1000);

    public int OpenCount
    {
        get
        {
            lock (gate) return entries.Count;
        }
    }

    public IReadOnlyList<OpenDatabaseInfo> Snapshot()
    {
        lock (gate)
            return entries.Values.Select(e => new OpenDatabaseInfo(e.Database.Id, e.Database.ProjectId, e.Database.Provider, e.Leases, e.LastUsed, !e.Parked)).ToList();
    }

    public async Task<StoreLease> AcquireAsync(ProjectDatabase database, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!entries.TryGetValue(database.Id, out entry!))
            {
                entry = new Entry(database, this);
                entries[database.Id] = entry;
            }
            entry.AddLease(time.GetUtcNow());
        }
        try
        {
            if (database.Provider == StorageProviderKind.PostgreSql) await entry.EnsureSlotAsync(postgresSlots, cancellationToken);
            await entry.EnsureOpenAsync(locator, initialized, schemaPolicy, cancellationToken);
            entry.Parked = false;
        }
        catch
        {
            entry.Release();
            lock (gate)
            {
                // A failed open is not cached: the next request retries (for example after a server outage).
                if (entry.Failed && entries.TryGetValue(database.Id, out var current) && ReferenceEquals(current, entry)) entries.Remove(database.Id);
            }
            throw;
        }
        await TrimAsync();
        if (database.Provider == StorageProviderKind.Sqlite)
            this.operation.Value?.Retain(entry);
        return new StoreLease(entry);
    }

    /// <summary>Closes a database (before it is moved, deleted or replaced). Waits for running leases up to the timeout.</summary>
    public async Task CloseAsync(Guid storageId, TimeSpan? wait = null)
    {
        Entry? entry;
        // An explicitly closed database (moved, deleted, replaced) is checked again when it is opened next time.
        initialized.TryRemove(storageId, out _);
        lock (gate)
        {
            if (!entries.Remove(storageId, out entry)) return;
        }
        // Background work of the database ends first; it holds a lease.
        if (entry.Leases > 0) await NotifyClosingAsync(storageId);
        var deadline = time.GetUtcNow() + (wait ?? TimeSpan.FromSeconds(30));
        while (entry.Leases > 0 && time.GetUtcNow() < deadline) await Task.Delay(50);
        await CloseEntryAsync(entry);
    }

    private async Task CloseEntryAsync(Entry entry)
    {
        await NotifyClosingAsync(entry.Database.Id);
        await entry.CloseAsync(logger);
    }

    private async Task NotifyClosingAsync(Guid storageId)
    {
        try
        {
            if (Closing is { } closing) await closing(storageId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Closing the search index of project database {Storage} failed", storageId);
        }
    }

    /// <summary>
    /// Closes every open database stored in the SQLite file <paramref name="file"/>, whatever its row (the storage cleanup removes files whose
    /// row was closed or is gone while the server may still hold them open). Waits for running leases up to the timeout.
    /// </summary>
    public async Task CloseFileAsync(string file, TimeSpan? wait = null)
    {
        var path = Path.GetFullPath(file);
        List<Guid> ids;
        lock (gate)
        {
            ids = entries.Values.Where(e => e.Database.Provider == StorageProviderKind.Sqlite &&
                                            string.Equals(Path.GetFullPath(locator.SqliteFile(e.Database)), path, SqliteDatabaseFiles.PathComparison))
                .Select(e => e.Database.Id).ToList();
        }
        foreach (var id in ids) await CloseAsync(id, wait);
    }

    /// <summary>Closes every open PostgreSQL database named <paramref name="database"/>, whatever its row (before the storage cleanup drops it).</summary>
    public async Task ClosePostgresDatabaseAsync(string database, TimeSpan? wait = null)
    {
        List<Guid> ids;
        lock (gate)
        {
            ids = entries.Values.Where(e => e.Database.Provider == StorageProviderKind.PostgreSql && string.Equals(e.Database.Location, database, StringComparison.Ordinal))
                .Select(e => e.Database.Id).ToList();
        }
        foreach (var id in ids) await CloseAsync(id, wait);
    }

    private async Task TrimAsync()
    {
        List<Entry> victims;
        List<Entry> parking;
        lock (gate)
        {
            var excess = entries.Count - Math.Max(1, options.MaxOpenDatabases);
            victims = excess <= 0 ? [] : entries.Values.Where(e => e.Leases == 0).OrderBy(e => e.LastUsed).Take(excess).ToList();
            foreach (var victim in victims) entries.Remove(victim.Database.Id);
            // PostgreSQL databases hold server connections: beyond the limit, the idle connections of idle databases are closed
            // (connection budget); the data source stays, so using the database again needs no re-initialization.
            var connected = entries.Values.Count(e => e.Database.Provider == StorageProviderKind.PostgreSql && !e.Parked);
            // Most recently used first: federated reads walk all project databases in the same order, and parking the least recently
            // used one would make every database of a large fan-out reconnect (cyclic access defeats LRU); this keeps a stable set connected.
            parking = connected <= PostgresLimit ? []
                : entries.Values.Where(e => e.Database.Provider == StorageProviderKind.PostgreSql && !e.Parked && e.Leases == 0)
                    .OrderByDescending(e => e.LastUsed).Take(connected - PostgresLimit).ToList();
            foreach (var entry in parking) entry.Parked = true;
        }
        foreach (var entry in parking) await entry.ParkAsync(logger);
        foreach (var victim in victims) await CloseEntryAsync(victim);
    }

    internal async Task SweepAsync()
    {
        List<Entry> idle;
        var cutoff = time.GetUtcNow() - TimeSpan.FromMinutes(Math.Max(1, options.IdleCloseMinutes));
        lock (gate)
        {
            if (disposed) return;
            idle = entries.Values.Where(e => e.Leases == 0 && e.LastUsed < cutoff).ToList();
            foreach (var entry in idle) entries.Remove(entry.Database.Id);
        }
        foreach (var entry in idle) await CloseEntryAsync(entry);
    }

    public async ValueTask DisposeAsync()
    {
        List<Entry> all;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            all = entries.Values.ToList();
            entries.Clear();
        }
        await sweeper.DisposeAsync();
        foreach (var entry in all) await CloseEntryAsync(entry);
    }

    internal sealed class Entry(ProjectDatabase database, KnowledgeStorePool pool)
    {
        private readonly SemaphoreSlim open = new(1, 1);
        private readonly SemaphoreSlim slotLock = new(1, 1);
        private IKnowledgeStore? store;
        private int leases;
        private bool holdsSlot;

        public ProjectDatabase Database { get; } = database;
        public DateTimeOffset LastUsed { get; private set; }
        public int Leases => Volatile.Read(ref leases);
        public bool Failed { get; private set; }
        /// <summary>Idle connections closed because of the PostgreSQL connection budget.</summary>
        public bool Parked { get; set; }

        public async Task ParkAsync(ILogger logger)
        {
            try
            {
                if (store is { } current) await current.ReleaseIdleConnectionsAsync();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Releasing idle connections of {Project} failed", Database.ProjectId);
            }
        }
        public IKnowledgeStore Store => store ?? throw new InvalidOperationException("The project database is not open.");

        public void AddLease(DateTimeOffset now)
        {
            this.RetainLease();
            LastUsed = now;
        }

        public void RetainLease() => Interlocked.Increment(ref this.leases);

        public void Release()
        {
            LastUsed = pool.time.GetUtcNow();
            if (Interlocked.Decrement(ref this.leases) != 0) return;
            if (this.Database.Provider == StorageProviderKind.Sqlite)
            {
                // A CLI in another process can remove this file as soon as the server becomes idle.
                (this.store as ILeasedSqliteStore)?.ClearConnectionPool();
                return;
            }
            slotLock.Wait();
            try
            {
                if (holdsSlot && Volatile.Read(ref leases) == 0)
                {
                    holdsSlot = false;
                    pool.postgresSlots.Release();
                }
            }
            finally
            {
                slotLock.Release();
            }
        }

        /// <summary>Takes one of the PostgreSQL slots while the database has leases (waits up to a minute, then reports it as busy).</summary>
        public async Task EnsureSlotAsync(SemaphoreSlim slots, CancellationToken cancellationToken)
        {
            await slotLock.WaitAsync(cancellationToken);
            try
            {
                if (holdsSlot) return;
                if (!await slots.WaitAsync(TimeSpan.FromMinutes(1), cancellationToken))
                    throw new ProjectStorageUnavailableException(
                        ServiceMessages.StoragePostgresBusy,
                        Database.ProjectId);
                holdsSlot = true;
            }
            finally
            {
                slotLock.Release();
            }
        }

        public async Task EnsureOpenAsync(ProjectDatabaseLocator locator, System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> initialized, KnowledgeSchemaPolicy policy,
            CancellationToken cancellationToken)
        {
            if (store is not null) return;
            await open.WaitAsync(cancellationToken);
            try
            {
                if (store is not null) return;
                var created = await locator.CreateStoreAsync(Database, cancellationToken);
                try
                {
                    // Idempotent schema check (creates missing objects, applies knowledge schema upgrades), once per process.
                    if (!initialized.ContainsKey(Database.Id))
                    {
                        try
                        {
                            await created.EnsureSchemaAsync(policy, cancellationToken);
                        }
                        catch (KnowledgeSchemaException ex)
                        {
                            // Newer or invalid schema, or an upgrade this process may not run: the project is unavailable, the database untouched.
                            throw new ProjectStorageUnavailableException(ex.Message, Database.ProjectId);
                        }
                        initialized.TryAdd(Database.Id, 0);
                    }
                }
                catch
                {
                    Failed = true;
                    await created.DisposeAsync();
                    throw;
                }
                if (created is ILeasedSqliteStore sqlite) sqlite.TrackLeases(() => this.Leases > 0);
                this.store = created;
            }
            finally
            {
                open.Release();
            }
        }

        public async Task CloseAsync(ILogger logger)
        {
            var current = Interlocked.Exchange(ref store, null);
            if (current is null) return;
            try
            {
                await current.DisposeAsync();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Closing the knowledge database of {Project} failed", Database.ProjectId);
            }
        }
    }
}
