// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>Removes indexing runs and diagnostics of deleted projects.</summary>
public sealed class IndexingProjectData(IIndexingDb db) : IProjectDeletionParticipant
{
    public async Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken)
    {
        await db.IndexDiagnostics.Where(d => d.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
        await db.IndexRuns.Where(r => r.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
    }
}
