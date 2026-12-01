// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// Reads the database approvals before the service container is built: plugins contributing source connectors or
/// embedding providers must be loaded while services are registered. Called only when plugin loading is enabled and at
/// least one plugin assembly was found. Any problem (database not created or not migrated yet, server unreachable) means
/// "no database approvals"; the host starts regardless.
/// </summary>
public static class PluginApprovalBootstrap
{
    public static IReadOnlyList<PluginApproval> ReadApprovals(IDatabaseProviderModule module, EffectiveDatabase database, DataPaths paths, ILogger logger) =>
        Read(module, database, paths, logger, db => db.PluginApprovals.AsNoTracking().Where(a => a.RevokedAt == null).ToList(), "approvals");

    /// <summary>
    /// The administrators' permission decisions (plugin API 1.6). Without them every declared permission is pending, so a plugin that needs
    /// one is not loaded until the decisions can be read (never loaded with less than it was approved for, never with more).
    /// </summary>
    public static IReadOnlyList<PluginPermissionGrant> ReadPermissionGrants(IDatabaseProviderModule module, EffectiveDatabase database, DataPaths paths, ILogger logger) =>
        Read(module, database, paths, logger, db => db.PluginPermissionGrants.AsNoTracking().ToList(), "permission decisions");

    internal static IReadOnlySet<string> BlockedTestPackages(IDatabaseProviderModule module, EffectiveDatabase database, DataPaths paths, ILogger logger, Cloud.CommerceOptions commerce) =>
        Read(module, database, paths, logger, db =>
        {
            var markers = db.Settings.AsNoTracking().Where(row => row.Key.StartsWith("cloud.test-package.")).ToList();
            if (markers.Count == 0) return [];
            var raw = db.Settings.AsNoTracking().FirstOrDefault(row => row.Key == Cloud.CloudStateStore.ConnectionKey)?.Value;
            var link = raw is null ? null : System.Text.Json.JsonSerializer.Deserialize<Cloud.CloudConnectionState>(raw, Cloud.CloudProtocol.Json);
            var sameStagingCloud = commerce.Enabled && link?.Status?.Deployment == "staging" &&
                Uri.TryCreate(commerce.CloudUrl.TrimEnd('/') + "/", UriKind.Absolute, out var origin) && origin.Scheme == Uri.UriSchemeHttps &&
                string.Equals(link.StatusSource, origin.AbsoluteUri, StringComparison.Ordinal);
            var fingerprint = sameStagingCloud ? Cloud.CloudService.LinkFingerprint(link!.ProtectedToken) : null;
            return markers.Where(row => fingerprint is null || System.Text.Json.JsonSerializer.Deserialize<string[]>(row.Value)?.ElementAtOrDefault(1) != fingerprint)
                .Select(row => row.Key).ToList();
        }, "test package links").ToHashSet(StringComparer.Ordinal);

    private static IReadOnlyList<T> Read<T>(IDatabaseProviderModule module, EffectiveDatabase database, DataPaths paths, ILogger logger,
        Func<ContextIndexDbContext, List<T>> query, string what)
    {
        // Never create the default SQLite database file here (it does not exist before the first start).
        if (database.Provider == DatabaseProvider.Sqlite && database.ConnectionString == module.DefaultConnectionString(paths) && !File.Exists(paths.SqliteDatabaseFile))
            return [];
        try
        {
            var builder = new DbContextOptionsBuilder<ContextIndexDbContext>();
            module.ConfigureDbContext(builder, database.ConnectionString);
            builder.UseOpenIddict();
            builder.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
            using var db = new ContextIndexDbContext(builder.Options);
            return query(db);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogInformation("Plugin {What} stored in the database could not be read at startup ({Error}); only approvals from the configuration apply until the next start",
                what, ex.GetType().Name + ": " + ex.Message);
            return [];
        }
    }
}
