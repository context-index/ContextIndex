// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Configuration;

/// <summary>
/// Ways to support the ContextIndex project (<c>ContextIndex:Support</c>). The links belong to the project maintainers and are the
/// same for every installation (defaults in <c>appsettings.json</c>); administrators of a deployment can hide the page and every link
/// with <see cref="Enabled"/>, or a single channel by setting it to an empty value. Nothing is fetched from the internet: the page only
/// renders the configured links (Buy Me a Coffee and Stripe as QR cards with codes encoded locally, the bundled PayPal QR code as a
/// card without a link, GitHub Sponsors and PayPal as buttons) and sponsor names.
/// </summary>
public sealed class SupportOptions
{
    /// <summary>Show the "Support ContextIndex" page and navigation entry to all signed-in users.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>GitHub Sponsors user or organization name (or the full https://github.com/sponsors/... URL); a "Sponsor on GitHub" button.</summary>
    public string? GitHubSponsors { get; set; }

    /// <summary>PayPal.Me name (or a full https://paypal.me/... or https://www.paypal.com/... donation URL); a button next to GitHub Sponsors.</summary>
    public string? PayPal { get; set; }

    /// <summary>
    /// Show the maintainers' PayPal QR code (bundled image, scanned with the PayPal app on a phone) as a card without a link. Used while no
    /// browser-friendly PayPal link exists; ignored when <see cref="PayPal"/> is set. On in <c>appsettings.json</c>; off when unset.
    /// </summary>
    public bool PayPalQrCode { get; set; }

    /// <summary>Buy Me a Coffee page name (or the full https://buymeacoffee.com/... URL); a card with a QR code.</summary>
    public string? BuyMeACoffee { get; set; }

    /// <summary>Stripe Payment Link (https://buy.stripe.com/... or https://donate.stripe.com/...); a card with a QR code.</summary>
    public string? Stripe { get; set; }

    /// <summary>Sponsors shown on the support page.</summary>
    public List<SponsorEntry> Sponsors { get; set; } = [];
}

/// <summary>A sponsor listed on the support page.</summary>
public sealed class SponsorEntry
{
    public string Name { get; set; } = "";

    /// <summary>Optional https link to the sponsor's website or profile.</summary>
    public string? Url { get; set; }

    /// <summary><c>gold</c>, <c>silver</c>, <c>bronze</c> or <c>backer</c> (default).</summary>
    public string? Tier { get; set; }
}
