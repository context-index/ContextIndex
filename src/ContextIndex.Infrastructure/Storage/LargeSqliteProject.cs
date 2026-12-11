// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// When a SQLite project is "large" enough that PostgreSQL + pgvector is recommended: semantic search on SQLite keeps the
/// vectors of a model in process memory and scores them exactly (no index), and a multi-GB database file is read through
/// one process. Thresholds: <see cref="ProjectStorageOptions.LargeSqliteProjectChunks"/> and
/// <see cref="ProjectStorageOptions.LargeSqliteProjectSizeMb"/> (tier 1), four times either of them (tier 2).
/// </summary>
public static class LargeSqliteProject
{
    /// <summary>Notification kind (administrators only) raised when a SQLite project crosses a tier.</summary>
    public const string NotificationKind = ContextIndex.Modules.Monitoring.Notifications.NotificationKinds.LargeSqliteProject;
    /// <summary>Factor of the thresholds for the second tier.</summary>
    public const int SecondTierFactor = 4;

    /// <summary>
    /// 0 (not large, or not SQLite), 1 (above a threshold) or 2 (above four times a threshold). The size only counts for a
    /// project's own database (the shared database holds other projects too).
    /// </summary>
    public static int Tier(ProjectStorageOptions options, string provider, bool dedicated, long chunks, long? sizeBytes)
    {
        if (provider != ProjectStorageProviders.Sqlite) return 0;
        var size = dedicated ? sizeBytes ?? 0 : 0;
        bool Over(int factor) =>
            (options.LargeSqliteProjectChunks > 0 && chunks >= (long)options.LargeSqliteProjectChunks * factor)
            || (options.LargeSqliteProjectSizeMb > 0 && size >= options.LargeSqliteProjectSizeMb * 1_048_576L * factor);
        return Over(SecondTierFactor) ? 2 : Over(1) ? 1 : 0;
    }
}
