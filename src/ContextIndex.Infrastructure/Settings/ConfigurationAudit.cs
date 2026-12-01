// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;

namespace ContextIndex.Infrastructure.Settings;

/// <summary>
/// Describes configuration changes for the audit log: which settings changed, from what to what (<see cref="AuditChanges"/>: secrets
/// masked, user info in endpoint URLs redacted).
/// </summary>
public static class ConfigurationAudit
{
    /// <summary>"Name: old → new; …" for every changed system setting, or null when nothing changed.</summary>
    public static string? DescribeChanges(SystemSettings before, SystemSettings after) => AuditChanges.Describe(before, after, typeof(SystemSettings));

    /// <summary>Changes of an embedding profile (or its initial values when <paramref name="before"/> is null).</summary>
    public static string? DescribeChanges(EmbeddingProfile? before, EmbeddingProfile after) =>
        AuditChanges.Describe(before, after, typeof(EmbeddingProfile), nameof(EmbeddingProfile.CreatedAt));

    /// <summary>Changes of the update-check settings.</summary>
    public static string? DescribeChanges(Updates.UpdateSettings before, Updates.UpdateSettings after) =>
        AuditChanges.Describe(before, after, typeof(Updates.UpdateSettings));

    /// <summary>Removes user info (user:password@) from URLs.</summary>
    public static string Redact(string value) => AuditChanges.RedactUrls(value);
}
