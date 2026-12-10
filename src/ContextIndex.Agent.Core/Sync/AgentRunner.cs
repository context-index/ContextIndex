// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.State;

namespace ContextIndex.Agent.Sync;

/// <summary>
/// The foreground loop of <c>contextindex-agent run</c>: watches every synced folder, syncs a folder after its changes settle (debounce),
/// rescans everything periodically (the safety net behind the watchers; after a watcher overflow or an inotify limit the folder falls back to
/// rescans), sends a heartbeat handshake, and backs off exponentially while the server is unreachable or busy. Offline changes simply
/// accumulate: the next successful sync sends the difference. A refused device (401/403) ends the loop with exit code 4.
/// </summary>
public sealed class AgentRunner : IDisposable
{
    private static readonly TimeSpan FallbackRescan = TimeSpan.FromMinutes(5);
    /// <summary>How often the loop looks for folders added, removed, paused or resumed by other commands while it runs.</summary>
    private static readonly TimeSpan FolderCheck = TimeSpan.FromSeconds(5);
    private readonly AgentWorkspace workspace;
    private readonly SyncEngine engine;
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> dirty = new();
    private readonly ConcurrentDictionary<Guid, bool> overflowed = new();
    private readonly Dictionary<Guid, FileSystemWatcher> watchers = [];
    private readonly TimeProvider time;

    public AgentRunner(AgentWorkspace workspace, SyncEngine engine, TimeProvider? time = null)
    {
        this.workspace = workspace;
        this.engine = engine;
        this.time = time ?? TimeProvider.System;
    }

