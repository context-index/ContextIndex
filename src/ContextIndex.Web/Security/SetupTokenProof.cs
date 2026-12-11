// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.DataProtection;

namespace ContextIndex.Web.Security;

/// <summary>
/// After the setup token was accepted once, this browser does not have to enter it again for the other forms of the setup (testing a
/// PostgreSQL connection several times, the administrator form after the restart with the chosen database): an encrypted, HttpOnly,
/// SameSite=Strict cookie for the setup pages carries the token, and every use checks it against the store again (so it stops working
/// when the token expires, is replaced or setup completes).
/// </summary>
public static class SetupTokenProof
{
    public const string CookieName = "ContextIndex.SetupToken";
    private const string Purpose = "ContextIndex.Setup.TokenProof.v1";

    /// <summary>The submitted token, or the one this browser proved before.</summary>
    public static string? Candidate(HttpContext http, string? submitted) =>
        !string.IsNullOrWhiteSpace(submitted) ? submitted : Read(http);

    /// <summary>True when this browser holds a token that is valid now.</summary>
    public static bool IsValid(HttpContext http, ISetupTokenStore store) =>
        Read(http) is { } token && store.Verify(token) == SetupTokenCheck.Valid;

    public static void Remember(HttpContext http, string token)
    {
        var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
        http.Response.Cookies.Append(CookieName, protector.Protect(token.Trim()), new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/account/setup", IsEssential = true, Secure = http.Request.IsHttps,
        });
    }

    public static void Forget(HttpContext http) => http.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/account/setup" });

    private static string? Read(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var value) || string.IsNullOrEmpty(value) || value.Length > 2048) return null;
        try
        {
            return http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).Unprotect(value);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }
}
