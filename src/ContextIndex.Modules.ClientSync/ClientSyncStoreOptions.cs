// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// Where and how the server keeps the files that client agents upload (configuration section <c>ContextIndex:ClientAgents</c>). The quotas
/// and limits per user are part of the client agent policy (settings key <c>client-agents</c>), not of the configuration.
/// </summary>
public sealed class ClientSyncStoreOptions
{
    /// <summary>The directory of the per-user content store (default: <c>client-sync</c> in the data directory). Put it on an encrypted volume.</summary>
    public string? StorageDirectory { get; set; }

    /// <summary>Free space (MB) the volume of the store keeps: uploads that would go below it are refused (507), new sessions get 503.</summary>
    public int MinimumFreeSpaceMb { get; set; } = 1024;

    /// <summary>Blob uploads (packs and parts) the server accepts at the same time from all devices; more get 429 with Retry-After.</summary>
    public int MaxConcurrentUploads { get; set; } = 32;
}
