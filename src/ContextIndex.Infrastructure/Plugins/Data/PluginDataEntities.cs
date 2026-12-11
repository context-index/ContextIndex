// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Infrastructure.Plugins.Data;

/// <summary>
/// One entry of a plugin's data store (table <c>ci_plugin_data</c>, plugin API 1.6). <see cref="ProjectId"/> is empty for the plugin-wide
/// entries. <see cref="Version"/> is the concurrency token: every write increases it, and a write based on an older version fails.
/// </summary>
public sealed class PluginDataRecord
{
    public long Id { get; set; }
    public string PluginId { get; set; } = "";
    /// <summary>The project, or "" for an entry of the whole plugin.</summary>
    public string ProjectId { get; set; } = "";
    public string Collection { get; set; } = "";
    public string Key { get; set; } = "";
    /// <summary>"json" or "binary".</summary>
    public string Kind { get; set; } = PluginDataKinds.Json;
    public string? ContentType { get; set; }
    public byte[] Value { get; set; } = [];
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    public long Version { get; set; } = 1;
    /// <summary>The tags as "|a|b|" ("" without tags), so one tag is found with a substring match.</summary>
    public string Tags { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>When the entry expires (its own time to live, else the collection's), or null.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }
    /// <summary>The entry's own time to live in seconds (null: the collection's retention applies).</summary>
    public long? TimeToLiveSeconds { get; set; }
    public string CreatedBy { get; set; } = "";
    public string UpdatedBy { get; set; } = "";
}

/// <summary>The quota an administrator set for a plugin (table <c>ci_plugin_data_quotas</c>); without a row the configured defaults apply.</summary>
public sealed class PluginDataQuota
{
    public string PluginId { get; set; } = "";
    public long? MaxBytes { get; set; }
    public long? MaxEntries { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = "";
}

/// <summary>The retention a plugin set for one of its collections (table <c>ci_plugin_data_collections</c>).</summary>
public sealed class PluginDataCollection
{
    public string PluginId { get; set; } = "";
    public string Collection { get; set; } = "";
    public long TimeToLiveSeconds { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public static class PluginDataKinds
{
    public const string Json = "json";
    public const string Binary = "binary";
}
