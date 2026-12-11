// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Showcase;

/// <summary>
/// Style sheets the captures add to a page of the app (no caret, no scrollbars, the resource indicator hidden or shown).
/// <para>
/// The app's Content-Security-Policy admits style elements only with the page's nonce (<c>style-src-elem 'self' 'nonce-…'</c>, see
/// <c>src/ContextIndex.Web/Security/ContentSecurityPolicy.cs</c>). Playwright's <c>AddStyleTagAsync</c> adds a style element without
/// one, which the browser refuses, so the captures would show carets and scrollbars (or wait for a style that never applies). Here
/// the element gets the nonce of one of the page's own nonce-carrying elements, as the app's own inline styles do; the captures run
/// with the app's real policy (no <c>BypassCSP</c>).
/// </para>
/// </summary>
public static class PageStyles
{
    /// <summary>The style every capture settles with: no caret, no scrollbars, the live resource indicator hidden.</summary>
    public const string Capture =
        "* { caret-color: transparent !important; } ::-webkit-scrollbar { display: none; } html { scrollbar-width: none; } " +
        "[data-testid=resource-indicator] { visibility: hidden !important; }";

    /// <summary>Adds <paramref name="css"/> as a style element carrying the page's CSP nonce.</summary>
    /// <exception cref="InvalidOperationException">The page has no element with a nonce, so a style element would be refused.</exception>
    public static async Task AddAsync(IPage page, string css)
    {
        var added = await page.EvaluateAsync<bool>("""
            css => {
                const carrier = document.querySelector('script[nonce], style[nonce], link[nonce]');
                const nonce = carrier ? (carrier.nonce || carrier.getAttribute('nonce')) : '';
                if (!nonce) return false;
                const style = document.createElement('style');
                style.nonce = nonce;
                style.textContent = css;
                document.head.appendChild(style);
                return true;
            }
            """, css);
        if (!added) throw new InvalidOperationException($"{page.Url}: no element with a CSP nonce, the capture style cannot be added.");
    }
}
