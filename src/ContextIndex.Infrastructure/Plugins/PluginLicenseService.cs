using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>A plugin's license as the administration page shows it.</summary>
/// <param name="Installed">A license file is uploaded.</param>
/// <param name="Licensed">The active plugin checks licenses (it registered a license check).</param>
/// <param name="Status">The status the plugin reported - the plugin, not the host, decides whether its license is valid.</param>
/// <param name="HostSignature">
/// What the host can tell about the file's signature: <c>trusted</c> (a trusted publisher key verifies it), <c>invalid</c> (the
/// key is trusted but the signature does not verify), or <c>unknown</c> (the key is not in the trust store).
/// </param>
public sealed record PluginLicenseInfo(
    bool Installed,
    bool Licensed,
    string? FileName,
    string? Sha256,
    DateTimeOffset? UploadedAt,
    string? UploadedBy,
    string? LicenseId,
    string? Licensee,
    DateTimeOffset? ExpiresAt,
    string? BoundInstanceId,
    IReadOnlyList<string> Features,
    string? HostSignature,
    PluginLicenseStatus? Status);

/// <summary>
/// License files of plugins: administrators upload and remove them (audited); the host stores them in the management database and
/// hands them to the plugin (<see cref="IPluginHost.ReadLicenseFileAsync"/>), which verifies them with its embedded publisher key.
/// After each change the plugin is asked to re-evaluate its license.
/// </summary>
public sealed partial class PluginLicenseService(ContextIndexDbContext db, PluginRuntime runtime, PluginTrustStore trust, IAuditLog audit)
{
    public async Task<PluginLicenseInfo> GetAsync(string pluginId, CancellationToken cancellationToken)
    {
        var rows = await db.PluginLicenses.AsNoTracking().Where(l => l.PluginId == pluginId && l.RemovedAt == null).ToListAsync(cancellationToken);
        return await DescribeAsync(pluginId, rows.OrderByDescending(r => r.UploadedAt).FirstOrDefault(), cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, PluginLicenseInfo>> GetAllAsync(IEnumerable<string> pluginIds, CancellationToken cancellationToken)
    {
        var ids = pluginIds.Distinct(StringComparer.Ordinal).ToList();
        var rows = (await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).ToListAsync(cancellationToken))
            .GroupBy(l => l.PluginId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.UploadedAt).First(), StringComparer.Ordinal);
        var result = new Dictionary<string, PluginLicenseInfo>(StringComparer.Ordinal);
        foreach (var id in ids.Concat(rows.Keys).Distinct(StringComparer.Ordinal))
            result[id] = await DescribeAsync(id, rows.GetValueOrDefault(id), cancellationToken);
        return result;
    }

