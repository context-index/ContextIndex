// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Brand (docs/brand/README.md): the mark and wordmark components in all colour variants, the sidebar and sign-in brand, and the
/// icon, manifest and font assets the host page references.
/// </summary>
public sealed class BrandTests : IAsyncDisposable
{
    private const string FramePath = "M46 12H23a11 11 0 0 0-11 11v18a11 11 0 0 0 11 11h23";
    private const string LinesPath = "M24 24h28M24 32h18M24 40h10";

    private static readonly string Root = TestHost.RepositoryRoot();
    private static readonly string WebRoot = Path.Combine(Root, "src", "ContextIndex.Web");
    private static readonly string StaticRoot = Path.Combine(WebRoot, "wwwroot");
    private readonly BunitContext context = TestHost.Create();

    public BrandTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    [Theory]
    [InlineData(BrandTheme.Auto, "auto", "#5EEAD4", "#E6E8EE", "#A78BFA")]
    [InlineData(BrandTheme.Dark, "dark", "#5EEAD4", "#E6E8EE", "#A78BFA")]
    [InlineData(BrandTheme.Light, "light", "#0E8F7E", "#0F1420", "#6D4FD8")]
    [InlineData(BrandTheme.Mono, "mono", "currentColor", "currentColor", "currentColor")]
    public void Mark_has_the_brand_geometry_and_the_colours_of_its_variant(BrandTheme theme, string name, string frame, string lines, string dot)
    {
        var cut = context.Render<BrandMark>(p => p.Add(c => c.Theme, theme).Add(c => c.Size, 48));

        var svg = One(cut, "svg.ci-brand-mark");
        Assert.Equal("0 0 64 64", svg.GetAttribute("viewBox"));
        Assert.Equal("48", svg.GetAttribute("width"));
        Assert.Equal("48", svg.GetAttribute("height"));
        Assert.Equal(name, svg.GetAttribute("data-brand-theme"));
        var framePath = One(cut, ".ci-brand-frame");
        Assert.Equal(FramePath, framePath.GetAttribute("d"));
        Assert.Equal("6", framePath.GetAttribute("stroke-width"));
        Assert.Equal(frame, framePath.GetAttribute("stroke"));
        var linesPath = One(cut, ".ci-brand-lines");
        Assert.Equal(LinesPath, linesPath.GetAttribute("d"));
        Assert.Equal("4", linesPath.GetAttribute("stroke-width"));
        Assert.Equal(lines, linesPath.GetAttribute("stroke"));
        var circle = One(cut, "circle.ci-brand-dot");
        Assert.Equal(("43", "40", "3.6"), (circle.GetAttribute("cx"), circle.GetAttribute("cy"), circle.GetAttribute("r")));
        Assert.Equal(dot, circle.GetAttribute("fill"));
        // Decorative by default; never a directional icon (not mirrored on right-to-left pages).
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Null(svg.GetAttribute("role"));
        Assert.DoesNotContain("ci-icon-flip", svg.ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void Mark_with_a_label_is_an_image_with_that_name()
    {
        var cut = context.Render<BrandMark>(p => p.Add(c => c.Label, "ContextIndex"));

        var svg = One(cut, "svg");
        Assert.Equal("img", svg.GetAttribute("role"));
        Assert.Equal("ContextIndex", svg.GetAttribute("aria-label"));
        Assert.Null(svg.GetAttribute("aria-hidden"));
    }

    [Fact]
    public void Component_geometry_matches_the_brand_svg_files()
    {
        foreach (var variant in new[] { "dark", "light", "mono" })
        {
            var svg = XDocument.Load(Path.Combine(Root, "docs", "brand", $"contextindex-mark-{variant}.svg")).Root!;
            XNamespace ns = "http://www.w3.org/2000/svg";
            Assert.Equal("0 0 64 64", svg.Attribute("viewBox")?.Value);
            Assert.Equal([FramePath, LinesPath], svg.Elements(ns + "path").Select(p => p.Attribute("d")!.Value));
            Assert.Single(svg.Elements(ns + "circle"));
        }
    }

    [Theory]
    [InlineData(BrandTheme.Auto, "auto")]
    [InlineData(BrandTheme.Dark, "dark")]
    [InlineData(BrandTheme.Light, "light")]
    [InlineData(BrandTheme.Mono, "mono")]
    public void Lockup_shows_the_mark_and_the_wordmark_named_ContextIndex(BrandTheme theme, string name)
    {
        var cut = context.Render<BrandLogo>(p => p.Add(c => c.Theme, theme));

        var logo = One(cut, "[data-testid=brand-logo]");
        Assert.Equal(name, logo.GetAttribute("data-brand-theme"));
        // Accessible name: the wordmark text; the mark is a decorative duplicate.
        Assert.Equal("ContextIndex", logo.TextContent.Trim());
        Assert.Equal("true", One(cut, "svg.ci-brand-mark").GetAttribute("aria-hidden"));
        Assert.Equal(name, One(cut, "svg.ci-brand-mark").GetAttribute("data-brand-theme"));
        var wordmark = One(cut, ".ci-wordmark");
        Assert.Equal(name, wordmark.GetAttribute("data-brand-theme"));
        Assert.Equal("Index", One(cut, ".ci-wordmark .ci-wordmark-accent").TextContent);
        // Latin and left-to-right on every page, never machine-translated.
        Assert.Equal("ltr", wordmark.GetAttribute("dir"));
        Assert.Equal("en", wordmark.GetAttribute("lang"));
        Assert.Equal("no", wordmark.GetAttribute("translate"));
    }

    [Theory]
    [InlineData("en", "ContextIndex home")]
    [InlineData("ar", "الصفحة الرئيسية لـ ContextIndex")]
    public void Sidebar_brand_is_a_named_home_link_with_mark_and_wordmark_and_the_mark_only_when_collapsed(string code, string name)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        var expanded = context.Render<SideNav>(p => p.Add(c => c.Collapsed, false).Add(c => c.InstanceLabel, "Local"));

        var link = One(expanded, "a[data-testid=brand-home]");
        Assert.Equal("/", link.GetAttribute("href"));
        Assert.Equal(name, link.GetAttribute("aria-label"));
        Assert.Contains("ContextIndex", link.GetAttribute("aria-label"), StringComparison.Ordinal);
        Assert.Equal("auto", link.QuerySelector("svg.ci-brand-mark")?.GetAttribute("data-brand-theme"));
        Assert.Equal("true", link.QuerySelector("svg.ci-brand-mark")?.GetAttribute("aria-hidden"));
        Assert.Equal("ContextIndex", link.QuerySelector(".ci-wordmark")?.TextContent);
        Assert.Equal("Local", link.QuerySelector(".ci-sidenav-instance")?.TextContent);
        Assert.Null(link.GetAttribute("title"));

        // Collapsed: the stylesheet hides the wordmark; the link keeps its name and gets it as tooltip.
        var collapsed = context.Render<SideNav>(p => p.Add(c => c.Collapsed, true));
        var collapsedLink = One(collapsed, "a[data-testid=brand-home]");
        Assert.Equal(name, collapsedLink.GetAttribute("aria-label"));
        Assert.Equal(name, collapsedLink.GetAttribute("title"));
        Assert.NotNull(collapsedLink.QuerySelector("svg.ci-brand-mark"));
        var css = File.ReadAllText(Path.Combine(WebRoot, "Components", "UI", "SideNav.razor.css"));
        Assert.Contains(".ci-sidenav-collapsed .ci-sidenav-brand-text,", css, StringComparison.Ordinal);
    }

    [Fact]
    public void Sign_in_layout_and_theme_tokens_use_the_brand()
    {
        var layout = File.ReadAllText(Path.Combine(WebRoot, "Components", "Layout", "AuthLayout.razor"));
        Assert.Contains("<div class=\"ci-auth-brand\"><BrandLogo /></div>", layout, StringComparison.Ordinal);

        // The light theme (ContextIndex's only one) uses the light variant; a dark plugin theme (Dark Mode) sets the dark variant's colours.
        var tokens = File.ReadAllText(Path.Combine(StaticRoot, "css", "tokens.css"));
        var light = tokens.IndexOf("[data-theme=\"light\"] {", StringComparison.Ordinal);
        Assert.True(light > 0);
        string Value(string name, int from)
        {
            var start = tokens.IndexOf(name + ":", from, StringComparison.Ordinal);
            Assert.True(start >= 0, name);
            var value = tokens[(start + name.Length + 1)..tokens.IndexOf(';', start)].Trim();
            // Themed tokens refer to the brand palette (theme-independent :root block).
            return value.StartsWith("var(", StringComparison.Ordinal) ? Value(value[4..^1], 0) : value;
        }
        Assert.Equal(["#0E8F7E", "#0F1420", "#6D4FD8", "#0E8F7E"],
            new[] { "--ci-brand-frame", "--ci-brand-lines", "--ci-brand-dot", "--ci-brand-word-accent" }.Select(t => Value(t, light)));
        // The palette of the dark variant stays available to the mark's dark rendering (BrandTheme.Dark) and to plugin themes.
        Assert.Equal(["#5EEAD4", "#E6E8EE", "#A78BFA"], new[] { "--ci-brand-mint", "--ci-brand-paper", "--ci-brand-violet" }.Select(t => Value(t, 0)));
        // The wordmark keeps its letter spacing on right-to-left pages.
        Assert.Contains(".ci-wordmark", File.ReadAllText(Path.Combine(StaticRoot, "css", "rtl.css")), StringComparison.Ordinal);
    }

    [Fact]
    public void Host_page_references_the_favicons_touch_icon_and_manifest()
    {
        var app = File.ReadAllText(Path.Combine(WebRoot, "Components", "App.razor"));
        Assert.Contains("<link rel=\"icon\" href=\"favicon.ico\" sizes=\"32x32\" />", app, StringComparison.Ordinal);
        Assert.Contains("<link rel=\"icon\" type=\"image/svg+xml\" href=\"favicon.svg\" />", app, StringComparison.Ordinal);
        Assert.Contains("<link rel=\"apple-touch-icon\" href=\"apple-touch-icon.png\" />", app, StringComparison.Ordinal);
        Assert.Contains("<link rel=\"manifest\" href=\"site.webmanifest\" />", app, StringComparison.Ordinal);
        Assert.DoesNotContain("googleapis", app, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(File.ReadAllText(Path.Combine(Root, "docs", "brand", "favicon.svg")).Trim(),
            File.ReadAllText(Path.Combine(StaticRoot, "favicon.svg")).Trim());
    }

    [Theory]
    [InlineData("favicon-16x16.png", 16)]
    [InlineData("favicon-32x32.png", 32)]
    [InlineData("favicon-48x48.png", 48)]
    [InlineData("apple-touch-icon.png", 180)]
    [InlineData("icon-192.png", 192)]
    [InlineData("icon-512.png", 512)]
    public void Png_icons_have_their_nominal_size(string file, int size) =>
        Assert.Equal((size, size), PngSize(File.ReadAllBytes(Path.Combine(StaticRoot, file))));

    [Fact]
    public void Favicon_ico_holds_16_32_and_48_pixel_images()
    {
        var ico = File.ReadAllBytes(Path.Combine(StaticRoot, "favicon.ico"));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
        var sizes = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var entry = ico.AsSpan(6 + 16 * i);
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            var (width, height) = PngSize(ico.AsSpan(offset, length).ToArray());
            Assert.Equal(width, height);
            Assert.Equal(entry[0], width);
            sizes.Add(width);
        }
        Assert.Equal([16, 32, 48], sizes);
    }

    [Fact]
    public void Web_manifest_lists_the_app_icons()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(StaticRoot, "site.webmanifest")));
        var root = manifest.RootElement;
        Assert.Equal("ContextIndex", root.GetProperty("name").GetString());
        Assert.Equal("/", root.GetProperty("start_url").GetString());
        var icons = root.GetProperty("icons").EnumerateArray().Select(i => (i.GetProperty("src").GetString(), i.GetProperty("sizes").GetString())).ToList();
        Assert.Equal([("/icon-192.png", "192x192"), ("/icon-512.png", "512x512")], icons);
    }

    [Fact]
    public void Wordmark_font_is_self_hosted_with_its_license()
    {
        var fonts = File.ReadAllText(Path.Combine(StaticRoot, "css", "fonts.css"));
        Assert.Contains("url(\"../fonts/space-grotesk-latin.woff2\")", fonts, StringComparison.Ordinal);
        Assert.Contains("font-display: swap", fonts, StringComparison.Ordinal);
        Assert.DoesNotContain("googleapis", fonts, StringComparison.OrdinalIgnoreCase);
        var font = File.ReadAllBytes(Path.Combine(StaticRoot, "fonts", "space-grotesk-latin.woff2"));
        Assert.Equal("wOF2"u8.ToArray(), font[..4]);
        Assert.Contains("SIL Open Font License, Version 1.1",
            File.ReadAllText(Path.Combine(StaticRoot, "fonts", "OFL-SpaceGrotesk.txt")), StringComparison.Ordinal);
        Assert.Contains("Space Grotesk", File.ReadAllText(Path.Combine(Root, "THIRD-PARTY-NOTICES.md")), StringComparison.Ordinal);
    }

    private static (int Width, int Height) PngSize(byte[] png)
    {
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        return ((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16)), (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20)));
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();
}
