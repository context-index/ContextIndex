// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace ContextIndex.Web.Security;

/// <summary>
/// The steps of a sign-in (docs/SECURITY.md, "Sign-in methods"). After the first factor (password, sign-in link, or a passkey that was not
/// verified by the user) the account either needs its second factor - then a short-lived ticket (Identity's two-factor cookie, 10 minutes,
/// bound to the security stamp) leads to <see cref="TwoFactorPath"/> - or the sign-in completes. A device the user chose to remember skips the
/// second step for the administrator's number of days.
/// </summary>
public static class SignInFlow
{
    public const string TwoFactorPath = "/account/two-factor";
    public const string TwoFactorSetupPath = "/account/two-factor/setup";
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);
    private const string FirstFactorClaim = "contextindex:first_factor";
    private const string StampClaim = "contextindex:ticket_stamp";
    private const string ReturnUrlClaim = "contextindex:return_url";

    /// <summary>
    /// After the first factor: the second step when the account has a second factor (and this device is not remembered), otherwise the
    /// completed sign-in. Returns where to go next.
    /// </summary>
    public static async Task<string> AfterFirstFactorAsync(HttpContext http, ApplicationUser user, string firstFactor, string returnUrl)
    {
        var services = http.RequestServices;
        var factors = services.GetRequiredService<SecondFactorService>();
        if (await factors.RequiredAsync(user, http.RequestAborted))
        {
            if (await RememberedDevices.IsRememberedAsync(http, user))
            {
                await CompleteAsync(http, user, firstFactor, "remembered device", remember: false);
                return returnUrl;
            }
            await IssueTicketAsync(http, user, firstFactor, returnUrl);
            await services.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.first-factor-succeeded",
                Target = user.UserName, Details = $"factor={firstFactor}; the second step follows" });
            return TwoFactorPath + "?returnUrl=" + Uri.EscapeDataString(returnUrl);
        }
        await CompleteAsync(http, user, firstFactor, null, remember: false);
        return returnUrl;
    }

    /// <summary>The ticket of the second step (Identity's two-factor cookie, <see cref="TicketLifetime"/>).</summary>
    public static async Task IssueTicketAsync(HttpContext http, ApplicationUser user, string firstFactor, string returnUrl)
    {
        var identity = new ClaimsIdentity(IdentityConstants.TwoFactorUserIdScheme);
        identity.AddClaim(new Claim(ClaimTypes.Name, user.Id));
        identity.AddClaim(new Claim(FirstFactorClaim, firstFactor));
        identity.AddClaim(new Claim(StampClaim, user.SecurityStamp ?? ""));
        identity.AddClaim(new Claim(ReturnUrlClaim, AccountEndpoints.SafeReturnUrl(returnUrl)));
        await http.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false, ExpiresUtc = DateTimeOffset.UtcNow + TicketLifetime, AllowRefresh = false });
    }

    /// <summary>The pending second step: the user (enabled, not locked out, security stamp unchanged), the first factor and the return URL.</summary>
    public sealed record Ticket(ApplicationUser User, string FirstFactor, string ReturnUrl);

    public static async Task<Ticket?> ReadTicketAsync(HttpContext http)
    {
        var result = await http.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (!result.Succeeded || result.Principal?.FindFirstValue(ClaimTypes.Name) is not { Length: > 0 } userId) return null;
        var users = http.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId);
        if (user is null || !user.IsEnabled || user.ExternalProvider is not null || await users.IsLockedOutAsync(user)
            || !string.Equals(result.Principal.FindFirstValue(StampClaim), user.SecurityStamp ?? "", StringComparison.Ordinal))
            return null;
        return new Ticket(user, result.Principal.FindFirstValue(FirstFactorClaim) ?? "password",
            AccountEndpoints.SafeReturnUrl(result.Principal.FindFirstValue(ReturnUrlClaim)));
    }

    public static Task ClearTicketAsync(HttpContext http) => http.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);

    /// <summary>Signs the user in (the session cookie carries the sign-in time), ends the ticket, remembers the device if asked, and audits.</summary>
    public static async Task CompleteAsync(HttpContext http, ApplicationUser user, string firstFactor, string? secondFactor, bool remember)
    {
        var services = http.RequestServices;
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = services.GetRequiredService<SignInManager<ApplicationUser>>();
        user.LastLoginAt = DateTimeOffset.UtcNow;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);
        await ClearTicketAsync(http);
        await signIn.SignInWithClaimsAsync(user, isPersistent: false,
            [new Claim(ContextIndexClaims.AuthenticatedAt, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture))]);
        var remembered = false;
        if (remember && secondFactor is not null)
            remembered = await RememberedDevices.RememberAsync(http, user);
        await services.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.succeeded",
            Details = $"factors: {firstFactor}" + (secondFactor is null ? "" : " + " + secondFactor) + (remembered ? "; this device is remembered" : "") });
    }

    /// <summary>The time of the sign-in of a session (null: unknown), for "recently signed in" confirmations.</summary>
    public static DateTimeOffset? AuthenticatedAt(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirstValue(ContextIndexClaims.AuthenticatedAt), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    /// <summary>The proof for changes of sign-in methods of the current request: a sign-in time and an optional confirmation token.</summary>
    public static SignInProof Proof(ClaimsPrincipal user, string? token) => new(token, AuthenticatedAt(user));
}

