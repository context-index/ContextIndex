// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ContextIndex.Web.Security;

/// <summary>
/// Forgotten passwords and recovery codes (docs/SECURITY.md#forgotten-passwords): saving the codes after sign-in, resetting a password with
/// a recovery code or an e-mail link, and the optional e-mail step of the first-run setup. The anonymous forms share the sign-in rate limit
/// per client address; the services limit attempts per account. Answers never tell whether an account exists.
/// </summary>
public static class RecoveryEndpoints
{
    public const string RecoverPath = "/account/recover";
    public const string ForgotPath = "/account/forgot-password";
    public const string ResetPath = PasswordResetMailer.ResetPath;
    public const string SetupEmailPath = "/account/setup/email";

    public static void MapRecoveryEndpoints(this RouteGroupBuilder account)
    {
        // The user saved the set shown on the recovery codes page.
        account.MapPost("/recovery-codes/confirm", async (HttpContext http, PasswordRecoveryService recovery, IAuditLog audit, [FromForm] string? batch,
            [FromForm] string? saved, [FromForm] string? returnUrl, [FromForm] string? setup) =>
        {
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var query = (setup == "1" ? "setup=1&" : "") + "returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(returnUrl));
            if (!string.Equals(saved, "true", StringComparison.OrdinalIgnoreCase))
            {
                await audit.WriteAsync(new AuditEvent { Actor = http.User.Identity?.Name ?? "?", ActorId = userId, Action = "user.recovery-codes-save-failed", Success = false,
                    Target = http.User.Identity?.Name, Details = "the confirmation was not ticked; a new set is shown; channel=ui" });
                return Results.LocalRedirect(RecoveryCodeGateMiddleware.PagePath + "?error=confirm&" + query);
            }
            if (!await recovery.ConfirmAsync(userId, batch, http.RequestAborted))
                return Results.LocalRedirect(RecoveryCodeGateMiddleware.PagePath + "?error=outdated&" + query);
            return Results.LocalRedirect(setup == "1" ? SetupEmailPath : AccountEndpoints.SafeReturnUrl(returnUrl));
        }).Audited("user.recovery-codes-saved").RequireAuthorization(Modules.Identity.Policies.Interactive);

        // A new password with a recovery code (local accounts).
        account.MapPost("/recover", async (PasswordRecoveryService recovery, SetupDatabaseResults results, HttpContext http, IAuditLog audit, [FromForm] string? userName,
            [FromForm] string? code, [FromForm] string? password, [FromForm] string? confirmPassword) =>
        {
            if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
            {
                await audit.WriteAsync(new AuditEvent { Actor = Short(userName), Action = "user.recovery-code-failed", Success = false,
                    Details = "the new passwords do not match (the code was not checked); channel=ui" });
                return Results.LocalRedirect(RecoverPath + "?error=mismatch");
            }
            var result = await recovery.RedeemAsync(userName, code, password, http.RequestAborted);
            return result.Outcome switch
            {
                PasswordRecoveryOutcome.Succeeded => Results.LocalRedirect("/account/login?changed=recovery"),
                PasswordRecoveryOutcome.ExternalAccount => Results.LocalRedirect(RecoverPath + "?error=external"),
                PasswordRecoveryOutcome.Throttled => Results.LocalRedirect(RecoverPath + "?error=throttled"),
                PasswordRecoveryOutcome.PasswordRejected => Results.LocalRedirect(RecoverPath + "?error=password&details=" + results.Add(new SetupDatabaseEntry { Errors = result.Errors })),
                _ => Results.LocalRedirect(RecoverPath + "?error=invalid"),
            };
        }).Audited("user.recovery-code-used").RequireRateLimiting(RateLimiting.AuthPolicy);

        // "Forgot password?": the same answer whether an account exists or not.
        account.MapPost("/forgot-password", async (HttpContext http, PasswordResetMailer mailer, ContextIndexOptions options, IAuditLog audit,
            [FromForm] string? nameOrEmail) =>
        {
            var queued = await mailer.RequestAsync(nameOrEmail, CultureInfo.CurrentUICulture.Name, FallbackBaseUrl(http, options),
                http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted);
            // A queued request is audited when it is handled (sent or not); an unavailable one here.
            if (!queued)
                await audit.WriteAsync(new AuditEvent { Actor = TypedAccountName.ForAudit(nameOrEmail), Action = "user.password-reset-requested", Success = false,
                    Details = "password reset by e-mail is not available (e-mail not set up, not tested or switched off); nothing sent; channel=ui" });
            return Results.LocalRedirect(ForgotPath + (queued ? "?sent=1" : "?error=unavailable"));
        }).Audited("user.password-reset-requested").RequireRateLimiting(RateLimiting.AuthPolicy);

        // The e-mail link's form.
        account.MapPost("/reset-password", async (PasswordRecoveryService recovery, SetupDatabaseResults results, HttpContext http, IAuditLog audit,
            [FromForm] string? user, [FromForm] string? token, [FromForm] string? password, [FromForm] string? confirmPassword) =>
        {
            var again = ResetPath + "?user=" + Uri.EscapeDataString(user ?? "") + "&token=" + Uri.EscapeDataString(token ?? "");
            if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
            {
                await audit.WriteAsync(new AuditEvent { Actor = "?", ActorId = user is { Length: <= 450 } ? user : null, Action = "user.password-reset-link-failed",
                    Success = false, Details = "the new passwords do not match (the link stays valid); channel=ui" });
                return Results.LocalRedirect(again + "&error=mismatch");
            }
            var result = await recovery.ResetWithEmailTokenAsync(user, token, password, http.RequestAborted);
            return result.Outcome switch
            {
                PasswordRecoveryOutcome.Succeeded => Results.LocalRedirect("/account/login?changed=email"),
                PasswordRecoveryOutcome.PasswordRejected => Results.LocalRedirect(again + "&error=password&details=" + results.Add(new SetupDatabaseEntry { Errors = result.Errors })),
                _ => Results.LocalRedirect(ResetPath + "?error=invalid"),
            };
        }).Audited("user.password-reset-by-email").RequireRateLimiting(RateLimiting.AuthPolicy);

        // First-run setup, optional e-mail step: save the SMTP settings and send a test message (or skip).
        account.MapPost("/setup/email", async (HttpContext http, NotificationAdminService notifications, NotificationSettingsStore store, SetupEmailResults results,
            UserManager<ApplicationUser> users, IAuditLog audit, ContextIndexOptions options, [FromForm] string? intent, [FromForm] string? host, [FromForm] string? port, [FromForm] string? security,
            [FromForm] string? smtpUser, [FromForm] string? smtpPassword, [FromForm] string? fromAddress, [FromForm] string? fromName, [FromForm] string? testTo) =>
        {
            var scope = await http.GetAccessScopeAsync();
            if (intent != "test")
            {
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "setup.email-skipped",
                    Details = "the optional e-mail step of the first-run setup was skipped; channel=ui" });
                return Results.LocalRedirect(SetupCloudStep.AfterEmailStep(options));
            }
            var settings = (await store.GetAsync(http.RequestAborted)).Clone();
            settings.Email.Enabled = true;
            settings.Email.Host = host;
            settings.Email.Port = int.TryParse(port, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;
            settings.Email.Security = security ?? SmtpSecurityModes.StartTls;
            settings.Email.UserName = smtpUser;
            settings.Email.FromAddress = fromAddress;
            settings.Email.FromName = fromName ?? "ContextIndex";
            var entry = new SetupEmailEntry
            {
                Host = host?.Trim(), Port = settings.Email.Port, Security = settings.Email.Security, UserName = smtpUser?.Trim(), FromAddress = fromAddress?.Trim(),
                FromName = fromName?.Trim(), TestTo = testTo?.Trim(),
            };
            var to = testTo?.Trim() ?? "";
            try
            {
                if (!NotificationSettings.IsEmail(to))
                    throw new ValidationException(new Dictionary<string, string[]> { ["to"] = [Core.Text.ServiceMessages.NtfEmailAddressInvalid] });
                await notifications.SaveAsync(scope, new NotificationSettingsUpdate { Settings = settings, SmtpPassword = string.IsNullOrEmpty(smtpPassword) ? null : smtpPassword },
                    http.RequestAborted);
                // The administrator's own address (the first administrator has none yet): receives notifications and can reset the password by e-mail.
                if (await users.FindByIdAsync(scope.UserId!) is { } admin && string.IsNullOrWhiteSpace(admin.Email))
                {
                    admin.Email = to;
                    await users.UpdateAsync(admin);
                    await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.email-changed", Target = admin.UserName,
                        Details = $"e-mail: (none) -> {to}; first-run setup e-mail step; channel=ui" });
                }
                var test = await notifications.TestEmailAsync(scope, to, http.RequestAborted);
                entry = entry with { Succeeded = test.Success, Error = test.Error };
            }
            catch (ValidationException ex)
            {
                entry = entry with { Errors = ex.Errors.SelectMany(e => e.Value).Distinct().ToList() };
            }
            catch (Exception ex) when (SafeErrors.IsUserFacing(ex))
            {
                entry = entry with { Errors = [ex.Message] };
            }
            return Results.LocalRedirect(SetupEmailPath + "?result=" + results.Add(entry));
        }).Audited("notifications.settings-updated", "setup e-mail").RequireAuthorization(Modules.Identity.Policies.Administrator);
    }

    /// <summary>
    /// The address of reset links when no public address is configured: only in local mode for a direct loopback request (the Host header
    /// is then a loopback name, so a forged Host cannot redirect a link). Central mode needs <c>ContextIndex:PublicBaseUrl</c>.
    /// </summary>
    private static string Short(string? value) => string.IsNullOrWhiteSpace(value) ? "?" : value.Length <= 100 ? value.Trim() : value.Trim()[..100];

    public static string? FallbackBaseUrl(HttpContext http, ContextIndexOptions options) =>
        options.DeploymentMode == DeploymentMode.Local && AccountEndpoints.IsLocalRequest(http) ? $"{http.Request.Scheme}://{http.Request.Host}" : null;
}

