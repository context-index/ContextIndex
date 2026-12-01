// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.Infrastructure.Connectors;

/// <summary>
/// The size limit each folder's last scan used (the folder's, else the project's, else the server's maximum file size): reads re-check a file
/// against it on the open handle (a file that grew beyond it after the scan is refused). A read without a scan in this process (tests,
/// tools) checks against the absolute ceiling.
/// </summary>
internal static class ScanLimits
{
    private static readonly ConcurrentDictionary<Guid, long> Limits = new();

    public static void Remember(SourceFolder folder, SourceScanOptions options) => Limits[folder.Id] = options.MaxFileSizeBytes;

    public static long For(SourceFolder folder) =>
        Limits.TryGetValue(folder.Id, out var limit) ? limit
        : folder.MaxFileSizeKb > 0 ? folder.MaxFileSizeKb * 1024L
        : FileSizeLimits.CeilingKb * 1024L;
}
