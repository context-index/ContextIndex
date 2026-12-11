// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Reflection;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Sources of trusted publisher keys.</summary>
public static class PublisherKeySources
{
    /// <summary>The built-in official key compiled into an official release (empty in source builds).</summary>
    public const string Official = "official";
    public const string Configuration = "configuration";
}

public sealed record TrustedPublisherInfo(
    Guid? Id,
    string Source,
    string Name,
    string Fingerprint,
    string Algorithm,
    string PublicKey,
    string? AddedBy,
    DateTimeOffset? AddedAt,
    string? Note);

/// <summary>Effective signature policy and upload size limit for this host environment.</summary>
public sealed record PluginPackagePolicy(bool AllowUnsignedDevelopment, int MaxPackageSizeMegabytes);

/// <summary>
/// Release-owned publisher keys used by the package and licence verifiers.
/// </summary>
public sealed class PluginTrustStore(PluginOptions options, PluginRuntime runtime)
{
    /// <summary>The official publisher key compiled into this build, or null (source builds leave the slot empty).</summary>
    public static TrustedPublisherInfo? OfficialKey { get; } = ReadOfficialKey();

    public Task<IReadOnlyList<TrustedPublisherInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var list = new List<TrustedPublisherInfo>();
        if (OfficialKey is { } official) list.Add(official);
        var allowed = new PluginCompatibility(options).FirstPartyFingerprints;
        foreach (var configured in options.Signing.TrustedPublisherKeys)
        {
            try
            {
                var spki = PublisherKeys.ParsePublicKey(configured.PublicKey);
                if (!allowed.Contains(PublisherKeys.Fingerprint(spki))) continue;
                using var key = PublisherKeys.ImportPublicKey(spki);
                list.Add(new TrustedPublisherInfo(null, PublisherKeySources.Configuration, string.IsNullOrWhiteSpace(configured.Name) ? "(unnamed)" : configured.Name.Trim(),
                    PublisherKeys.Fingerprint(spki), PublisherKeys.AlgorithmOf(key), Convert.ToBase64String(spki), null, null, null));
            }
            catch (FormatException)
            {
                // An unreadable configured key is ignored (reported by the overview's warnings).
            }
        }
        return Task.FromResult<IReadOnlyList<TrustedPublisherInfo>>(list);
    }

    /// <summary>Warnings about configured keys that cannot be read.</summary>
    public IReadOnlyList<string> ConfigurationWarnings()
    {
        var warnings = new List<string>();
        foreach (var configured in options.Signing.TrustedPublisherKeys)
        {
            try { PublisherKeys.ParsePublicKey(configured.PublicKey); }
            catch (FormatException ex) { warnings.Add($"The configured publisher key '{configured.Name}' is ignored: {ex.Message}"); }
        }
        return warnings;
    }

    /// <summary>A lookup by fingerprint for <see cref="PackageSigner.Verify"/>.</summary>
    public async Task<Func<string, TrustedPublisherKey?>> LookupAsync(CancellationToken cancellationToken)
    {
        var keys = (await ListAsync(cancellationToken)).GroupBy(k => k.Fingerprint, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        return fingerprint => keys.TryGetValue(fingerprint, out var key) ? new TrustedPublisherKey(key.Name, Convert.FromBase64String(key.PublicKey)) : null;
    }

    public Task<PluginPackagePolicy> GetPolicyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new PluginPackagePolicy(runtime.AllowsUnsigned, Math.Clamp(options.MaxPackageSizeMegabytes, 1, 512)));

    private static TrustedPublisherInfo? ReadOfficialKey()
    {
        var value = typeof(PluginTrustStore).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "ContextIndex.OfficialPluginPublisherKey")?.Value;
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            var spki = PublisherKeys.ParsePublicKey(value);
            using var key = PublisherKeys.ImportPublicKey(spki);
            return new TrustedPublisherInfo(null, PublisherKeySources.Official, "ContextIndex (official)", PublisherKeys.Fingerprint(spki), PublisherKeys.AlgorithmOf(key),
                Convert.ToBase64String(spki), null, null, null);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>Shared checks and audit helpers of the plugin administration services.</summary>
internal static class PluginAccess
{
    /// <summary>Interactive administrators only: API keys (MCP and API clients) never administer plugins.</summary>
    public static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator || scope.IsReadOnlyApiKey)
            throw new AccessDeniedException("Administrator permission is required.");
    }

    /// <summary>Read-only views (the permission listing): administrators, also with an API key that has the admin scope (HTTP API and MCP).</summary>
    public static void EnsureAdministratorRead(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException("Administrator permission is required.");
    }

    public static Task AuditAsync(IAuditLog audit, AccessScope scope, string action, string target, bool success, string details, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = Limit(target, 512), Success = success, Details = Limit(details, 2000),
        }, cancellationToken);

    public static string Limit(string value, int max) => value.Length > max ? value[..max] : value;
}
