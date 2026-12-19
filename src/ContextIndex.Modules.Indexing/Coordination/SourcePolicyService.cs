// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// Administrator view of the server's source policy (<c>ContextIndex:AllowedSourceRoots</c>, denied data directory,
/// allowed remote hosts): the effective policy, every registered folder that violates it (with the latest indexing
/// diagnostic that reported it) and the configuration that fixes them, plus live validation of a single path.
/// </summary>
public sealed class SourcePolicyService(IProjectsDb projects, IIndexingDb indexing, SourcePathPolicy? pathPolicy = null, SourceFolderBrowser? folderBrowser = null)
{
    /// <summary>Diagnostic component of the indexing errors written for folders rejected by the policy.</summary>
    public const string DiagnosticComponent = "source-policy";

    private readonly SourcePathPolicy policy = pathPolicy ?? SourcePathPolicy.Unrestricted;

    public async Task<SourcePolicyReport> GetReportAsync(AccessScope scope, CancellationToken cancellationToken = default)
    {
        RequireAdministrator(scope);
        var all = await projects.Projects.AsNoTracking().Include(p => p.Folders).OrderBy(p => p.Id).ToListAsync(cancellationToken);
        // Personal projects of other users (client agent) are not listed: their folders are synced, not server locations, and their names are private.
        var folders = all.Where(p => !scope.IsHidden(p.Id)).SelectMany(p => p.Folders.Where(f => f.GitMode != GitMode.ClientSync).Select(f => (Project: p, Folder: f))).ToList();
        var rejected = folders.Where(f => policy.CheckFolder(f.Folder) is not null).Select(f => (Guid?)f.Folder.Id).ToList();
        var lastReported = new Dictionary<Guid, DateTimeOffset>();
        if (rejected.Count > 0)
        {
            var diagnostics = await indexing.IndexDiagnostics.AsNoTracking()
                .Where(d => d.Component == DiagnosticComponent && rejected.Contains(d.SourceId))
                .Select(d => new { d.SourceId, d.CreatedAt }).ToListAsync(cancellationToken);
            foreach (var group in diagnostics.GroupBy(d => d.SourceId!.Value))
                lastReported[group.Key] = group.Max(d => d.CreatedAt);
        }
        return SourcePolicyReport.Build(policy, folders, lastReported);
    }

    /// <summary>
    /// Live validation of a folder location as an administrator types it: the policy check plus existence. Returns null
    /// when the folder would be accepted.
    /// </summary>
    public SourcePathViolation? CheckPath(AccessScope scope, string? path, GitMode gitMode = GitMode.Auto, string? remoteUrl = null)
    {
        RequireAdministrator(scope);
        return gitMode == GitMode.RemoteMirror ? policy.CheckRemote(remoteUrl) : policy.CheckExisting(path);
    }

    /// <summary>
    /// The folders an administrator may choose as source folders, one level at a time (the Browse button of the folder fields): folder names
    /// only, within what the source policy allows (see <see cref="SourceFolderBrowser"/>). Only administrators may create projects or change
    /// folder locations, so only they may list folders; read-only API keys may not.
    /// </summary>
    public FolderListing BrowseFolders(AccessScope scope, string? path)
    {
        RequireAdministrator(scope);
        if (scope.IsReadOnlyApiKey) throw new AccessDeniedException("Read-only API keys cannot list the folders of the server.");
        return (folderBrowser ?? new SourceFolderBrowser(policy)).List(path);
    }

    /// <summary>The server path of a location: a host path inside a folder mounted from the Docker host becomes its container path.</summary>
    public string ToServerPath(string path) => policy.ToServerPath(path);

    /// <summary>The host path of a server path inside a folder mounted from the Docker host (null otherwise).</summary>
    public string? ToHostPath(string serverPath) => policy.ToHostPath(serverPath);

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Only administrators can view the source policy.");
    }
}
