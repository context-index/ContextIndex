// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>
/// Removes server paths from texts shown to callers who may not see them (project readers) and from exports: registered
/// source folder roots become <c>&lt;project/folder&gt;</c>, the data directory <c>&lt;data&gt;</c>, home and temporary
/// directories <c>&lt;home&gt;</c> / <c>&lt;temp&gt;</c>, and remaining absolute paths <c>&lt;path&gt;</c>. Paths relative to a
/// source folder (document paths) stay visible, as everywhere else for project readers.
/// </summary>
public sealed class PathRedactor(IProjectsDb projectsDb, IMonitoringHostInfo host)
{
    private List<(string Path, string Replacement)>? roots;

    public async Task<string?> RedactAsync(string? text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text)) return text;
        roots ??= await LoadRootsAsync(cancellationToken);
        return Redact(text, roots);
    }

    internal static string Redact(string text, IReadOnlyList<(string Path, string Replacement)> roots) => ServerPathRedaction.Redact(text, roots);

    private async Task<List<(string, string)>> LoadRootsAsync(CancellationToken cancellationToken)
    {
        var folders = await projectsDb.SourceFolders.AsNoTracking().Select(f => new { f.ProjectId, f.Name, f.Path, f.RemoteUrl }).ToListAsync(cancellationToken);
        return ServerPathRedaction.Roots(folders.Select(f => (f.ProjectId, f.Name, (string?)f.Path, f.RemoteUrl)), host.DataDirectory);
    }
}
