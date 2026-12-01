// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Projects;

/// <summary>Persistence surface owned by the Projects module (implemented by the shared DbContext).</summary>
public interface IProjectsDb
{
    DbSet<Project> Projects { get; }
    DbSet<SourceFolder> SourceFolders { get; }
    DbSet<ProjectLink> ProjectLinks { get; }
    /// <summary>The journal of project deletions (a row marks the project as being deleted until it completed).</summary>
    DbSet<ProjectDeletion> ProjectDeletions { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
