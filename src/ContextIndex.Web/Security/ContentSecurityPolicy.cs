using System.Security.Cryptography;

namespace ContextIndex.Web.Security;

/// <summary>
/// The per-request nonce of the Content-Security-Policy (<c>script-src 'self' 'nonce-…'</c>, no <c>'unsafe-inline'</c>): inline scripts
/// the application renders itself (the Blazor import map, the API reference page, the setup page) carry it; anything else inline is
/// blocked by the browser.
/// </summary>
public static class ContentSecurityPolicy
{
    private const string ItemKey = "ContextIndex.CspNonce";

    /// <summary>Creates the nonce of the current response (16 random bytes as hex: nothing to encode in HTML attributes).</summary>
    public static string CreateNonce(HttpContext context)
    {
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        context.Items[ItemKey] = nonce;
        return nonce;
    }

    /// <summary>The nonce of the current response (null outside a request that passed the security headers middleware).</summary>
    public static string? Nonce(HttpContext? context) => context?.Items[ItemKey] as string;
}
