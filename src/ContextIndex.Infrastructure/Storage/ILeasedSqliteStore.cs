// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1

namespace ContextIndex.Infrastructure.Storage;

/// <summary>A cached SQLite store can pool handles while borrowed. Detached work must leave an idle file free for the CLI.</summary>
internal interface ILeasedSqliteStore
{
    void TrackLeases(Func<bool> hasLeases);
    void ClearConnectionPool();
}
