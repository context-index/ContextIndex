// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// An administrator's approval of one exact plugin package, stored in ContextIndex's database. The approval is bound to the
/// SHA-256 of the main assembly and to the manifest hash over every dependency file of the package (managed assemblies,
/// native libraries, symbol files), not to file names: a changed file needs a new approval. Revoked approvals are kept
/// (with <see cref="RevokedAt"/>) as history.
/// </summary>
public sealed class PluginApproval
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Plugin id as determined from the assembly metadata at approval time (no plugin code is run before approval).</summary>
    public string PluginId { get; set; } = "";
    public string? DisplayName { get; set; }
    public string? Version { get; set; }
    public string? AssemblyName { get; set; }
    /// <summary>Main assembly path relative to the plugins directory ('/'-separated), informational.</summary>
    public string RelativePath { get; set; } = "";
    /// <summary>SHA-256 (lowercase hex) of the main plugin assembly.</summary>
    public string Sha256 { get; set; } = "";
    /// <summary>SHA-256 over the canonical manifest of the whole package (main assembly and every dependency file).</summary>
    public string ManifestSha256 { get; set; } = "";
    /// <summary>JSON array of the dependency files (<see cref="PluginFile"/>) approved with the plugin.</summary>
    public string DependenciesJson { get; set; } = "[]";
    public long SizeBytes { get; set; }
    public string ApprovedBy { get; set; } = "";
    public string? ApprovedById { get; set; }
    public DateTimeOffset ApprovedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? Note { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }

    public bool IsActive => RevokedAt is null;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public IReadOnlyList<PluginFile> Dependencies
    {
        get
        {
            try { return JsonSerializer.Deserialize<List<PluginFile>>(DependenciesJson, Json) ?? []; }
            catch (JsonException) { return []; }
        }
        set => DependenciesJson = JsonSerializer.Serialize(value, Json);
    }
}

/// <summary>A file of a plugin package: path relative to the plugins directory ('/'-separated), SHA-256 and size.</summary>
public sealed record PluginFile(string Path, string Sha256, long SizeBytes);
