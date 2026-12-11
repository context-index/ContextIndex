// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Infrastructure.Git;

public sealed class IndexedRepositoryStore(ExtensionStateStore settings, GitClient git)
{
    private static string Key(SourceFolder folder) => "indexed-repository." + folder.Id.ToString("N");

    public async Task<IndexedRepository?> GetAsync(SourceFolder folder, CancellationToken ct)
    {
        var saved = await settings.GetAsync<IndexedRepository>(Key(folder), ct);
        return saved.FolderKey == IndexedRepository.Digest(folder.Path) ? saved : null;
    }

    internal async Task RecordAsync(SourceFolder folder, string? root, CancellationToken ct)
    {
        if (folder.GitMode == GitMode.RemoteMirror) return;
        if (root is null)
        {
            var top = await git.RunAsync(folder.Path, ["rev-parse", "--show-toplevel"], TimeSpan.FromSeconds(5), ct);
            if (!top.Success) return;
            root = top.Text.Trim();
        }
        var prefix = Path.GetRelativePath(root, folder.Path).Replace('\\', '/');
        var remote = await git.RunAsync(folder.Path, ["config", "--get", "remote.origin.url"], TimeSpan.FromSeconds(5), ct);
        var repository = new IndexedRepository
        {
            FolderKey = IndexedRepository.Digest(folder.Path), Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(root)),
            Prefix = prefix == "." ? "" : prefix, OriginKey = remote.Success ? IndexedRepository.Origin(remote.Text) : null,
        };
        if (await this.GetAsync(folder, ct) != repository)
            await settings.UpdateAsync<IndexedRepository>(Key(folder), "indexer", _ => repository, ct);
    }
}
