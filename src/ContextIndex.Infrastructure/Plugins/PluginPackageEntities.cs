// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// A publisher public key an administrator trusts for plugin package signatures (table <c>ci_plugin_publisher_keys</c>). Removed keys
/// are kept as history (<see cref="RemovedAt"/>). Keys from the configuration and the built-in official key are not stored here.
/// </summary>
public sealed class PluginPublisherKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>SHA-256 of the SubjectPublicKeyInfo, 64 lower-case hex characters.</summary>
    public string Fingerprint { get; set; } = "";
    /// <summary>Base64 DER SubjectPublicKeyInfo (ECDSA P-256 or P-384).</summary>
    public string PublicKey { get; set; } = "";
    public string Algorithm { get; set; } = "";
    public string AddedBy { get; set; } = "";
    public string? AddedById { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? Note { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public string? RemovedBy { get; set; }
}

/// <summary>
/// A license file an administrator uploaded for a plugin (table <c>ci_plugin_licenses</c>). The host stores and hands it to the
/// plugin; the plugin verifies it. Removed licenses are kept as history.
/// </summary>
public sealed class PluginLicenseFile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PluginId { get; set; } = "";
    /// <summary>The license file (UTF-8 JSON, at most 64 KB).</summary>
    public string Content { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string? FileName { get; set; }
    public string? LicenseId { get; set; }
    public string? Licensee { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string UploadedBy { get; set; } = "";
    public string? UploadedById { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RemovedAt { get; set; }
    public string? RemovedBy { get; set; }
}

/// <summary>
/// One value of a plugin's protected store in the management database (table <c>ci_plugin_protected_values</c>), encrypted with
/// ASP.NET Core Data Protection (purpose per plugin and key). The same value is also kept in the plugin's data directory.
/// </summary>
public sealed class PluginProtectedEntry
{
    public string PluginId { get; set; } = "";
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// An administrator's decision on one declared permission of a plugin (table <c>ci_plugin_permission_grants</c>), by plugin id, so that it
/// carries over to updates. A granted network permission records the scheme:port pairs it was granted for (<see cref="Scope"/>): an update
/// that asks for more is pending again. The history of the decisions is in the audit log.
/// </summary>
public sealed class PluginPermissionGrant
{
    public string PluginId { get; set; } = "";
    /// <summary><c>network:&lt;host&gt;</c>, <c>credential:&lt;name&gt;</c> or <c>capability:&lt;name&gt;</c>.</summary>
    public string PermissionId { get; set; } = "";
    public bool Granted { get; set; }
    /// <summary>The scope the decision was made for (network: <c>https:443,...</c>; others: empty).</summary>
    public string Scope { get; set; } = "";
    /// <summary>The plugin version whose manifest was shown when the decision was made.</summary>
    public string? PluginVersion { get; set; }
    public string DecidedBy { get; set; } = "";
    public string? DecidedById { get; set; }
    public DateTimeOffset DecidedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// A credential an administrator entered for a plugin (table <c>ci_plugin_credentials</c>), encrypted with ASP.NET Core Data Protection
/// (purpose <c>ContextIndex.Plugins.Credentials.v1</c> / plugin id / name). The value is never logged, never shown again and never written to
/// the audit log.
/// </summary>
public sealed class PluginCredentialEntry
{
    public string PluginId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Base64 of the Data Protection payload.</summary>
    public string ProtectedValue { get; set; } = "";
    public string UpdatedBy { get; set; } = "";
    public string? UpdatedById { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
