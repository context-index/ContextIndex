// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Settings;

/// <summary>Persisted administrator settings (cached; changes publish <see cref="Events.SettingsChanged"/>).</summary>
public interface ISettingsStore
{
    Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the settings; <paramref name="confirmAuditCleanup"/> is the second confirmation that turning on (or shortening) the
    /// automatic deletion of audit entries needs (without it such a change is refused with a validation error on AuditRetentionDays).
    /// </summary>
    Task SaveAsync(SystemSettings settings, string? actor, bool confirmAuditCleanup, CancellationToken cancellationToken = default) =>
        SaveAsync(settings, actor, cancellationToken);
}

/// <summary>Embedding model profiles (global default + per-project overrides).</summary>
public interface IEmbeddingProfileStore
{
    Task<IReadOnlyList<EmbeddingProfile>> ListAsync(CancellationToken cancellationToken = default);
    Task<EmbeddingProfile?> GetAsync(string id, CancellationToken cancellationToken = default);
    Task<EmbeddingProfile?> GetDefaultAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(EmbeddingProfile profile, CancellationToken cancellationToken = default);
    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}

/// <summary>Resolves the embedding provider responsible for a project (per-project override or global default).</summary>
public interface IEmbeddingService
{
    /// <summary>Returns the provider for a project, or null when semantic search is disabled for it.</summary>
    Task<IEmbeddingProvider?> GetProviderForProjectAsync(string projectId, CancellationToken cancellationToken);
    Task<IEmbeddingProvider?> GetProviderAsync(string profileId, CancellationToken cancellationToken);
    /// <summary>Model keys of all profiles that are in use (default + overrides). Used to prune stale vectors.</summary>
    Task<IReadOnlyCollection<string>> GetActiveModelKeysAsync(CancellationToken cancellationToken);
    /// <summary>Discards cached provider instances (after configuration changes or model downloads).</summary>
    void Invalidate();
}
