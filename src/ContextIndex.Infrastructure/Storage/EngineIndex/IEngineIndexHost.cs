// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Engine.Storage;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>
/// Where a knowledge database keeps its search indexes of ContextIndex Engine: SQLite in files beside the project file, PostgreSQL in schemas
/// of the project database. Every rebuild gets a new build id (<see cref="EngineIndexBuild"/>), so an index is never overwritten.
/// </summary>
public interface IEngineIndexHost
{
    /// <summary>The store of a build; nothing is created or opened yet.</summary>
    IndexStoreBase CreateEngineStore(string build);

    /// <summary>Makes the place of a new build ready (PostgreSQL: its schema, with the rights of the runtime role).</summary>
    Task PrepareEngineBuildAsync(string build, CancellationToken cancellationToken);

    /// <summary>The builds that exist, used or not.</summary>
    Task<IReadOnlyList<string>> ListEngineBuildsAsync(CancellationToken cancellationToken);

    /// <summary>Deletes a build. False when it is still in use; it is then deleted later.</summary>
    Task<bool> DropEngineBuildAsync(string build, CancellationToken cancellationToken);

    /// <summary>Releases the vectors a store holds in memory: after the idle time, or at once under <paramref name="memoryPressure"/>.</summary>
    void TrimEngineStore(IndexStoreBase store, bool memoryPressure);
}