/// <summary>What the e-mail step of the setup shows after a post: the entered values (never the password) and the test result.</summary>
public sealed record SetupEmailEntry
{
    public string? Host { get; init; }
    public int Port { get; init; } = 587;
    public string? Security { get; init; }
    public string? UserName { get; init; }
    public string? FromAddress { get; init; }
    public string? FromName { get; init; }
    public string? TestTo { get; init; }
    public bool? Succeeded { get; init; }
    public string? Error { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];
}

/// <summary>Results of the setup e-mail step for the redirect that shows them (short-lived, in memory, keyed by an unguessable id).</summary>
public sealed class SetupEmailResults
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (SetupEmailEntry Entry, DateTimeOffset Expires)> entries = new(StringComparer.Ordinal);

    public string Add(SetupEmailEntry entry)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (key, value) in entries)
            if (value.Expires <= now) entries.TryRemove(key, out _);
        while (entries.Count >= 50 && entries.Keys.FirstOrDefault() is { } oldest) entries.TryRemove(oldest, out _);
        var id = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        entries[id] = (entry, now + TimeSpan.FromMinutes(15));
        return id;
    }

    public SetupEmailEntry? Get(string? id) => id is not null && entries.TryGetValue(id, out var value) && value.Expires > DateTimeOffset.UtcNow ? value.Entry : null;
}
