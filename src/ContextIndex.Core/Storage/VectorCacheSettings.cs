// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Storage;

/// <summary>
/// Process-wide settings of in-memory vector caches (SQLite projects): set by the host from
/// <c>ContextIndex:Storage:VectorCacheIdleMinutes</c>.
/// </summary>
public static class VectorCacheSettings
{
    /// <summary>Cached vectors of a model are dropped after this long without a semantic query (zero: never). Default 15 minutes.</summary>
    public static TimeSpan IdleEviction { get; set; } = TimeSpan.FromMinutes(15);
}
