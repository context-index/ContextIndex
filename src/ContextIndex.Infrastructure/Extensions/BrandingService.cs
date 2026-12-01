// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>A validated image of the effective branding.</summary>
public sealed record BrandingAsset(string MediaType, byte[] Content, string ETag);

/// <summary>The branding in use after validation (every member null: the ContextIndex brand).</summary>
public sealed record EffectiveBranding
{
    public static EffectiveBranding Default { get; } = new();

    /// <summary>The contribution that provides it (null: built in).</summary>
    public string? Source { get; init; }
    public string? ProductName { get; init; }
    public BrandingAsset? Logo { get; init; }
    public BrandingAsset? LogoDark { get; init; }
    public BrandingAsset? Favicon { get; init; }
    /// <summary>Generated style sheet of the tokens (null: none).</summary>
    public string? ThemeCss { get; init; }
    public string? ThemeCssETag { get; init; }
    public string? Footer { get; init; }
    public string? EmailSenderName { get; init; }
    public byte[]? EmailLogoPng { get; init; }
    public string? EmailAccent { get; init; }
    public string? SignInHeadline { get; init; }
    public string? SignInMessage { get; init; }
    /// <summary>What was dropped and why (administration page).</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    public bool IsCustom => Source is not null;
}

/// <summary>
/// The <c>branding</c> extension point: reads the selected branding provider, validates and sanitizes its profile and serves the result to the
/// web host (title, logo, icon, theme style sheet, footer, sign-in page) and the e-mail layout. Invalid parts are dropped (reported on the
/// administration page); without a selected, licensed provider everything is the ContextIndex brand.
/// </summary>
public sealed partial class BrandingService(IExtensionPointResolver resolver, ExtensionUsageMeter? meter = null)
{
    public const int MaxLogoBytes = 256 * 1024;
    public const int MaxFaviconBytes = 64 * 1024;
    public const int MaxEmailLogoBytes = 128 * 1024;
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);

    private readonly Lock gate = new();
    private (string? Key, DateTimeOffset At, EffectiveBranding Value) cached = (null, DateTimeOffset.MinValue, EffectiveBranding.Default);

    /// <summary>The branding in use (refreshed at most once a minute, and at once when the selection changes).</summary>
    public EffectiveBranding Current
    {
        get
        {
            var provider = resolver.Resolve<IBrandingProvider>(PluginExtensionPoints.Branding);
            lock (gate)
            {
                if (cached.Key == provider?.Key && DateTimeOffset.UtcNow - cached.At < RefreshInterval) return cached.Value;
            }
            var value = provider is null ? EffectiveBranding.Default : Build(provider);
            lock (gate) cached = (provider?.Key, DateTimeOffset.UtcNow, value);
            return value;
        }
    }

    /// <summary>The display name of the product: the branding's, else "ContextIndex".</summary>
    public string ProductName => Current.ProductName ?? "ContextIndex";

    private EffectiveBranding Build(ActiveExtension<IBrandingProvider> provider)
    {
        BrandingProfile profile;
        try { profile = provider.Extension.GetBranding() ?? new BrandingProfile(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.Branding, provider.Key, "Reading the branding failed: " + ex.GetType().Name);
            return EffectiveBranding.Default;
        }
        meter?.Count("branding.custom");
        var problems = new List<string>();
        var css = ThemeCss(profile.Tokens, profile.DarkTokens, problems);
        return new EffectiveBranding
        {
            Source = provider.Key,
            ProductName = Text(profile.ProductName, 60, "productName", problems),
            Logo = Image(profile.Logo, MaxLogoBytes, ["image/svg+xml", "image/png"], "logo", problems),
            LogoDark = Image(profile.LogoDark, MaxLogoBytes, ["image/svg+xml", "image/png"], "logoDark", problems),
            Favicon = Image(profile.Favicon, MaxFaviconBytes, ["image/svg+xml", "image/png", "image/x-icon"], "favicon", problems),
            ThemeCss = css,
            ThemeCssETag = css is null ? null : ETag(Encoding.UTF8.GetBytes(css)),
            Footer = Text(profile.Footer, 200, "footer", problems),
            EmailSenderName = Text(profile.Email?.SenderName, 60, "email.senderName", problems),
            EmailLogoPng = profile.Email?.LogoPng is { } png && Image(new BrandingImage("image/png", png), MaxEmailLogoBytes, ["image/png"], "email.logoPng", problems) is { } logo
                ? logo.Content : null,
            EmailAccent = profile.Email?.AccentColor is { } accent ? (HexColor().IsMatch(accent) ? accent : Drop<string>("email.accentColor must be #rrggbb.", problems)) : null,
            SignInHeadline = Text(profile.SignIn?.Headline, 200, "signIn.headline", problems),
            SignInMessage = Text(profile.SignIn?.Message, 200, "signIn.message", problems),
            Problems = problems,
        };
    }

    /// <summary>Plain text without control characters, at most <paramref name="max"/> characters; null when empty.</summary>
    internal static string? Text(string? value, int max, string field, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (text.Length <= max) return text;
        problems.Add($"{field} is longer than {max} characters; it was shortened.");
        return text[..max];
    }

    /// <summary>An image whose type is allowed and whose bytes match it (PNG signature, ICO header, SVG without script or event handlers).</summary>
    internal static BrandingAsset? Image(BrandingImage? image, int maxBytes, string[] types, string field, List<string> problems)
    {
        if (image?.Content is not { Length: > 0 } bytes) return null;
        if (!types.Contains(image.MediaType, StringComparer.Ordinal)) return Drop<BrandingAsset>($"{field}: the type {image.MediaType} is not allowed.", problems);
        if (bytes.Length > maxBytes) return Drop<BrandingAsset>($"{field} is larger than {maxBytes / 1024} KB.", problems);
        var valid = image.MediaType switch
        {
            "image/png" => bytes.AsSpan().StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            "image/x-icon" => bytes.Length > 6 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0,
            "image/svg+xml" => SafeSvg(bytes),
            _ => false,
        };
        return valid ? new BrandingAsset(image.MediaType, bytes, ETag(bytes)) : Drop<BrandingAsset>($"{field} is not a valid or safe {image.MediaType} image.", problems);
    }

    /// <summary>An SVG document without scripts, event handlers, external references or foreign objects.</summary>
    internal static bool SafeSvg(byte[] bytes)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return false; }
        return text.Contains("<svg", StringComparison.OrdinalIgnoreCase) && !UnsafeSvg().IsMatch(text);
    }

    /// <summary>The style sheet of the tokens: <c>--ci-*</c> names with colour values only (light under :root, dark under the dark theme).</summary>
    internal static string? ThemeCss(IReadOnlyDictionary<string, string>? light, IReadOnlyDictionary<string, string>? dark, List<string> problems)
    {
        var lightRules = Rules(light, problems);
        var darkRules = Rules(dark, problems);
        if (lightRules.Length == 0 && darkRules.Length == 0) return null;
        var css = new StringBuilder("/* Branding (extension point branding) */\n");
        // Tokens apply to both themes (the design system sets its tokens per [data-theme]); dark tokens override them in the dark theme.
        if (lightRules.Length > 0) css.Append(":root, [data-theme] {").Append(lightRules).Append("}\n");
        if (darkRules.Length > 0) css.Append("[data-theme=\"dark\"] {").Append(darkRules).Append("}\n");
        return css.ToString();
    }

    /// <summary>A <c>--ci-*</c> design token with a colour value (hex, rgb(a), hsl(a)): what branding and plugin themes may set.</summary>
    internal static bool IsColorToken(string? name, string? value) =>
        TokenName().IsMatch(name ?? "") && (HexColor().IsMatch(value ?? "") || FunctionColor().IsMatch(value ?? ""));

    private static string Rules(IReadOnlyDictionary<string, string>? tokens, List<string> problems)
    {
        var rules = new StringBuilder();
        foreach (var (name, value) in (tokens ?? new Dictionary<string, string>()).Take(200))
        {
            if (!TokenName().IsMatch(name ?? "") || !(HexColor().IsMatch(value ?? "") || FunctionColor().IsMatch(value ?? "")))
            {
                problems.Add($"The token '{(name is { Length: > 60 } ? name[..60] : name)}' was dropped (a --ci-* name with a colour value is required).");
                continue;
            }
            rules.Append(' ').Append(name).Append(": ").Append(value).Append(';');
        }
        return rules.ToString();
    }

    private static T? Drop<T>(string problem, List<string> problems) where T : class
    {
        problems.Add(problem);
        return null;
    }

    private static string ETag(byte[] bytes) => "\"" + Convert.ToHexStringLower(SHA256.HashData(bytes))[..16] + "\"";

    [GeneratedRegex("^--ci-[a-z0-9-]{1,60}$")]
    private static partial Regex TokenName();

    [GeneratedRegex("^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexColor();

    [GeneratedRegex(@"^(rgb|rgba|hsl|hsla)\(\s*[0-9.%\s,/-]{1,60}\)$")]
    private static partial Regex FunctionColor();

    [GeneratedRegex(@"<\s*script|<\s*foreignObject|\son[a-z]+\s*=|javascript:|(xlink:)?href\s*=\s*[""']\s*(https?:|//|data:)|<!ENTITY|@import|url\(\s*[""']?\s*(https?:|//)",
        RegexOptions.IgnoreCase)]
    private static partial Regex UnsafeSvg();
}
