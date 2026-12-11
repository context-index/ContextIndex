// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>How the customer e-mail of a format-2 license is matched against the accounts of this installation.</summary>
public static class LicenseEmailRules
{
    /// <summary>The license e-mail must be the e-mail of an enabled administrator account (default).</summary>
    public const string AnyAdministrator = "any-administrator";
    /// <summary>The license e-mail must be the e-mail of one chosen account (<see cref="PluginLicenseOptions.UserId"/>).</summary>
    public const string SpecificUser = "specific-user";

    public static readonly IReadOnlyList<string> All = [AnyAdministrator, SpecificUser];
}

/// <summary>Installation-wide license settings (stored in <c>ci_settings</c>, key <c>plugins.license.options</c>).</summary>
/// <param name="ExpiryWarningDays">Notify administrators this many days before a license expires (1-365; default 30), again 7 days and 1 day before.</param>
/// <param name="EmailRule">One of <see cref="LicenseEmailRules"/>.</param>
/// <param name="UserId">The account for <see cref="LicenseEmailRules.SpecificUser"/>.</param>
public sealed record PluginLicenseOptions(int ExpiryWarningDays = 30, string EmailRule = LicenseEmailRules.AnyAdministrator, string? UserId = null)
{
    public const string SettingKey = "plugins.license.options";
}

/// <summary>Result of matching a license or seat e-mail with an account.</summary>
/// <param name="Account">The matched account's display name (or user name); null when nothing matched.</param>
/// <param name="Reason">Why it matched or not (English, shown to administrators).</param>
public sealed record LicenseAccountMatch(bool Matched, string? Account, string Reason);

/// <summary>
/// Matches license and seat e-mails with accounts. Today the only provider is <see cref="LocalLicenseAccountProvider"/> (the user
/// accounts of this installation); a ContextIndex cloud account provider is planned and plugs in here (provider id <c>cloud</c>) without
/// changing the license format, the plugins or the host's bundle.
/// </summary>
public interface ILicenseAccountProvider
{
    /// <summary>Provider id reported to plugins (<see cref="LicenseAccountConfirmation.Provider"/>).</summary>
    string Id { get; }

    /// <summary>Matches the license's customer e-mail under the rule of <paramref name="options"/>.</summary>
    Task<LicenseAccountMatch> MatchCustomerAsync(string email, PluginLicenseOptions options, CancellationToken cancellationToken);

    /// <summary>Matches a seat e-mail: an enabled account of the installation (any role).</summary>
    Task<LicenseAccountMatch> MatchSeatAsync(string email, CancellationToken cancellationToken);
}

/// <summary>The local organization accounts (ContextIndex users of this installation) as license accounts.</summary>
public sealed class LocalLicenseAccountProvider(ContextIndexDbContext db) : ILicenseAccountProvider
{
    public const string ProviderId = "local";

    public string Id => ProviderId;

