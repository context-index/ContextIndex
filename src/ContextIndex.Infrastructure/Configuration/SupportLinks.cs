// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Configuration;

/// <summary>Kinds of support links.</summary>
public enum SupportLinkKind
{
    GitHubSponsors,
    PayPal,
    BuyMeACoffee,
    Stripe,
}

/// <summary>A validated support link.</summary>
public sealed record SupportLink(SupportLinkKind Kind, Uri Url);

/// <summary>A validated sponsor (name always set; URL only when it is an https link).</summary>
public sealed record Sponsor(string Name, Uri? Url, string Tier);

/// <summary>
/// Turns <see cref="SupportOptions"/> into links that are safe to render: only https URLs on the provider's own hosts are accepted
/// (a typo or a manipulated setting cannot turn a "Donate" button into a link to an arbitrary site); plain account names are
/// expanded to the provider's URL. Invalid entries are dropped.
/// </summary>
public static class SupportLinks
{
    /// <summary>Sponsor tiers in display order.</summary>
    public static readonly IReadOnlyList<string> Tiers = ["gold", "silver", "bronze", "backer"];

    public static IReadOnlyList<SupportLink> Resolve(SupportOptions options)
    {
        var links = new List<SupportLink>();
        Add(links, SupportLinkKind.GitHubSponsors, options.GitHubSponsors, "https://github.com/sponsors/", ["github.com"],
            u => u.AbsolutePath.StartsWith("/sponsors/", StringComparison.OrdinalIgnoreCase) && u.AbsolutePath.Length > "/sponsors/".Length);
        Add(links, SupportLinkKind.PayPal, options.PayPal, "https://paypal.me/", ["paypal.me", "www.paypal.me", "paypal.com", "www.paypal.com"]);
        Add(links, SupportLinkKind.BuyMeACoffee, options.BuyMeACoffee, "https://buymeacoffee.com/", ["buymeacoffee.com", "www.buymeacoffee.com"]);
        Add(links, SupportLinkKind.Stripe, options.Stripe, null, ["buy.stripe.com", "donate.stripe.com"]);
        return links;
    }

    public static IReadOnlyList<Sponsor> Sponsors(SupportOptions options) =>
        options.Sponsors
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .Select(s => new Sponsor(s.Name.Trim(), HttpsUrl(s.Url), NormalizeTier(s.Tier)))
            .OrderBy(s => IndexOfTier(s.Tier))
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static int IndexOfTier(string tier)
    {
        for (var i = 0; i < Tiers.Count; i++)
            if (Tiers[i] == tier) return i;
        return Tiers.Count;
    }

    private static string NormalizeTier(string? tier)
    {
        var value = tier?.Trim().ToLowerInvariant();
        return value is not null && Tiers.Contains(value) ? value : "backer";
    }

    private static Uri? HttpsUrl(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
            ? uri
            : null;

    private static void Add(List<SupportLink> links, SupportLinkKind kind, string? value, string? accountPrefix, string[] hosts,
        Func<Uri, bool>? pathRule = null)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var text = value.Trim();
        Uri? uri;
        if (text.Contains("://", StringComparison.Ordinal)) uri = HttpsUrl(text);
        else if (accountPrefix is not null && IsAccountName(text)) uri = new Uri(accountPrefix + Uri.EscapeDataString(text));
        else return;
        if (uri is null || !hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase) || !uri.IsDefaultPort) return;
        if (pathRule is not null && !pathRule(uri)) return;
        links.Add(new SupportLink(kind, uri));
    }

    private static bool IsAccountName(string text) =>
        text.Length is > 0 and <= 100 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
