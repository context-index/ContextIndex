// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;

namespace ContextIndex.Plugins.Licensing;

/// <summary>A reserved seat (listed in the license without an installation) that an administrator activated on this installation.</summary>
public sealed record LicenseSeatClaim(int Seat, string Email, DateTimeOffset ClaimedAt);

/// <summary>
/// The host's confirmation that the e-mails of a format-2 license belong to accounts of the installation. It is not signed: the host
/// (ContextIndex itself, source-available) vouches for it. Today the provider is <c>local</c> (the installation's user accounts);
/// a ContextIndex cloud account provider can confirm the same fields later.
/// </summary>
/// <param name="Provider">Who matched the e-mails (<c>local</c>).</param>
/// <param name="CustomerEmail">The license's customer e-mail as matched.</param>
/// <param name="CustomerMatched">The customer e-mail matched an account under <paramref name="Rule"/>.</param>
/// <param name="MatchedSeatEmails">Seat e-mails that matched an active account.</param>
/// <param name="Rule">The matching rule (<c>any-administrator</c>, <c>specific-user</c>).</param>
public sealed record LicenseAccountConfirmation(string Provider, string CustomerEmail, bool CustomerMatched, IReadOnlyList<string> MatchedSeatEmails, string? Rule);

/// <summary>The JSON of a license bundle (<see cref="LicenseBundle"/>).</summary>
public sealed record LicenseBundleDocument
{
    public const string FormatName = "contextindex-license-bundle";
    public string Format { get; init; } = FormatName;
    public int FormatVersion { get; init; } = 1;
    /// <summary>Base64 of the license file (<c>.cilic</c>).</summary>
    public string License { get; init; } = "";
    /// <summary>Base64 of every seat certificate imported for the license's subscription on this installation.</summary>
    public IReadOnlyList<string> SeatCertificates { get; init; } = [];
    public IReadOnlyList<LicenseSeatClaim> Claims { get; init; } = [];
    /// <summary>Seat numbers this installation released (deactivated) although the license still assigns them to it.</summary>
    public IReadOnlyList<int> ReleasedSeats { get; init; } = [];
    /// <summary>Seat certificates this installation deactivated.</summary>
    public IReadOnlyList<string> ReleasedCertificates { get; init; } = [];
    public LicenseAccountConfirmation? Account { get; init; }
    /// <summary>The persistent instance key of the data directory (<see cref="MachineFingerprint"/>: used in containers).</summary>
    public string? MachineKey { get; init; }
}

/// <summary>
/// What the host hands a plugin for a format-2 license (<c>IPluginHost.ReadLicenseFileAsync</c>, plugin API 1.3): the license file,
/// the seat certificates imported for it, local seat claims and releases, and the host's account confirmation. Format-1 licenses are
/// handed over unchanged, so plugins built with older versions of this package keep working.
/// </summary>
public sealed class LicenseBundle
{
    /// <summary>Largest bundle (the license, up to 16 seat certificates of 16 KB and the host's data).</summary>
    public const int MaxBytes = 512 * 1024;

    public required byte[] LicenseBytes { get; init; }
    public IReadOnlyList<byte[]> SeatCertificateBytes { get; init; } = [];
    public IReadOnlyList<LicenseSeatClaim> Claims { get; init; } = [];
    public IReadOnlyList<int> ReleasedSeats { get; init; } = [];
    public IReadOnlyList<string> ReleasedCertificates { get; init; } = [];
    public LicenseAccountConfirmation? Account { get; init; }
    public string? MachineKey { get; init; }

    /// <summary>The bundle, or null when <paramref name="file"/> is not a bundle (for example a plain license file).</summary>
    public static LicenseBundle? TryRead(byte[] file)
    {
        if (file.Length == 0 || file.Length > MaxBytes) return null;
        try
        {
            var document = JsonSerializer.Deserialize(file, LicensingJson.Default.LicenseBundleDocument);
            if (document is null || document.Format != LicenseBundleDocument.FormatName || document.FormatVersion != 1) return null;
            return new LicenseBundle
            {
                LicenseBytes = Convert.FromBase64String(document.License),
                SeatCertificateBytes = document.SeatCertificates.Take(64).Select(Convert.FromBase64String).ToList(),
                Claims = document.Claims,
                ReleasedSeats = document.ReleasedSeats,
                ReleasedCertificates = document.ReleasedCertificates,
                Account = document.Account,
                MachineKey = document.MachineKey,
            };
        }
        catch (Exception ex) when (ex is JsonException or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(new LicenseBundleDocument
    {
        License = Convert.ToBase64String(LicenseBytes),
        SeatCertificates = SeatCertificateBytes.Select(Convert.ToBase64String).ToList(),
        Claims = Claims,
        ReleasedSeats = ReleasedSeats,
        ReleasedCertificates = ReleasedCertificates,
        Account = Account,
        MachineKey = MachineKey,
    }, LicensingJson.Default.LicenseBundleDocument);
}
