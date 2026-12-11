// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Events;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The manifest generations index runs are reading (<see cref="IClientSyncPins"/>): a scan of a synced folder pins the generation it listed
/// until the project's run ends, so the cleanup keeps that generation's manifest and content while newer commits arrive. Pins live in memory
/// (a restart ends every run) and expire after <see cref="MaxAge"/> as a safety net.
/// </summary>
public sealed class ClientSyncGenerationPins(TimeProvider time) : IClientSyncPins, IDomainEventHandler<IndexRunCompleted>
{
    /// <summary>A pin older than this is ignored (a run that never reported its end).</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(2);

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<(Guid SourceId, long Generation), DateTimeOffset>> byProject = new(StringComparer.Ordinal);

    /// <summary>Pins <paramref name="generation"/> of <paramref name="sourceId"/> for the running index run of <paramref name="projectId"/>.</summary>
    public void Pin(string projectId, Guid sourceId, long generation) =>
        byProject.GetOrAdd(projectId, _ => new())[(sourceId, generation)] = time.GetUtcNow();

    /// <summary>Releases every pin of the project's run.</summary>
    public void Release(string projectId) => byProject.TryRemove(projectId, out _);

    public Task<IReadOnlyCollection<(Guid SourceId, long Generation)>> PinnedAsync(CancellationToken cancellationToken)
    {
        var cutoff = time.GetUtcNow() - MaxAge;
        IReadOnlyCollection<(Guid, long)> pinned = byProject.Values.SelectMany(p => p).Where(p => p.Value > cutoff).Select(p => p.Key).Distinct().ToList();
        return Task.FromResult(pinned);
    }

    public Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        Release(domainEvent.Run.ProjectId);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Reads the folders a client agent syncs (<see cref="GitMode.ClientSync"/>) from the owner's content store, so the indexing pipeline, search,
/// MCP and chat work for personal projects exactly as for any project. A scan lists the folder's current manifest generation (pinned for the
/// run) with the content hash as the change token, so unchanged files are skipped and renames move no data; reads stream the stored blob. The
/// folder must belong to a personal project whose owner owns the synced folder; nothing is ever read from a server path.
/// </summary>
public sealed class ClientSyncConnector(IServiceScopeFactory scopes, ClientBlobStore store, ClientSyncGenerationPins pins) : ISourceConnector
{
    public const string ConnectorId = "client-sync";

    /// <summary>Above every built-in connector: a synced folder is only ever read from the content store.</summary>
    public const int ConnectorPriority = 1000;

    private readonly ConcurrentDictionary<Guid, string> owners = new();

    public string Id => ConnectorId;
    public string DisplayName => "Client agent";
    public int Priority => ConnectorPriority;

    public bool CanHandle(SourceFolder folder) => folder is { GitMode: GitMode.ClientSync };

    public async Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(options);
        var source = await SourceAsync(folder, cancellationToken);
        var revision = new SourceRevision(false, null, null, false, null, null, null, false);
        if (source.Generation == 0) return new SourceSnapshot(revision, [], []);
        pins.Pin(folder.ProjectId, source.FolderId, source.Generation);
        // A manifest that cannot be read fails the scan: the pipeline keeps the folder's index as it is (never deletes on a failed scan).
        var manifest = store.ReadManifest(source.OwnerUserId, source.FolderId, source.Generation)
                       ?? throw new IOException("The synced folder's current file list is missing on the server; the client agent sends it again.");
        var entries = new List<SourceEntry>(manifest.Count);
        var skipped = new List<SkippedSourceEntry>();
        foreach (var entry in manifest)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (InExcludedDirectory(entry.Path, options) || !options.IsIncluded(entry.Path)) continue;
            if (entry.Size > options.MaxFileSizeBytes)
            {
                skipped.Add(new SkippedSourceEntry(entry.Path, entry.Size, SkippedSourceEntry.TooLarge));
                continue;
            }
            DateTimeOffset? modified = entry.Modified > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(Math.Min(entry.Modified, 253_402_300_799_999)) : null;
            entries.Add(new SourceEntry(entry.Path, entry.Size, modified, entry.Hash, false));
        }
        return new SourceSnapshot(revision, entries, []) { Skipped = skipped };
    }

    public async Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = await OpenReadAsync(folder, entry, cancellationToken);
        using var buffer = new MemoryStream(entry.SizeBytes is > 0 and < int.MaxValue ? (int)entry.SizeBytes : 0);
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    public async Task<Stream> OpenReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(entry);
        if (!Core.ClientAgents.ClientAgentProtocol.IsContentHash(entry.ChangeToken))
            throw new InvalidOperationException("A file of a synced folder is read by its content hash.");
        if (!owners.TryGetValue(folder.Id, out var owner)) owner = (await SourceAsync(folder, cancellationToken)).OwnerUserId;
        return store.OpenRead(owner, entry.ChangeToken!)
               ?? throw new FileNotFoundException("The content of this file is missing on the server; the client agent uploads it again.", entry.RelativePath);
    }

    /// <summary>The synced folder of <paramref name="folder"/>: it must belong to the folder's personal project and to that project's owner.</summary>
    private async Task<ClientSource> SourceAsync(SourceFolder folder, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
        var source = await db.ClientSources.AsNoTracking().FirstOrDefaultAsync(s => s.FolderId == folder.Id, cancellationToken);
        var owner = source is null ? null
            : await db.PersonalProjects.AsNoTracking().Where(p => p.ProjectId == source.ProjectId).Select(p => p.OwnerUserId).FirstOrDefaultAsync(cancellationToken);
        if (source is null || !string.Equals(source.ProjectId, folder.ProjectId, StringComparison.Ordinal)
                           || !string.Equals(owner, source.OwnerUserId, StringComparison.Ordinal))
            throw new InvalidOperationException("The folder is not a folder synced by the client agent into this personal project.");
        owners[folder.Id] = source.OwnerUserId;
        return source;
    }

    private static bool InExcludedDirectory(string path, SourceScanOptions options)
    {
        for (var slash = path.IndexOf('/'); slash > 0; slash = path.IndexOf('/', slash + 1))
            if (options.IsDirectoryExcluded(path[..slash])) return true;
        return false;
    }
}
