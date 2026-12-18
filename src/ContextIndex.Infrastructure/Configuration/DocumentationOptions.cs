// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Versioning;

namespace ContextIndex.Infrastructure.Configuration;

/// <summary>
/// The online documentation behind the Help icon of the top bar and the Documentation entry of the user menu
/// (<c>ContextIndex:Documentation</c>). Nothing is fetched: the web interface only links to the site.
/// </summary>
public sealed partial class DocumentationOptions
{
    /// <summary>The project's documentation site (GitHub Pages, custom domain).</summary>
    public const string DefaultBaseUrl = "https://docs.contextindex.ch/";

    /// <summary>The documentation of main (the folder <c>docs/next</c> of the site), for development builds.</summary>
    public const string NextVersion = "next";

    /// <summary>The setting that links the unprefixed address of the site, which is the latest release.</summary>
    public const string LatestVersion = "latest";

    /// <summary>
    /// Address of the documentation site (the Docusaurus site of <c>docs-site/</c>), for example a mirror inside a company network. An
    /// empty value hides the Help icon and the Documentation entry.
    /// </summary>
    public string? BaseUrl { get; set; } = DefaultBaseUrl;

    /// <summary>
    /// The version of the documentation the Help links open: the site keeps one version per minor release (<c>docs/0.9/…</c>), the latest
    /// release at <c>docs/…</c> and main at <c>docs/next/…</c>. Empty (the default): the version of the running build, that is the minor
    /// of a release (<c>0.9</c> for 0.9.3) and <c>next</c> for a development build. <c>latest</c> links the unprefixed address, for a
    /// mirror that holds only one version; <c>next</c> or a minor such as <c>0.9</c> pins one.
    /// </summary>
    public string? Version { get; set; }

    /// <summary>
    /// The folder of the documentation version the links of this installation open (<c>0.9</c>, <c>next</c>), or null for the site's
    /// unprefixed address (the latest release). <paramref name="build"/> is the running build (default: this one).
    /// </summary>
    public string? ResolveVersion(ProductBuild? build = null)
    {
        var configured = Version?.Trim();
        if (string.Equals(configured, LatestVersion, StringComparison.OrdinalIgnoreCase)) return null;
        if (string.Equals(configured, NextVersion, StringComparison.OrdinalIgnoreCase)) return NextVersion;
        if (configured is not null && MinorVersion().IsMatch(configured)) return configured;
        // Not set, or not a version: follow the build. An unusable value must not break the help links.
        build ??= ProductInfo.Current;
        return build.IsDevelopmentBuild ? NextVersion : $"{build.Semantic.Major}.{build.Semantic.Minor}";
    }

    /// <summary>True for a folder name of the site's versions: <c>next</c> or a minor release such as <c>0.9</c>.</summary>
    public static bool IsVersionFolder(string? value) => value is not null && (value == NextVersion || MinorVersion().IsMatch(value));

    [GeneratedRegex(@"^\d{1,4}\.\d{1,4}$")]
    private static partial Regex MinorVersion();
}
