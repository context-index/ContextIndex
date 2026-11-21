namespace ContextIndex.Infrastructure.Configuration;

/// <summary>
/// Ways to support the ContextIndex project (<c>ContextIndex:Support</c>). The links belong to the project maintainers and are the
/// same for every installation; administrators of a deployment can hide the page with <see cref="Enabled"/>. Empty links are not
/// shown. Nothing is fetched from the internet: the page only renders the configured links and sponsor names.
/// </summary>
public sealed class SupportOptions
{
    /// <summary>Show the "Support ContextIndex" page and navigation entry to all signed-in users.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>GitHub Sponsors user or organization name (or the full https://github.com/sponsors/... URL).</summary>
    public string? GitHubSponsors { get; set; }

    /// <summary>PayPal.Me name (or a full https://paypal.me/... or https://www.paypal.com/... donation URL).</summary>
    public string? PayPal { get; set; }

    /// <summary>
    /// Show the maintainers' PayPal QR code (bundled image, scanned with the PayPal app on a phone) as a card without a link. Used while no
    /// browser-friendly PayPal link exists; ignored when <see cref="PayPal"/> is set.
    /// </summary>
    public bool PayPalQrCode { get; set; }

    /// <summary>Buy Me a Coffee page name (or the full https://buymeacoffee.com/... URL).</summary>
    public string? BuyMeACoffee { get; set; }

    /// <summary>Stripe Payment Link (https://buy.stripe.com/... or https://donate.stripe.com/...).</summary>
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
