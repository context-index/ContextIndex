using System.Reflection;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Sources of trusted publisher keys.</summary>
public static class PublisherKeySources
{
    /// <summary>The built-in official key compiled into an official release (empty in source builds).</summary>
    public const string Official = "official";
    public const string Configuration = "configuration";
    public const string Database = "database";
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

/// <summary>Add a trusted publisher key. <c>ExpectedFingerprint</c> is the fingerprint the publisher communicated out of band.</summary>
public sealed record AddPublisherKeyRequest(string Name, string PublicKey, string ExpectedFingerprint, string? Note);

/// <summary>A key described before it is added (fingerprint computed by the server).</summary>
public sealed record PublisherKeyPreview(string Fingerprint, string FormattedFingerprint, string Algorithm);

/// <summary>Who may install unsigned or untrusted packages.</summary>
/// <param name="AllowUnverified">Administrator setting: unsigned packages and packages of untrusted publishers may be installed.</param>
/// <param name="RequireTrustedSignature">Deployment configuration: only trusted signatures (overrides the setting).</param>
public sealed record PluginPackagePolicy(bool AllowUnverified, bool RequireTrustedSignature, int MaxPackageSizeMegabytes)
{
    public bool UnverifiedAllowed => AllowUnverified && !RequireTrustedSignature;
}

/// <summary>
/// Trusted plugin publisher keys: the built-in official key slot (empty unless an official build sets it), keys from the
/// configuration (<c>ContextIndex:Plugins:Signing:TrustedPublisherKeys</c>, read-only) and keys administrators add (database,
/// audited, removable). Also stores the package policy (whether unverified packages may be installed).
/// </summary>
public sealed class PluginTrustStore(ContextIndexDbContext db, PluginOptions options, IAuditLog audit)
{
    public const string AllowUnverifiedSettingKey = "plugins.packages.allow-unverified";

    /// <summary>The official publisher key compiled into this build, or null (source builds leave the slot empty).</summary>
    public static TrustedPublisherInfo? OfficialKey { get; } = ReadOfficialKey();

    public async Task<IReadOnlyList<TrustedPublisherInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var list = new List<TrustedPublisherInfo>();
        if (OfficialKey is { } official) list.Add(official);
        foreach (var configured in options.Signing.TrustedPublisherKeys)
        {
            try
            {
                var spki = PublisherKeys.ParsePublicKey(configured.PublicKey);
                using var key = PublisherKeys.ImportPublicKey(spki);
                list.Add(new TrustedPublisherInfo(null, PublisherKeySources.Configuration, string.IsNullOrWhiteSpace(configured.Name) ? "(unnamed)" : configured.Name.Trim(),
                    PublisherKeys.Fingerprint(spki), PublisherKeys.AlgorithmOf(key), Convert.ToBase64String(spki), null, null, null));
            }
            catch (FormatException)
            {
                // An unreadable configured key is ignored (reported by the overview's warnings).
            }
        }
        var stored = await db.PluginPublisherKeys.AsNoTracking().Where(k => k.RemovedAt == null).ToListAsync(cancellationToken);
        list.AddRange(stored.OrderBy(k => k.AddedAt).Select(k => new TrustedPublisherInfo(k.Id, PublisherKeySources.Database, k.Name, k.Fingerprint, k.Algorithm, k.PublicKey,
            k.AddedBy, k.AddedAt, k.Note)));
        return list;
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

    public static PublisherKeyPreview Preview(string publicKey)
    {
        try
        {
            var spki = PublisherKeys.ParsePublicKey(publicKey);
            using var key = PublisherKeys.ImportPublicKey(spki);
            var fingerprint = PublisherKeys.Fingerprint(spki);
            return new PublisherKeyPreview(fingerprint, PublisherKeys.FormatFingerprint(fingerprint), PublisherKeys.AlgorithmOf(key));
        }
        catch (FormatException ex)
        {
            throw ValidationException.For("publicKey", ex.Message);
        }
    }

