// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// Git-aware sync: the server's copy of a company repository supplies the content of files a working copy has unchanged, so the agent uploads
/// only what differs. Hosts with Git provide it (the web host); without it every missing content is uploaded.
/// </summary>
public interface IClientGitBase
{
    /// <summary>
    /// Finds a company project folder whose repository has the Git remote <paramref name="gitRemote"/> and that <paramref name="ownerUserId"/>
    /// can read, picks the first of <paramref name="commits"/> on the folder's indexed branch (else the branch's tip), and hands every
    /// <paramref name="wanted"/> file that the folder would index and whose content at that commit has the entry's hash to
    /// <paramref name="store"/> (content verified, at most <paramref name="maxBytes"/>). Returns how many were stored; never throws for Git
    /// problems (nothing is seeded then).
    /// </summary>
    Task<int> SeedAsync(string ownerUserId, string gitRemote, IReadOnlyList<string> commits, IReadOnlyList<ClientManifestEntry> wanted, long maxBytes,
        Func<string, byte[], Task<bool>> store, CancellationToken cancellationToken);
}
