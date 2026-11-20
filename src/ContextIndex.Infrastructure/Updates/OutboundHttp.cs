using System.Net;
using System.Net.Sockets;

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
    public static SocketsHttpHandler CreateHandler(Func<IPAddress, bool> isAllowed) => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = (context, cancellationToken) => ConnectAsync(context, isAllowed, cancellationToken),
    };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, Func<IPAddress, bool> isAllowed, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var proxy = IsConfiguredProxy(context);
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancellationToken);
        var allowed = proxy ? addresses : addresses.Where(a => isAllowed(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a)).ToArray();
        if (allowed.Length == 0)
            throw new HttpRequestException($"Refusing to connect to {host}: it does not resolve to a public address.");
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
        return true;
    }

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
