// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// Creates personal projects (the project a synced folder is indexed into) and answers who owns them. A personal project is a normal project
/// plus an ownership row: the privacy boundary (<see cref="PersonalProjectBoundary"/>) makes its owner the only reader.
/// </summary>
public sealed class PersonalProjectService(IClientSyncDb db, ProjectService projects, ClientAgentPolicyService policy, IPersonalProjectDirectory directory)
{
    /// <summary>The longest project name (<c>ProjectValidation</c>).</summary>
    private const int MaxNameLength = 120;

    /// <summary>
    /// Creates a personal project of <paramref name="ownerUserId"/>: a random id <c>u-xxxxxxxxxx</c> (nothing about the folder in it), the
    /// name only its owner sees, manual indexing (the client agent's sync starts the runs), the CPU limit of the policy and, by default, a
    /// dedicated SQLite database (policy <see cref="ClientAgentPersonalIndexing.StorageProvider"/>). <paramref name="actor"/> is audited as
    /// the creator (the owner, or the owner's device).
    /// </summary>
    public async Task<Project> CreateAsync(AccessScope actor, string ownerUserId, string name, Guid? deviceId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        var current = await policy.GetAsync(cancellationToken);
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) trimmed = "personal";
        if (trimmed.Length > MaxNameLength) trimmed = trimmed[..MaxNameLength];
        var maxFileKb = (int)Math.Min(int.MaxValue, current.MaxFileBytes / 1024);
        var project = new Project
        {
            Id = PersonalProjectIds.NewId(), Name = trimmed, IndexingMode = IndexingMode.Manual,
            CpuLimitPercent = current.PersonalIndexing.CpuLimitPercent,
            MaxFileSizeKb = FileSizeLimits.IsValidKb(maxFileKb) ? maxFileKb : null,
        };
        var storage = current.PersonalIndexing.StorageProvider == ClientAgentStorageProviders.Sqlite
            ? new ProjectStorageRequest { Provider = "sqlite" }
            : null;
        return await projects.CreatePersonalAsync(actor, ownerUserId, project, storage,
            created => db.PersonalProjects.Add(new PersonalProject { ProjectId = created.Id, OwnerUserId = ownerUserId, CreatedByDeviceId = deviceId }),
            cancellationToken);
    }

    /// <summary>The ids of the personal projects of <paramref name="ownerUserId"/>.</summary>
    public async Task<IReadOnlySet<string>> OwnedByAsync(string ownerUserId, CancellationToken cancellationToken = default) =>
        (await directory.GetAsync(cancellationToken)).OwnedBy(ownerUserId);

    /// <summary>True when <paramref name="projectId"/> is a personal project.</summary>
    public async Task<bool> IsPersonalAsync(string projectId, CancellationToken cancellationToken = default) =>
        (await directory.GetAsync(cancellationToken)).IsPersonal(projectId);

    /// <summary>The ownership rows of a user (for the owner's own pages; never for anyone else).</summary>
    internal Task<List<PersonalProject>> RowsOfAsync(string ownerUserId, CancellationToken cancellationToken) =>
        db.PersonalProjects.AsNoTracking().Where(p => p.OwnerUserId == ownerUserId).OrderBy(p => p.CreatedAt).ToListAsync(cancellationToken);
}
