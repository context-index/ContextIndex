// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;

namespace ContextIndex.Web.Security;

/// <summary>
/// The Content-Security-Policy of the application's pages and its per-request nonce.
/// <list type="bullet">
/// <item>Scripts (<c>script-src 'self' 'nonce-…'</c>, no <c>'unsafe-inline'</c>): inline scripts the application renders itself (the
/// Blazor import map, the API reference page, the setup page) carry the nonce; anything else inline is blocked by the browser.</item>
/// <item>Style elements (<c>style-src-elem 'self' 'nonce-…'</c>): style sheets of this origin, inline <c>&lt;style&gt;</c> elements
/// with the nonce; nothing else. The reconnection dialog is the application's own (<c>ReconnectModal</c>, styled by the bundled
/// component styles), so Blazor never inserts its default dialog with an inline style sheet.
/// The API reference (Scalar) gives the style elements it creates the nonce (<c>&lt;meta property="csp-nonce"&gt;</c> and
/// <c>js/api-docs-csp.js</c>) and its layout corrections are the style sheet <c>css/api-docs.css</c>; the graph explorer's Cytoscape rule is in <c>css/utilities.css</c>. Injected <c>&lt;style&gt;</c>
/// elements without the nonce (CSS injection through markup) are blocked.</item>
/// <item>Style attributes (<c>style-src-attr 'unsafe-inline'</c>): components set dynamic widths, heights, colours and positions
/// (progress bars, meters, charts, the graph explorer) with <c>style="…"</c>; attributes cannot carry a nonce. Markup that users
/// or documents provide is sanitized before rendering (no style attributes, see SafeMarkdown and ChatMarkdown).</item>
/// <item><c>style-src 'self' 'unsafe-inline'</c> is only the fallback of browsers without <c>style-src-elem</c>/<c>style-src-attr</c>
/// (Chromium before 75, Firefox before 108, Safari before 15.4): a nonce there would make such browsers ignore
/// <c>'unsafe-inline'</c> and block every style attribute, so they keep the previous policy; current browsers apply the two
/// specific directives above instead.</item>
/// </list>
/// </summary>
public static class ContentSecurityPolicy
{
    private const string ItemKey = "ContextIndex.CspNonce";

    /// <summary>
    /// The policy of a response with <paramref name="nonce"/>: <paramref name="host"/> is the request's host for the circuit's
    /// WebSocket, <paramref name="formTargets"/> further form targets (the OIDC authority, an OAuth client's redirect origin).
    /// </summary>
    public static string Header(string nonce, string host, string formTargets) =>
        $"default-src 'self'; script-src 'self' 'nonce-{nonce}'; " +
        $"style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-{nonce}'; style-src-attr 'unsafe-inline'; " +
        $"img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://{host} wss://{host}; frame-ancestors 'none'; base-uri 'self'; " +
        $"form-action 'self' {formTargets}; object-src 'none'";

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
