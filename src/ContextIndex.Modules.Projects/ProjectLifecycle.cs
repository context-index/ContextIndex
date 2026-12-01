// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Projects;

/// <summary>
/// Implemented by modules that own per-project data outside the Projects module (indexing runs and diagnostics,
/// permissions, API-key scopes). Called by <see cref="ProjectService.DeleteAsync"/> so that a deleted project leaves
/// nothing behind and a project re-created with the same id does not inherit old grants.
/// </summary>
public interface IProjectDeletionParticipant
{
    /// <summary>Called before the project is removed (e.g. cancel and await running indexing runs).</summary>
    Task OnProjectDeletingAsync(string projectId, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Called after the project configuration was removed.</summary>
    Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken);
}