/// <summary>
/// "Remember this device" of the second step: a cookie per account (HttpOnly, SameSite=Strict, encrypted with Data Protection) with the user,
/// the security stamp and the time. It is valid while the administrator allows remembering, for at most the configured days, and only while the
/// stamp is unchanged (password reset, administrator reset) and the user has not forgotten their devices or removed a second factor since.
/// </summary>
public static class RememberedDevices
{
    private const string Purpose = "ContextIndex.SignIn.RememberedDevice.v1";
    private const string CookiePrefix = "ContextIndex.Device.";

    public static string CookieName(string userId) =>
        CookiePrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(userId)))[..16];

    public static async Task<bool> IsRememberedAsync(HttpContext http, ApplicationUser user)
    {
        var policy = await http.RequestServices.GetRequiredService<SignInPolicyStore>().GetAsync(http.RequestAborted);
        if (policy.RememberDeviceDays <= 0 || !http.Request.Cookies.TryGetValue(CookieName(user.Id), out var value) || string.IsNullOrEmpty(value)) return false;
        string plain;
        try
        {
            plain = Protector(http).Unprotect(value);
        }
        catch (CryptographicException)
        {
            return false;
        }
        var parts = plain.Split('|');
        if (parts.Length != 4 || parts[0] != "v1" || !string.Equals(parts[1], user.Id, StringComparison.Ordinal)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(parts[2]), Encoding.UTF8.GetBytes(user.SecurityStamp ?? ""))
            || !long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var issuedSeconds))
            return false;
        var issued = DateTimeOffset.FromUnixTimeSeconds(issuedSeconds);
        var now = DateTimeOffset.UtcNow;
        return issued <= now && now - issued < TimeSpan.FromDays(policy.RememberDeviceDays)
               && (user.RememberedDevicesValidFrom is not { } from || issued >= from);
    }

    public static async Task<bool> RememberAsync(HttpContext http, ApplicationUser user)
    {
        var policy = await http.RequestServices.GetRequiredService<SignInPolicyStore>().GetAsync(http.RequestAborted);
        if (policy.RememberDeviceDays <= 0) return false;
        var now = DateTimeOffset.UtcNow;
        var value = Protector(http).Protect(string.Join('|', "v1", user.Id, user.SecurityStamp ?? "", now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        http.Response.Cookies.Append(CookieName(user.Id), value, new CookieOptions
        {
            HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Strict, Secure = http.Request.IsHttps, Path = "/account",
            Expires = now.AddDays(policy.RememberDeviceDays),
        });
        return true;
    }

    private static IDataProtector Protector(HttpContext http) =>
        http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
}
