// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Indexing;

/// <summary>Persistence surface owned by the Indexing module.</summary>
public interface IIndexingDb
{
    DbSet<IndexRun> IndexRuns { get; }
    DbSet<IndexDiagnostic> IndexDiagnostics { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