    public async Task<PluginLicenseInfo> UploadAsync(AccessScope scope, string pluginId, byte[] content, string? fileName, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        ValidatePluginId(pluginId);
        if (content.Length == 0 || content.Length > LicenseIssuer.MaxLicenseBytes)
            throw ValidationException.For("license", "A license file has 1 byte to 64 KB.");
        string text;
        try { text = new UTF8Encoding(false, true).GetString(content); }
        catch (DecoderFallbackException) { throw ValidationException.For("license", "The license file is not UTF-8 text."); }
        var (document, payload) = LicenseVerifier.Peek(content);
        if (document is null || payload is null) throw ValidationException.For("license", "This is not a ContextIndex license file.");
        if (!string.Equals(payload.PluginId, pluginId, StringComparison.Ordinal))
            throw ValidationException.For("license", $"The license is for the plugin '{Clip(payload.PluginId)}', not for '{pluginId}'.");
        var hash = Convert.ToHexStringLower(SHA256.HashData(content));
        var now = DateTimeOffset.UtcNow;
        foreach (var old in await db.PluginLicenses.Where(l => l.PluginId == pluginId && l.RemovedAt == null).ToListAsync(cancellationToken))
        {
            old.RemovedAt = now;
            old.RemovedBy = scope.DisplayName + " (replaced)";
        }
        db.PluginLicenses.Add(new PluginLicenseFile
        {
            PluginId = pluginId, Content = text, Sha256 = hash, FileName = CleanName(fileName), LicenseId = Clip(payload.LicenseId), Licensee = Clip(payload.Licensee),
            ExpiresAt = payload.ExpiresAt, UploadedBy = scope.DisplayName, UploadedById = scope.UserId, UploadedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.uploaded", pluginId, true,
            $"license {Clip(payload.LicenseId)} for {Clip(payload.Licensee)}" + (payload.ExpiresAt is { } until ? $", expires {until:u}" : ", perpetual") +
            (payload.InstanceId is { } bound ? $", bound to {Clip(bound)}" : ", not bound to an installation") + $"; sha256 {hash}", cancellationToken);
        await runtime.RunLicenseCheckAsync(pluginId, cancellationToken);
        return await GetAsync(pluginId, cancellationToken);
    }

    public async Task<PluginLicenseInfo> RemoveAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        ValidatePluginId(pluginId);
        var rows = await db.PluginLicenses.Where(l => l.PluginId == pluginId && l.RemovedAt == null).ToListAsync(cancellationToken);
        if (rows.Count == 0) throw new NotFoundException("No license is installed for this plugin.");
        foreach (var row in rows)
        {
            row.RemovedAt = DateTimeOffset.UtcNow;
            row.RemovedBy = scope.DisplayName;
        }
        await db.SaveChangesAsync(cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.license.removed", pluginId, true,
            $"license {rows[0].LicenseId} for {rows[0].Licensee} (sha256 {rows[0].Sha256}); the plugin's data is kept", cancellationToken);
        await runtime.RunLicenseCheckAsync(pluginId, cancellationToken);
        return await GetAsync(pluginId, cancellationToken);
    }

    private async Task<PluginLicenseInfo> DescribeAsync(string pluginId, PluginLicenseFile? row, CancellationToken cancellationToken)
    {
        var status = runtime.LicenseStatus(pluginId);
        var licensed = runtime.HasLicenseCheck(pluginId);
        if (row is null) return new PluginLicenseInfo(false, licensed, null, null, null, null, null, null, null, null, [], null, status);
        var bytes = Encoding.UTF8.GetBytes(row.Content);
        var (document, payload) = LicenseVerifier.Peek(bytes);
        string? hostSignature = null;
        if (document is not null)
        {
            var lookup = await trust.LookupAsync(cancellationToken);
            var key = lookup(document.KeyFingerprint ?? "");
            hostSignature = key is null ? "unknown"
                : new LicenseVerifier(Convert.ToBase64String(key.SubjectPublicKeyInfo)).Verify(bytes, pluginId, payload?.InstanceId, DateTimeOffset.UtcNow).State
                    is PluginLicenseStates.Invalid ? "invalid" : "trusted";
        }
        return new PluginLicenseInfo(true, licensed, row.FileName, row.Sha256, row.UploadedAt, row.UploadedBy, row.LicenseId, row.Licensee, row.ExpiresAt,
            payload?.InstanceId, payload?.Features ?? [], hostSignature, status);
    }

    private static void ValidatePluginId(string pluginId)
    {
        if (pluginId is null || pluginId.Length > 100 || !PluginIdPattern().IsMatch(pluginId))
            throw ValidationException.For("pluginId", "A plugin id has 1-100 lower-case letters and digits separated by '.' or '-'.");
    }

    private static string? CleanName(string? fileName)
    {
        var name = new string(Path.GetFileName(fileName ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length == 0 ? null : name.Length > 256 ? name[..256] : name;
    }

    private static string Clip(string? value)
    {
        var text = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray());
        return text.Length > 200 ? text[..200] : text;
    }

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex PluginIdPattern();
}
