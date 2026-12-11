// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// White-label branding (extension point <c>branding</c>): the product name, logo and icon, colour tokens, the footer, the e-mail layout and
/// the sign-in page. The host validates and sanitizes everything (sizes, image types, colour values, token names) and falls back to the
/// ContextIndex brand for whatever is missing or invalid. The licence and attribution notices of ContextIndex stay reachable (/license).
/// </summary>
public interface IBrandingProvider : IPluginExtension
{
    /// <summary>The branding (read when the provider is selected and when the host refreshes; cache it).</summary>
    BrandingProfile GetBranding();
}

/// <summary>A brand. Every member is optional.</summary>
public sealed record BrandingProfile
{
    /// <summary>The product name in titles, the sidebar, e-mails and the sign-in page (at most 60 characters).</summary>
    public string? ProductName { get; init; }

    /// <summary>The logo for light backgrounds: SVG or PNG, at most 256 KB.</summary>
    public BrandingImage? Logo { get; init; }

    /// <summary>The logo for dark backgrounds (default: <see cref="Logo"/>).</summary>
    public BrandingImage? LogoDark { get; init; }

    /// <summary>The browser icon: SVG, PNG or ICO, at most 64 KB.</summary>
    public BrandingImage? Favicon { get; init; }

    /// <summary>
    /// Design tokens: CSS custom properties of the design system (<c>--ci-*</c>) and colour values (<c>#rgb</c>, <c>#rrggbb</c>,
    /// <c>rgb()</c>/<c>hsl()</c>). Other names or values are dropped.
    /// </summary>
    public IReadOnlyDictionary<string, string> Tokens { get; init; } = new Dictionary<string, string>();

    /// <summary>Tokens for the dark theme (same rules).</summary>
    public IReadOnlyDictionary<string, string> DarkTokens { get; init; } = new Dictionary<string, string>();

    /// <summary>Footer line of the application and the e-mails (plain text, at most 200 characters).</summary>
    public string? Footer { get; init; }

    /// <summary>E-mail branding.</summary>
    public EmailBranding? Email { get; init; }

    /// <summary>Sign-in page.</summary>
    public SignInBranding? SignIn { get; init; }
}

/// <summary>An image: media type (<c>image/svg+xml</c>, <c>image/png</c>, <c>image/x-icon</c>) and bytes.</summary>
public sealed record BrandingImage(string MediaType, byte[] Content);

/// <summary>E-mail layout branding.</summary>
/// <param name="SenderName">The display name of the sender and the brand line (default: the product name).</param>
/// <param name="LogoPng">PNG logo (at most 128 KB) embedded in HTML e-mails.</param>
/// <param name="AccentColor">Accent colour of informational e-mails (<c>#rrggbb</c>).</param>
public sealed record EmailBranding(string? SenderName, byte[]? LogoPng, string? AccentColor);

/// <summary>Sign-in page branding (plain text, at most 200 characters each).</summary>
public sealed record SignInBranding(string? Headline, string? Message);
