// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>The read-only state of a project visible to the viewer of a plugin UI contribution.</summary>
/// <param name="Id">The project ID.</param>
/// <param name="Name">The project's display name.</param>
/// <param name="Enabled">Whether the project is enabled.</param>
/// <param name="IndexingMode">The project's configured scheduling mode.</param>
/// <param name="LastSuccessfulIndexAt">When the last successful or completed-with-errors run finished, or null when there is no such run.</param>
/// <param name="IndexingState">Whether indexing is running, paused, queued or idle.</param>
/// <param name="DocumentCount">The number of documents currently in the project's index, or null when its knowledge store is unavailable.</param>
public sealed record UiProjectState(string Id, string Name, bool Enabled, UiProjectIndexingMode IndexingMode,
    DateTimeOffset? LastSuccessfulIndexAt, UiProjectIndexingState IndexingState, long? DocumentCount);
