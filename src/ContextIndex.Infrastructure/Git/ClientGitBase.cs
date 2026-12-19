// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Git;

/// <summary>
/// Git-aware sync from the server's bare mirrors (<see cref="GitMode.RemoteMirror"/> folders). The privacy boundary: a content is taken only
/// from a company project the owner can read right now, only for a path that project's folder indexes (its extensions, exclusions,
/// sensitive files and size limit), only from a commit on the folder's indexed branch (the agent's base commit when it is an ancestor of
/// the branch, else the branch's tip), and only when its SHA-256 is the one the agent reported. So nothing reaches a personal area that the
/// owner could not read in the company project, and a client that knows only a path cannot pull anything: it needs the content's hash.
/// Text files checked out with CRLF line endings match their LF blob too.
/// </summary>
public sealed class ClientGitBase(
    GitClient git,
    IDataPaths paths,
    IProjectsDb projects,
    AccessScopeResolver scopes,
    ISettingsStore settings,
    ILogger<ClientGitBase> logger) : IClientGitBase
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    /// <summary>Larger contents are uploaded by the agent (the blob reader holds a content in memory).</summary>
    // ponytail: in-memory blobs up to the streaming threshold; stream larger ones if big repositories need it.
    private static readonly long MaxSeedBytes = FileSizeLimits.StreamingThresholdBytes;

    public async Task<int> SeedAsync(string ownerUserId, string gitRemote, IReadOnlyList<string> commits, IReadOnlyList<ClientManifestEntry> wanted,
        long maxBytes, Func<string, byte[], Task<bool>> store, CancellationToken cancellationToken)
    {
        if (!git.IsAvailable || wanted.Count == 0 || IndexedRepository.Origin(gitRemote) is not { } origin) return 0;
        try
        {
            var scope = await scopes.ResolveUserAsync(ownerUserId, cancellationToken);
            if (scope is null) return 0;
            var candidates = await projects.SourceFolders.AsNoTracking()
                .Where(f => f.Enabled && f.GitMode == GitMode.RemoteMirror && f.RemoteUrl != null && f.GitRef != null)
                .ToListAsync(cancellationToken);
            foreach (var folder in candidates.Where(f => IndexedRepository.Origin(f.RemoteUrl) == origin && scope.CanRead(f.ProjectId)))
            {
                var mirror = GitRefConnector.MirrorPath(paths.GitMirrorsDirectory, folder.Id, folder.RemoteUrl!);
                if (!Directory.Exists(mirror) || !ProjectValidation.IsSafeRef(folder.GitRef!)) continue;
                var commit = await BaseCommitAsync(mirror, folder.GitRef!, commits, cancellationToken);
                if (commit is null) continue;
                return await SeedFromAsync(folder, mirror, commit, wanted, maxBytes, store, cancellationToken);
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            logger.LogWarning("Git-aware sync found no content in the company repository: {Message}", GitRefConnector.Redact(ex.Message));
            return 0;
        }
    }

    /// <summary>The first of the agent's commits on the indexed branch, else the branch's tip; null when the mirror lacks the branch.</summary>
    private async Task<string?> BaseCommitAsync(string mirror, string gitRef, IReadOnlyList<string> commits, CancellationToken cancellationToken)
    {
        var tip = await git.RunBareAsync(mirror, ["rev-parse", "-q", "--verify", gitRef + "^{commit}"], Timeout, cancellationToken);
        if (!tip.Success) return null;
        var tipId = tip.Text.Trim();
        foreach (var commit in commits.Where(ClientAgentProtocol.IsCommitId))
        {
            if (commit == tipId) return commit;
            // Exit 0: an ancestor; 1: not one; 128: an unknown commit.
            if ((await git.RunBareAsync(mirror, ["merge-base", "--is-ancestor", commit, tipId], Timeout, cancellationToken)).Success) return commit;
        }
        return tipId;
    }

    private async Task<int> SeedFromAsync(SourceFolder folder, string mirror, string commit, IReadOnlyList<ClientManifestEntry> wanted, long maxBytes,
        Func<string, byte[], Task<bool>> store, CancellationToken cancellationToken)
    {
        var system = await settings.GetAsync(cancellationToken);
        var projectKb = await projects.Projects.AsNoTracking().Where(p => p.Id == folder.ProjectId).Select(p => p.MaxFileSizeKb).FirstOrDefaultAsync(cancellationToken);
        var limit = Math.Min(Math.Min(maxBytes, MaxSeedBytes), FileSizeLimits.ResolveBytes(folder.MaxFileSizeKb, projectKb, system.MaxFileSizeKb));
        var selection = FileSelectionRules.Create(folder, system);

        var list = await git.RunBareAsync(mirror, ["ls-tree", "-r", "-z", "-l", "--full-tree", commit], Timeout, cancellationToken);
        if (!list.Success) throw new IOException("git ls-tree failed: " + list.Error.Trim());
        var tree = new Dictionary<string, (string Blob, long Size)>(StringComparer.Ordinal);
        foreach (var record in GitClient.SplitNul(list.Output))
        {
            // "<mode> SP <type> SP <object> SP+ <size>\t<path>"
            var tab = record.IndexOf('\t');
            if (tab < 0) continue;
            var meta = record[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (meta.Length < 4 || meta[1] != "blob" || meta[0] == "120000" || !long.TryParse(meta[3], out var size)) continue;
            tree[record[(tab + 1)..]] = (meta[2], size);
        }

        var seeded = 0;
        using var reader = new GitBlobReader(["--git-dir", mirror], mirror);
        foreach (var entry in wanted)
        {
            if (!tree.TryGetValue(entry.Path, out var blob) || blob.Size > limit || entry.Size > limit) continue;
            // The same size, or larger by at most one byte per line (CRLF in the working copy, LF in the repository).
            if (entry.Size < blob.Size || entry.Size > blob.Size * 2) continue;
            if (!selection.IsIncluded(entry.Path)) continue;
            var directory = Path.GetDirectoryName(entry.Path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && selection.IsDirectoryExcluded(directory)) continue;
            var content = await reader.ReadBlobAsync(blob.Blob, cancellationToken);
            var match = Matching(content, entry);
            if (match is not null && await store(entry.Hash, match)) seeded++;
        }
        return seeded;
    }

    /// <summary>The content whose SHA-256 is the entry's: the blob itself, or the blob with CRLF line endings; null when neither is.</summary>
    internal static byte[]? Matching(byte[] blob, ClientManifestEntry entry)
    {
        if (blob.LongLength == entry.Size && Convert.ToHexStringLower(SHA256.HashData(blob)) == entry.Hash) return blob;
        if (Array.IndexOf(blob, (byte)'\r') >= 0) return null;
        var lines = blob.Count(b => b == (byte)'\n');
        if (lines == 0 || blob.LongLength + lines != entry.Size) return null;
        var crlf = new byte[blob.Length + lines];
        var at = 0;
        foreach (var b in blob)
        {
            if (b == (byte)'\n') crlf[at++] = (byte)'\r';
            crlf[at++] = b;
        }
        return Convert.ToHexStringLower(SHA256.HashData(crlf)) == entry.Hash ? crlf : null;
    }
}
