// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.WebUtilities;

namespace ContextIndex.Web;

/// <summary>A screen of the web interface (a route and the routes below it) and the page of the documentation site that explains it.</summary>
/// <param name="Route">Base-relative route without slashes ("admin/models"; "" is the overview and matches only itself).</param>
/// <param name="Page">Docs page below the site's <c>docs/</c> folder, without extension ("user-guide/models-and-embeddings").</param>
public sealed record DocumentationPage(string Route, string Page)
{
    /// <summary>True when the (base-relative, query-less, slash-trimmed) path is this route or below it.</summary>
    public bool Owns(string path) =>
        Route.Length == 0
            ? path.Length == 0
            : path.Equals(Route, StringComparison.OrdinalIgnoreCase) || path.StartsWith(Route + "/", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The links of the Help icon (top bar) and the Documentation entry (user menu) into the documentation site (<c>docs-site/</c>, Docusaurus,
/// <c>ContextIndex:Documentation:BaseUrl</c>). The one place that maps the screens to their docs pages: DocumentationLinksTests checks
/// that every page exists in <c>docs-site/docs</c> and that every entry of the side navigation has one. The site is in the nine UI
/// languages: English at <c>&lt;base&gt;docs/…</c>, the others at <c>&lt;base&gt;&lt;code&gt;/docs/…</c>. The site keeps one version of the
/// documentation per minor release: a link carries the version it was asked for (<c>&lt;base&gt;docs/0.9/…</c>, <c>docs/next/…</c> for
/// main; <see cref="DocumentationOptions.ResolveVersion"/> gives the running build's), without one it opens the latest release.
/// </summary>
public static class DocumentationLinks
{
    public const string RepositoryUrl = "https://github.com/context-index/ContextIndex";

    private static readonly IReadOnlyDictionary<string, string> PluginGuides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["contextindex.amd-acceleration"] = "plugins/amd-acceleration",
        ["contextindex.dark-mode"] = "plugins/dark-mode",
        ["contextindex.intel-acceleration"] = "plugins/intel-acceleration",
        ["contextindex.nvidia-acceleration"] = "plugins/nvidia-acceleration",
    };

    /// <summary>Screens and their docs pages; the first match wins, so a more specific route comes before its parent.</summary>
    public static IReadOnlyList<DocumentationPage> Pages { get; } =
    [
        new("", "user-guide/overview"),
        new("projects", "user-guide/projects"),
        new("search", "user-guide/search"),
        new("documents", "user-guide/search"),
        new("explore", "user-guide/knowledge-explorer"),
        new("impact", "user-guide/impact-analysis"),
        new("graph", "user-guide/graph-explorer"),
        new("chat", "user-guide/ai-chat"),
        new("support", "user-guide/support"),
        new("release-notes", "user-guide/release-notes"),
        new("license", "user-guide/interface"),
        new("indexing", "user-guide/indexing-jobs"),
        new("operations", "user-guide/operations-dashboard"),
        new("monitoring/system", "user-guide/system-monitor"),
        new("monitoring/mcp", "user-guide/mcp-analytics"),
        new("monitoring/chat", "user-guide/chat-analytics"),
        new("monitoring/api", "user-guide/api-analytics"),
        new("monitoring/tokens", "user-guide/token-analytics"),
        new("monitoring/search", "user-guide/search-quality"),
        new("monitoring/models", "user-guide/model-performance"),
        new("reports", "user-guide/reports"),
        // The pages of a first-party plugin: its page of the Plugins section of the docs site.
        .. PluginGuides.Select(plugin => new DocumentationPage("plugins/" + plugin.Key, plugin.Value)),
        // Any other plugin's page (extension point ui-contributions): the page about plugin pages, cards and themes.
        new("plugins", "administration/plugin-ui"),
        new("account/usage", "user-guide/my-usage"),
        new("account/notifications", "user-guide/my-notifications"),
        new("account/api-keys", "user-guide/api-access"),
        new("account/agent", "user-guide/client-agent"),
        new("account/profile", "user-guide/signing-in"),
        new("account/denied", "troubleshooting/sign-in-problems"),
        new("admin/models", "user-guide/models-and-embeddings"),
        new("admin/ai-models", "user-guide/local-ai-models"),
        new("developers", "user-guide/integrations"),
        new("api/docs", "user-guide/api-docs"),
        new("admin/oauth-clients", "administration/oauth-clients"),
        new("admin/plugins/settings", "administration/plugins"),
        new("admin/plugins/features", "administration/plugins"),
        new("admin/plugins/store", "administration/plugin-store"),
        .. PluginGuides.Select(plugin => new DocumentationPage("admin/plugins/details/" + plugin.Key, plugin.Value)),
        .. PluginGuides.Select(plugin => new DocumentationPage("admin/plugins/" + plugin.Key, plugin.Value)),
        new("admin/plugins", "administration/plugins"),
        new("admin/users", "administration/users-and-access"),
        new("admin/sign-in", "administration/sign-in-methods"),
        new("admin/client-agents", "administration/client-agents"),
        new("admin/audit", "administration/security-and-audit"),
        new("admin/diagnostics", "administration/diagnostics"),
        new("admin/monitoring", "administration/monitoring"),
        new("admin/observability", "administration/observability"),
        new("admin/logs", "administration/logs"),
        new("admin/notifications", "administration/notifications"),
        new("admin/database-connections", "administration/database-connections"),
        new("admin/database", "administration/database"),
        new("admin/settings", "administration/settings"),
        new("admin/usage-statistics", "administration/usage-statistics"),
        new("admin/updates", "administration/updates"),
    ];

    /// <summary>The docs page of a base-relative path ("admin/models?tab=catalog"), or null for a screen without one (the start page then).</summary>
    public static DocumentationPage? Find(string relativePath)
    {
        var address = relativePath.Split('#', 2)[0].Split('?', 2);
        var path = address[0].Trim('/');
        if (address.Length == 2 && path.Equals("admin/plugins/store", StringComparison.OrdinalIgnoreCase)
            && QueryHelpers.ParseQuery(address[1]).TryGetValue("plugin", out var id)
            && PluginGuides.TryGetValue(id.ToString(), out var guide))
            return new DocumentationPage(path, guide);

        return Pages.FirstOrDefault(p => p.Owns(path));
    }

    /// <summary>
    /// The address of the docs page of <paramref name="relativePath"/> in the language of <paramref name="uiCulture"/>, or of the site's
    /// start page for a screen without a page. Null when <paramref name="baseUrl"/> is empty or not an absolute http(s) URL (no link).
    /// <paramref name="version"/> is the folder of a documentation version (<c>0.9</c>, <c>next</c>); null opens the latest release.
    /// </summary>
    public static string? For(string? baseUrl, string relativePath, CultureInfo uiCulture, string? version = null) =>
        Link(baseUrl, Find(relativePath)?.Page, uiCulture, version);

    /// <summary>The docs page "Installing the CLI" (the command on the PATH): linked from the CLI hints of Integrations &amp; MCP.</summary>
    public const string CliInstallPage = "cli/install";

    /// <summary>The docs page "First-run setup": linked from the "More help" of every step of the setup page (with the step's anchor).</summary>
    public const string FirstRunSetupPage = "getting-started/first-run-setup";

    /// <summary>
    /// The docs page "Upgrading": linked from the upgrade section of Administration → Updates for containers (anchor
    /// <see cref="UpgradingDockerAnchor"/>) and installer packages (<see cref="UpgradingPackagesAnchor"/>).
    /// </summary>
    public const string UpgradingPage = "installation/upgrading";

    /// <summary>The section of <see cref="UpgradingPage"/> about Docker (its heading id in every language).</summary>
    public const string UpgradingDockerAnchor = "docker";

    /// <summary>The section of <see cref="UpgradingPage"/> about installer packages (its heading id in every language).</summary>
    public const string UpgradingPackagesAnchor = "installer-packages";

    /// <summary>Docs pages that screens link to inline (besides <see cref="Pages"/>); DocumentationLinksTests checks that each exists.</summary>
    public static IReadOnlyList<string> Topics { get; } = [CliInstallPage, FirstRunSetupPage, UpgradingPage];

    /// <summary>
    /// The address of the docs page <paramref name="page"/> (below <c>docs/</c>, without extension) in the language of
    /// <paramref name="uiCulture"/>; null without a valid base URL (no link).
    /// </summary>
    public static string? ForPage(string? baseUrl, string page, CultureInfo uiCulture, string? version = null) => Link(baseUrl, page, uiCulture, version);

    /// <summary>The start page of the site in the language of <paramref name="uiCulture"/>; null without a valid base URL.</summary>
    public static string? StartPage(string? baseUrl, CultureInfo uiCulture) => Link(baseUrl, null, uiCulture, null);

    private static string? Link(string? baseUrl, string? page, CultureInfo uiCulture, string? version)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)
            || !Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var site)
            || (site.Scheme != Uri.UriSchemeHttps && site.Scheme != Uri.UriSchemeHttp))
            return null;
        var root = site.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/";
        var language = UiLanguages.For(uiCulture);
        var locale = language.Code == UiLanguages.DefaultCode ? "" : language.Code + "/";
        // The start page of the site is the same for every version; a page lives in the folder of its version.
        var folder = DocumentationOptions.IsVersionFolder(version) ? version + "/" : "";
        return page is null ? root + locale : $"{root}{locale}docs/{folder}{page}";
    }
}