    public async Task<LicenseAccountMatch> MatchCustomerAsync(string email, PluginLicenseOptions options, CancellationToken cancellationToken)
    {
        // A free Personal licence issued without an account carries a placeholder e-mail (contract of the ContextIndex Cloud): it belongs to the
        // installation itself, which proves it with its hardware-bound seat certificate.
        if (LicenseEditions.IsAnonymousPersonalEmail(email))
            return new(true, "this installation", "A free Personal licence issued to this installation without an account (confirmed by this installation's seat).");
        var normalized = email.Trim().ToUpperInvariant();
        if (options.EmailRule == LicenseEmailRules.SpecificUser)
        {
            var user = options.UserId is null ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == options.UserId, cancellationToken);
            if (user is null) return new(false, null, "The account chosen in the license settings does not exist any more.");
            if (!user.IsEnabled) return new(false, Name(user), $"The chosen account {Name(user)} is disabled.");
            return user.NormalizedEmail == normalized
                ? new(true, Name(user), $"Matches the chosen account {Name(user)}.")
                : new(false, Name(user), $"The chosen account {Name(user)} has another e-mail address.");
        }
        var administrators = await (from u in db.Users.AsNoTracking()
                                    join ur in db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                                    join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                    where r.Name == Roles.Administrator && u.NormalizedEmail == normalized
                                    select u).ToListAsync(cancellationToken);
        var enabled = administrators.FirstOrDefault(u => u.IsEnabled);
        if (enabled is not null) return new(true, Name(enabled), $"Matches the administrator account {Name(enabled)}.");
        if (administrators.Count > 0) return new(false, Name(administrators[0]), $"The administrator account {Name(administrators[0])} is disabled.");
        var other = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
        return other is null
            ? new(false, null, "No account of this installation has this e-mail address.")
            : new(false, Name(other), $"The account {Name(other)} has this e-mail address but is not an administrator.");
    }

    public async Task<LicenseAccountMatch> MatchSeatAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = email.Trim().ToUpperInvariant();
        var users = await db.Users.AsNoTracking().Where(u => u.NormalizedEmail == normalized).ToListAsync(cancellationToken);
        var enabled = users.FirstOrDefault(u => u.IsEnabled);
        if (enabled is not null) return new(true, Name(enabled), $"Matches the account {Name(enabled)}.");
        return users.Count > 0
            ? new(false, Name(users[0]), $"The account {Name(users[0])} is disabled.")
            : new(false, null, "No account of this installation has this e-mail address.");
    }

    private static string Name(ApplicationUser user) => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? user.Id : user.DisplayName;
}

/// <summary>
/// The key pair of this installation (ECDSA P-256): it signs seat activation requests and deactivation receipts so the publisher
/// can tell they come from this installation and were not edited. Created on first use; the private key is stored in
/// <c>ci_settings</c> (key <c>instance.signing-key</c>) encrypted with ASP.NET Core Data Protection and never leaves the installation.
/// </summary>
public sealed class InstallationKey(IServiceScopeFactory scopes, IDataProtectionProvider protection, ILogger<InstallationKey> logger)
{
    public const string SettingKey = "instance.signing-key";
    private const string Purpose = "ContextIndex.Plugins.InstallationKey.v1";
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <summary>The installation key (the caller disposes it), creating it when there is none or it cannot be decrypted any more.</summary>
    public async Task<ECDsa> LoadAsync(CancellationToken cancellationToken = default)
    {
        var protector = protection.CreateProtector(Purpose);
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);
            if (row is not null)
            {
                try
                {
                    var key = ECDsa.Create();
                    key.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(row.Value)), out _);
                    return key;
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException)
                {
                    logger.LogWarning("The installation key cannot be decrypted (the data protection key ring changed); a new installation key is created. " +
                                      "Seat files signed with the old key stay valid at the publisher; new ones carry the new key.");
                }
            }
            var created = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var value = protector.Protect(Convert.ToBase64String(created.ExportPkcs8PrivateKey()));
            if (row is null) db.Settings.Add(new SettingEntry { Key = SettingKey, Value = value, UpdatedBy = "system" });
            else row.Value = value;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Another server created it at the same time: use theirs.
                created.Dispose();
                db.ChangeTracker.Clear();
                var theirs = await db.Settings.AsNoTracking().FirstAsync(s => s.Key == SettingKey, cancellationToken);
                var key = ECDsa.Create();
                key.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(theirs.Value)), out _);
                return key;
            }
            return created;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>SHA-256 fingerprint of the installation's public key (creates the key when needed).</summary>
    public async Task<string> FingerprintAsync(CancellationToken cancellationToken = default)
    {
        using var key = await LoadAsync(cancellationToken);
        return PublisherKeys.Fingerprint(key.ExportSubjectPublicKeyInfo());
    }
}

/// <summary>A seat certificate imported on this installation.</summary>
/// <param name="Content">Base64 of the <c>.ciseat</c> file.</param>
/// <param name="Source"><c>file</c> (imported by an administrator) or <c>online</c> (from the publisher's license service).</param>
public sealed record SeatCertificateRecord(string CertificateId, string Content, DateTimeOffset ImportedAt, string ImportedBy, string Source = "file",
    DateTimeOffset? DeactivatedAt = null, string? DeactivatedBy = null, string? DeactivationReason = null, string? ReceiptId = null, string? Receipt = null);

