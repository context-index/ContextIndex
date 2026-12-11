// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Versioning;

namespace ContextIndex.Infrastructure.Updates;

/// <summary>
/// The project's release page (<c>https://github.com/&lt;owner&gt;/&lt;repo&gt;/releases</c>), derived from the repository the update check
/// reads (<see cref="UpdateService.Repository"/>: <c>ContextIndex:Updates:Repository</c>, else the repository the release was built from)
/// and the host of <see cref="UpdateOptions.ApiBaseUrl"/> (GitHub Enterprise Server: the web host of the API). Null when no valid
/// repository is known (development builds without the setting). Computed locally; nothing is fetched.
/// </summary>
public static class ReleasesPage
{
    /// <summary>The release page of this installation's repository.</summary>
    public static Uri? Resolve(UpdateOptions options, ProductBuild installed) =>
        For(UpdateService.ResolveRepository(options, installed), options.ApiBaseUrl);

    /// <summary>The release page of <paramref name="repository"/> (<c>owner/name</c>) on the GitHub instance behind <paramref name="apiBaseUrl"/>.</summary>
    public static Uri? For(string? repository, string? apiBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(repository) || !ProductInfo.IsRepositoryName(repository.Trim())) return null;
        var web = WebHost(apiBaseUrl);
        return web is null ? null : new Uri(web, repository.Trim() + "/releases");
    }

    /// <summary><c>https://api.github.com</c> → <c>https://github.com/</c>; <c>https://ghe.example.org/api/v3</c> → <c>https://ghe.example.org/</c>.</summary>
    private static Uri? WebHost(string? apiBaseUrl)
    {
        if (!Uri.TryCreate(string.IsNullOrWhiteSpace(apiBaseUrl) ? "https://api.github.com" : apiBaseUrl.Trim(), UriKind.Absolute, out var api)
            || api.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(api.UserInfo))
            return null;
        var host = string.Equals(api.Host, "api.github.com", StringComparison.OrdinalIgnoreCase) ? "github.com" : api.Host;
        return new UriBuilder(Uri.UriSchemeHttps, host, api.IsDefaultPort ? -1 : api.Port, "/").Uri;
    }
}
