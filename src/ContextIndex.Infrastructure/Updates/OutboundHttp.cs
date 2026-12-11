// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using ContextIndex.Core.Security;

namespace ContextIndex.Infrastructure.Updates;

/// <summary>
/// HTTP for the update check and release downloads: HTTPS only, no automatic redirects (callers follow them after checking each
/// target), and an SSRF guard that refuses to connect to loopback, private, link-local and other non-public addresses - checked
/// on the address actually connected to, after DNS resolution (DNS rebinding cannot bypass it). A configured HTTP proxy is
/// connected to as configured.
/// </summary>
public static class OutboundHttp
{
    public static SocketsHttpHandler CreateHandler() => CreateHandler(IsPublic);

    /// <summary>A handler whose connections are limited to addresses accepted by <paramref name="isAllowed"/> (tests widen it to loopback).</summary>
    public static SocketsHttpHandler CreateHandler(Func<IPAddress, bool> isAllowed) =>
        NetworkAddresses.CreateGuardedHandler(isAllowed, TimeSpan.FromSeconds(15));

    /// <summary>
    /// A guarded handler that never uses an HTTP proxy, so the address guard checks the server actually connected to (chat web page
    /// fetches: a proxy would hide the destination and could reach internal hosts on the caller's behalf).
    /// </summary>
    public static SocketsHttpHandler CreateDirectHandler(Func<IPAddress, bool> isAllowed) =>
        NetworkAddresses.CreateGuardedHandler(isAllowed, TimeSpan.FromSeconds(15), useProxy: false);

    /// <summary>True for globally routable unicast addresses (not loopback, private, link-local, CGNAT, multicast, documentation, ...).</summary>
    public static bool IsPublic(IPAddress address) => NetworkAddresses.IsPublic(address);

    /// <summary>An absolute HTTPS URL whose host is in <paramref name="allowedHosts"/> (exact match, case-insensitive), without user info.</summary>
    public static bool IsAllowedHttpsUrl(string? url, IEnumerable<string> allowedHosts, out Uri? uri)
    {
        uri = null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(parsed.UserInfo)) return false;
        if (!allowedHosts.Any(h => string.Equals(h.Trim(), parsed.IdnHost, StringComparison.OrdinalIgnoreCase))) return false;
        uri = parsed;
        return true;
    }
}