    /// <summary>How often the loop looks for work.</summary>
    public TimeSpan Tick { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Raised after each folder sync (tests, status lines).</summary>
    public event Action<RootSyncResult>? Synced;

    /// <summary>Runs until cancelled; returns the exit code.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = workspace.Settings.Settings;
        var debounce = TimeSpan.FromSeconds(settings.DebounceSeconds);
        var heartbeat = TimeSpan.FromMinutes(settings.HeartbeatMinutes);
        var rescan = TimeSpan.FromMinutes(settings.RescanMinutes);
        var backoff = new Backoff(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(15));
        var nextHello = DateTimeOffset.MinValue;
        var nextRescan = time.GetUtcNow() + rescan;
        var nextFallback = time.GetUtcNow() + FallbackRescan;
        var notBefore = DateTimeOffset.MinValue;
        var nextFolderCheck = time.GetUtcNow() + FolderCheck;
        var known = new Dictionary<Guid, bool>();
        foreach (var root in workspace.State.ListRoots())
        {
            dirty[root.RootId] = DateTimeOffset.MinValue;
            known[root.RootId] = root.Paused;
        }
        workspace.Log.Info($"Agent {AgentVersion.Current} running: {dirty.Count} folder(s), debounce {settings.DebounceSeconds} s, rescan every {settings.RescanMinutes} min.");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var now = time.GetUtcNow();
                if (now >= notBefore)
                {
                    try
                    {
                        if (now >= nextHello)
                        {
                            await engine.HelloAsync(cancellationToken);
                            nextHello = now + heartbeat;
                            RefreshWatchers();
                        }
                        if (now >= nextFolderCheck)
                        {
                            nextFolderCheck = now + FolderCheck;
                            if (CheckFolders(known)) RefreshWatchers();
                        }
                        if (now >= nextRescan)
                        {
                            foreach (var root in workspace.State.ListRoots()) dirty[root.RootId] = DateTimeOffset.MinValue;
                            nextRescan = now + rescan;
                        }
                        if (now >= nextFallback)
                        {
                            foreach (var id in overflowed.Keys) dirty[id] = DateTimeOffset.MinValue;
                            nextFallback = now + FallbackRescan;
                        }
                        foreach (var (rootId, changedAt) in dirty.ToArray())
                        {
                            if (now - changedAt < debounce) continue;
                            dirty.TryRemove(rootId, out _);
                            await SyncOneAsync(rootId, cancellationToken);
                        }
                        backoff.Reset();
                    }
                    catch (AgentApiException ex) when (ex.ExitCode == AgentExitCodes.Forbidden)
                    {
                        workspace.Log.Error(ex.Message);
                        return AgentExitCodes.Forbidden;
                    }
                    catch (AgentApiException ex) when (ex.IsTransient)
                    {
                        var wait = backoff.Next(ex.RetryAfter);
                        notBefore = time.GetUtcNow() + wait;
                        workspace.Log.Warn($"{ex.Message} Next attempt in {Math.Ceiling(wait.TotalSeconds)} s; changes are kept until then.");
                        foreach (var root in workspace.State.ListRoots()) dirty.TryAdd(root.RootId, DateTimeOffset.MinValue);
                    }
                }
                await Task.Delay(Tick, time, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        workspace.Log.Info("Agent stopped.");
        return AgentExitCodes.Success;
    }

    private async Task SyncOneAsync(Guid rootId, CancellationToken cancellationToken)
    {
        try
        {
            var result = await engine.SyncRootAsync(rootId, full: false, cancellationToken);
            Synced?.Invoke(result);
        }
        catch (AgentApiException ex) when (ex.ExitCode == AgentExitCodes.Forbidden || ex.IsTransient)
        {
            dirty.TryAdd(rootId, DateTimeOffset.MinValue);
            throw;
        }
        catch (AgentException)
        {
            // Logged by the engine; the folder's state says why (taken over, missing, rejected). Other folders go on.
        }
    }

    /// <summary>
    /// Compares the synced folders with <paramref name="known"/> (folder → paused): a folder added or resumed by <c>add</c> or <c>resume</c>
    /// while the loop runs is synced at once. True when anything changed (the watchers need a refresh).
    /// </summary>
    private bool CheckFolders(Dictionary<Guid, bool> known)
    {
        var current = workspace.State.ListRoots().ToDictionary(r => r.RootId, r => r.Paused);
        var changed = current.Count != known.Count;
        foreach (var (id, paused) in current)
        {
            if (known.TryGetValue(id, out var wasPaused) && wasPaused == paused) continue;
            changed = true;
            if (!paused) dirty[id] = DateTimeOffset.MinValue;
        }
        if (!changed) return false;
        known.Clear();
        foreach (var (id, paused) in current) known[id] = paused;
        return true;
    }

    /// <summary>Creates watchers for new folders and drops those of removed or paused folders.</summary>
    private void RefreshWatchers()
    {
        var roots = workspace.State.ListRoots().Where(r => !r.Paused && r.State is not (AgentRootStates.TakenOver or AgentRootStates.Missing))
            .ToDictionary(r => r.RootId);
        foreach (var id in watchers.Keys.Where(id => !roots.ContainsKey(id)).ToList())
        {
            watchers[id].Dispose();
            watchers.Remove(id);
        }
        foreach (var root in roots.Values.Where(r => !watchers.ContainsKey(r.RootId)))
        {
            try
            {
                var watcher = new FileSystemWatcher(root.LocalPath)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = 64 * 1024,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                };
                var id = root.RootId;
                FileSystemEventHandler changed = (_, e) => Touch(id, e.FullPath, root.LocalPath);
                watcher.Changed += changed;
                watcher.Created += changed;
                watcher.Deleted += changed;
                watcher.Renamed += (_, e) => Touch(id, e.FullPath, root.LocalPath);
                watcher.Error += (_, e) =>
                {
                    // Buffer overflow or the inotify watch limit: the folder is rescanned periodically instead.
                    overflowed[id] = true;
                    dirty[id] = time.GetUtcNow();
                    workspace.Log.Warn($"Watching {root.LocalPath} failed ({e.GetException().Message}); it is rescanned every {FallbackRescan.TotalMinutes} minutes.");
                };
                watcher.EnableRaisingEvents = true;
                watchers[root.RootId] = watcher;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException or UnauthorizedAccessException)
            {
                overflowed[root.RootId] = true;
                workspace.Log.Warn($"Cannot watch {root.LocalPath} ({ex.Message}); it is rescanned every {FallbackRescan.TotalMinutes} minutes.");
            }
        }
    }

    private void Touch(Guid rootId, string fullPath, string rootPath)
    {
        // Git's own bookkeeping changes constantly and is never synced.
        var relative = Path.GetRelativePath(rootPath, fullPath).Replace('\\', '/');
        if (relative == ".git" || relative.StartsWith(".git/", StringComparison.Ordinal) || relative.Contains("/.git/", StringComparison.Ordinal)) return;
        dirty[rootId] = time.GetUtcNow();
    }

    public void Dispose()
    {
        foreach (var watcher in watchers.Values) watcher.Dispose();
        watchers.Clear();
    }
}