/// <summary>A reserved seat of the license (no installation assigned) that this installation activated locally.</summary>
public sealed record SeatClaimRecord(int Seat, string Email, DateTimeOffset ClaimedAt, string ClaimedBy,
    DateTimeOffset? ReleasedAt = null, string? ReleasedBy = null, string? ReceiptId = null, string? Receipt = null);

/// <summary>A seat the license assigns to this installation that an administrator released (deactivated) for use elsewhere.</summary>
public sealed record SeatReleaseRecord(int Seat, DateTimeOffset ReleasedAt, string ReleasedBy, string ReceiptId, string Receipt);

/// <summary>The seat state of one subscription on this installation (stored in <c>ci_settings</c>, key <c>plugins.license.seats.&lt;hash&gt;</c>).</summary>
public sealed record LicenseSeatState
{
    public string Subscription { get; init; } = "";
    public List<SeatCertificateRecord> Certificates { get; init; } = [];
    public List<SeatClaimRecord> Claims { get; init; } = [];
    public List<SeatReleaseRecord> Releases { get; init; } = [];

    public const string KeyPrefix = "plugins.license.seats.";

    public static string KeyFor(string subscription) =>
        KeyPrefix + Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(subscription)))[..32];

    /// <summary>Seat certificates that are not deactivated.</summary>
    [JsonIgnore] public IEnumerable<SeatCertificateRecord> ActiveCertificates => Certificates.Where(c => c.DeactivatedAt is null);
    [JsonIgnore] public IEnumerable<SeatClaimRecord> ActiveClaims => Claims.Where(c => c.ReleasedAt is null);
}

/// <summary>Reads and writes <see cref="LicenseSeatState"/> and <see cref="PluginLicenseOptions"/> in <c>ci_settings</c>.</summary>
internal static class LicenseSettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static async Task<LicenseSeatState> ReadSeatsAsync(ContextIndexDbContext db, string subscription, CancellationToken cancellationToken)
    {
        var key = LicenseSeatState.KeyFor(subscription);
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        LicenseSeatState? state = null;
        if (row is not null)
        {
            try { state = JsonSerializer.Deserialize<LicenseSeatState>(row.Value, Json); }
            catch (JsonException) { state = null; }
        }
        return state is not null && state.Subscription == subscription ? state : new LicenseSeatState { Subscription = subscription };
    }

    public static async Task WriteSeatsAsync(ContextIndexDbContext db, LicenseSeatState state, string actor, CancellationToken cancellationToken)
    {
        var key = LicenseSeatState.KeyFor(state.Subscription);
        var value = JsonSerializer.Serialize(state, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) db.Settings.Add(new SettingEntry { Key = key, Value = value, UpdatedBy = PluginAccess.Limit(actor, 256) });
        else
        {
            row.Value = value;
            row.UpdatedBy = PluginAccess.Limit(actor, 256);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public static async Task<PluginLicenseOptions> ReadOptionsAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == PluginLicenseOptions.SettingKey, cancellationToken);
        if (row is null) return new PluginLicenseOptions();
        try { return JsonSerializer.Deserialize<PluginLicenseOptions>(row.Value, Json) ?? new PluginLicenseOptions(); }
        catch (JsonException) { return new PluginLicenseOptions(); }
    }

    public static async Task WriteOptionsAsync(ContextIndexDbContext db, PluginLicenseOptions options, string actor, CancellationToken cancellationToken)
    {
        var value = JsonSerializer.Serialize(options, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == PluginLicenseOptions.SettingKey, cancellationToken);
        if (row is null) db.Settings.Add(new SettingEntry { Key = PluginLicenseOptions.SettingKey, Value = value, UpdatedBy = PluginAccess.Limit(actor, 256) });
        else
        {
            row.Value = value;
            row.UpdatedBy = PluginAccess.Limit(actor, 256);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public static ValidationException Invalid(string field, string message) => ValidationException.For(field, message);
}
