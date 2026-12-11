// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Sockets;

namespace ContextIndex.Core.Security;

/// <summary>
/// Address checks of outbound connections (SSRF protection): the update check, model downloads, web search and webhooks only
/// connect to addresses that the caller's policy accepts, checked on the address actually connected to after DNS resolution.
/// </summary>
public static class NetworkAddresses
{
    /// <summary>True for globally routable unicast addresses (not loopback, private, link-local, CGNAT, multicast, documentation, ...).</summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224
                     || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)          // 100.64/10 carrier-grade NAT
                     || (b[0] == 169 && b[1] == 254)                         // link-local (cloud metadata)
                     || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                     || (b[0] == 192 && b[1] == 168)
                     || (b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2)) // IETF protocol assignments, TEST-NET-1
                     || (b[0] == 192 && b[1] == 88 && b[2] == 99)            // 6to4 relay anycast (deprecated)
                     || (b[0] == 198 && (b[1] == 18 || b[1] == 19))          // benchmarking
                     || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                     || (b[0] == 203 && b[1] == 0 && b[2] == 113));
        }
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.IPv6None) || address.Equals(IPAddress.IPv6Any)) return false;
        if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || address.IsIPv6UniqueLocal) return false;
        var bytes = address.GetAddressBytes();
        if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8) return false; // 2001:db8::/32 documentation
        if (bytes[0] == 0x00) return false; // ::/8 (IPv4-compatible, unspecified ranges)
        // Transition prefixes embed an IPv4 address the relay or translator forwards to, which may be an internal one.
        if (bytes[0] == 0x20 && bytes[1] == 0x02) return false; // 2002::/16 6to4
        if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x00 && bytes[3] == 0x00) return false; // 2001::/32 Teredo
        return true;
    }

    /// <summary>
    /// Addresses that are never connected to, even when internal targets are allowed: unspecified (0.0.0.0, ::), the IPv4
    /// "this network" block, link-local addresses (169.254.0.0/16, fe80::/10: cloud instance metadata services), multicast and broadcast.
    /// </summary>
    public static bool IsNeverAllowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 0 || b[0] >= 224 || (b[0] == 169 && b[1] == 254);
        }
        return address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6None) || address.IsIPv6Multicast || address.IsIPv6LinkLocal;
    }

    /// <summary>
    /// A handler whose connections only reach addresses accepted by <paramref name="isAllowed"/> (checked on every address the
    /// host resolves to, at connect time, so DNS rebinding cannot bypass it). Redirects are never followed. A configured HTTP
    /// proxy is connected to as configured when <paramref name="useProxy"/> is set.
    /// </summary>
    public static SocketsHttpHandler CreateGuardedHandler(Func<IPAddress, bool> isAllowed, TimeSpan connectTimeout, bool useProxy = true) => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = connectTimeout,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        UseProxy = useProxy,
        ConnectCallback = (context, cancellationToken) => ConnectAsync(context, isAllowed, useProxy, cancellationToken),
    };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, Func<IPAddress, bool> isAllowed, bool useProxy,
        CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var proxy = useProxy && IsConfiguredProxy(context);
        var addresses = IPAddress.TryParse(host.Trim('[', ']'), out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancellationToken);
        var allowed = proxy ? addresses : addresses.Where(a => isAllowed(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a)).ToArray();
        if (allowed.Length == 0)
            throw new HttpRequestException($"Refusing to connect to {host}: it does not resolve to a public address (or an allowed internal one).");
        Exception? last = null;
        foreach (var address in allowed)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                last = ex;
            }
        }
        throw new HttpRequestException($"Could not connect to {host}.", last);
    }

    private static bool IsConfiguredProxy(SocketsHttpConnectionContext context)
    {
        var target = context.InitialRequestMessage.RequestUri;
        if (target is null) return false;
        var proxy = HttpClient.DefaultProxy.GetProxy(target);
        return proxy is not null && proxy != target
               && string.Equals(proxy.Host, context.DnsEndPoint.Host, StringComparison.OrdinalIgnoreCase) && proxy.Port == context.DnsEndPoint.Port;
    }
}