    public async Task<TrustedPublisherInfo> AddAsync(AccessScope scope, AddPublisherKeyRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var name = request.Name?.Trim() ?? "";
        if (name.Length is 0 or > 200 || name.Any(char.IsControl)) errors["name"] = ["The publisher name is required (at most 200 characters)."];
        if (request.Note is { Length: > 1000 }) errors["note"] = ["The note can have at most 1000 characters."];
        PublisherKeyPreview? preview = null;
        try { preview = Preview(request.PublicKey ?? ""); }
        catch (ValidationException ex) { foreach (var (key, value) in ex.Errors) errors[key] = value; }
        var expected = PublisherKeys.NormalizeFingerprint(request.ExpectedFingerprint);
        if (expected is null) errors["expectedFingerprint"] = ["Enter the fingerprint the publisher gave you (64 hexadecimal characters; spaces and colons are ignored)."];
        else if (preview is not null && expected != preview.Fingerprint)
            errors["expectedFingerprint"] = [$"The fingerprint does not match the key (the key's fingerprint is {preview.FormattedFingerprint}). Do not trust this key."];
        if (errors.Count > 0) throw new ValidationException(errors);
        if ((await ListAsync(cancellationToken)).Any(k => k.Fingerprint == preview!.Fingerprint))
            throw new InvalidOperationException("This publisher key is already trusted.");
        var entity = new PluginPublisherKey
        {
            Name = name,
            Fingerprint = preview!.Fingerprint,
            PublicKey = Convert.ToBase64String(PublisherKeys.ParsePublicKey(request.PublicKey!)),
            Algorithm = preview.Algorithm,
            AddedBy = scope.DisplayName,
            AddedById = scope.UserId,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
        };
        db.PluginPublisherKeys.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.publisher-key.added", $"{name} ({entity.Fingerprint})", true,
            $"{entity.Algorithm}" + (entity.Note is null ? "" : "; note: " + entity.Note), cancellationToken);
        return new TrustedPublisherInfo(entity.Id, PublisherKeySources.Database, entity.Name, entity.Fingerprint, entity.Algorithm, entity.PublicKey, entity.AddedBy, entity.AddedAt, entity.Note);
    }

    public async Task RemoveAsync(AccessScope scope, string fingerprint, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var normalized = PublisherKeys.NormalizeFingerprint(fingerprint) ?? throw ValidationException.For("fingerprint", "A fingerprint has 64 hexadecimal characters.");
        var stored = await db.PluginPublisherKeys.Where(k => k.RemovedAt == null && k.Fingerprint == normalized).ToListAsync(cancellationToken);
        if (stored.Count == 0)
        {
            if ((await ListAsync(cancellationToken)).Any(k => k.Fingerprint == normalized))
                throw new InvalidOperationException("This key is trusted by the configuration or built in and cannot be removed here.");
            throw new NotFoundException("No trusted publisher key with this fingerprint.");
        }
        foreach (var key in stored)
        {
            key.RemovedAt = DateTimeOffset.UtcNow;
            key.RemovedBy = scope.DisplayName;
        }
        await db.SaveChangesAsync(cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.publisher-key.removed", $"{stored[0].Name} ({normalized})", true,
            "Packages signed with this key are shown as unverified from now on; installed plugins keep their approvals.", cancellationToken);
    }

    public async Task<PluginPackagePolicy> GetPolicyAsync(CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == AllowUnverifiedSettingKey, cancellationToken);
        return new PluginPackagePolicy(row?.Value == "true", options.Signing.RequireTrustedSignature, Math.Clamp(options.MaxPackageSizeMegabytes, 1, 512));
    }

    public async Task<PluginPackagePolicy> SetPolicyAsync(AccessScope scope, bool allowUnverified, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (allowUnverified && options.Signing.RequireTrustedSignature)
            throw new InvalidOperationException("The deployment requires trusted signatures (ContextIndex:Plugins:Signing:RequireTrustedSignature); unverified packages cannot be allowed here.");
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == AllowUnverifiedSettingKey, cancellationToken);
        var before = row?.Value == "true";
        if (row is null) db.Settings.Add(row = new SettingEntry { Key = AllowUnverifiedSettingKey });
        row.Value = allowUnverified ? "true" : "false";
        row.UpdatedAt = DateTimeOffset.UtcNow;
        row.UpdatedBy = scope.DisplayName;
        await db.SaveChangesAsync(cancellationToken);
        if (before != allowUnverified)
            await PluginAccess.AuditAsync(audit, scope, "plugin.package-policy.changed", "plugin packages", true,
                allowUnverified ? "Unsigned packages and packages of untrusted publishers may be installed." : "Only packages signed by trusted publishers may be installed.",
                cancellationToken);
        return await GetPolicyAsync(cancellationToken);
    }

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
