// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>A way to complete the second step: a kind, the method (e-mail and SMS: one per address or number) and the masked target.</summary>
public sealed record SecondFactorOption(string Kind, string? MethodId, string? Target);

public enum SecondFactorOutcome
{
    Succeeded,
    /// <summary>Wrong, used or expired code (one generic answer).</summary>
    Invalid,
    /// <summary>Too many wrong codes for the account: the sign-in has to start again later.</summary>
    Throttled,
    /// <summary>The method is not set up, not allowed or its channel does not work.</summary>
    NotAvailable,
}

public enum CodeSendOutcome { Sent, TooSoon, TooMany, NotAvailable, Failed }

/// <summary>The result of sending a code in the second step.</summary>
public sealed record CodeSendResult(CodeSendOutcome Outcome, string? Target, int RetryAfterSeconds);

/// <summary>
/// The second step of a sign-in (docs/SECURITY.md, "Sign-in methods"): which second factors a local account can use now, sending e-mail and SMS
/// codes, and checking a code of an authenticator app, an e-mail or SMS, or a recovery code. Wrong codes are limited per account
/// (<see cref="AccountThrottles.SecondFactor"/>: 5 in 15 minutes, together with the codes that confirm a new method); the sign-in rate limit per client address
/// applies to the forms as well. Every failure and every code sent is audited, never the code.
/// </summary>
public sealed class SecondFactorService(
    IIdentityDb db,
    IAuditLog audit,
    SignInPolicyStore policies,
    OneTimeCodeStore codes,
    ISignInSecretProtector protector,
    ISignInMailer mailer,
    ISmsSender sms,
    PasswordRecoveryService recovery,
    AccountThrottles throttles)
{
    internal const string SignInPurpose = "sign-in";

    /// <summary>
    /// The second factors of <paramref name="user"/> the policy allows, strongest first, then recovery codes when unused ones are left. A method
    /// whose channel does not work right now is still offered (sending reports the failure): a broken mail server must not turn the second step
    /// off.
    /// </summary>
    public async Task<IReadOnlyList<SecondFactorOption>> OptionsAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        if (user.ExternalProvider is not null) return [];
        var policy = await policies.GetAsync(cancellationToken);
        var options = new List<SecondFactorOption>();
        if (policy.AllowPasskeys && await db.UserPasskeys.AsNoTracking().AnyAsync(p => p.UserId == user.Id, cancellationToken))
            options.Add(new SecondFactorOption(SignInMethodKinds.Passkey, null, null));
        var methods = await db.SignInMethods.AsNoTracking().Where(m => m.UserId == user.Id).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        if (policy.AllowAuthenticatorApp && methods.Any(m => m.Kind == SignInMethodKinds.Totp))
            options.Add(new SecondFactorOption(SignInMethodKinds.Totp, null, null));
        if (policy.AllowEmailCodes)
            options.AddRange(methods.Where(m => m.Kind == SignInMethodKinds.Email && m.Target is not null)
                .Select(m => new SecondFactorOption(SignInMethodKinds.Email, m.Id.ToString("N"), EmailMask.Mask(m.Target!))));
        if (policy.AllowSms)
            options.AddRange(methods.Where(m => m.Kind == SignInMethodKinds.Sms && m.Target is not null)
                .Select(m => new SecondFactorOption(SignInMethodKinds.Sms, m.Id.ToString("N"), PhoneNumbers.Mask(m.Target!))));
        if (options.Count > 0 && await db.RecoveryCodes.AsNoTracking().AnyAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken))
            options.Add(new SecondFactorOption(SignInMethodKinds.RecoveryCode, null, null));
        return options;
    }

    /// <summary>True when a sign-in of <paramref name="user"/> needs the second step (a second factor the policy allows is set up).</summary>
    public async Task<bool> RequiredAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        (await OptionsAsync(user, cancellationToken)).Any(o => o.Kind != SignInMethodKinds.RecoveryCode);

    /// <summary>Sends a code by e-mail or SMS to the method <paramref name="methodId"/> (limits per method; see <see cref="OneTimeCodeStore"/>).</summary>
    public async Task<CodeSendResult> SendCodeAsync(ApplicationUser user, string? methodId, string culture, CancellationToken cancellationToken)
    {
        var method = await FindCodeMethodAsync(user, methodId, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        if (method is null || !policy.Allows(method.Kind))
        {
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.code-sent", Target = user.UserName, Success = false,
                Details = "the method is not set up or not allowed; nothing sent" }, cancellationToken);
            return new CodeSendResult(CodeSendOutcome.NotAvailable, null, 0);
        }
        var target = method.Kind == SignInMethodKinds.Sms ? PhoneNumbers.Mask(method.Target!) : EmailMask.Mask(method.Target!);
        var works = method.Kind == SignInMethodKinds.Sms ? await sms.AvailableAsync(cancellationToken) : await mailer.CodesAvailableAsync(cancellationToken);
        if (!works)
        {
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.code-sent", Target = user.UserName, Success = false,
                Details = $"kind={method.Kind}; {(method.Kind == SignInMethodKinds.Sms ? "SMS" : "e-mail")} is not working (not set up or last test failed); nothing sent" },
                cancellationToken);
            return new CodeSendResult(CodeSendOutcome.NotAvailable, target, 0);
        }
        var key = OneTimeCodeStore.Key(SignInPurpose, user.Id, method.Id.ToString("N"));
        var issue = codes.Issue(key, method.Target!);
        if (issue.Outcome != CodeIssueOutcome.Issued)
        {
            var tooSoon = issue.Outcome == CodeIssueOutcome.TooSoon;
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.code-sent", Target = user.UserName, Success = false,
                Details = $"kind={method.Kind}; to {target}; " + (tooSoon ? "a code was sent less than 30 seconds ago" : "limit reached (5 codes in 15 minutes)") + "; nothing sent" },
                cancellationToken);
            return new CodeSendResult(tooSoon ? CodeSendOutcome.TooSoon : CodeSendOutcome.TooMany, target, Math.Max(1, (int)Math.Ceiling(issue.RetryAfter.TotalSeconds)));
        }
        var result = method.Kind == SignInMethodKinds.Sms
            ? await sms.SendAsync(method.Target!, SmsText.Code(issue.Code!, SignInCodePurpose.SignIn), cancellationToken)
            : await mailer.SendCodeAsync(user, method.Target!, issue.Code!, SignInCodePurpose.SignIn, culture, cancellationToken);
        if (!result.Success) codes.Cancel(key);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.code-sent", Target = user.UserName, Success = result.Success,
            Details = $"kind={method.Kind}; to {target}" + (result.Success ? $"; valid {(int)OneTimeCodeStore.Lifetime.TotalMinutes} minutes" : "; sending failed: " + result.Error) },
            cancellationToken);
        return new CodeSendResult(result.Success ? CodeSendOutcome.Sent : CodeSendOutcome.Failed, target, 0);
    }

    /// <summary>
    /// Checks a code of the second step: <see cref="SignInMethodKinds.Totp"/> (every authenticator app of the account), <see cref="SignInMethodKinds.Email"/>
    /// or <see cref="SignInMethodKinds.Sms"/> (the code sent to <paramref name="methodId"/>) or <see cref="SignInMethodKinds.RecoveryCode"/>.
    /// Failures are counted and audited (<c>login.second-factor-failed</c>); the caller audits the completed sign-in.
    /// </summary>
    public async Task<SecondFactorOutcome> VerifyAsync(ApplicationUser user, string? kind, string? methodId, string? code, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        if (!throttles.SecondFactor.Allows(user.Id, now))
        {
            await FailedAsync(user, kind, "too many wrong codes (5 in 15 minutes)", cancellationToken);
            return SecondFactorOutcome.Throttled;
        }
        var policy = await policies.GetAsync(cancellationToken);
        bool ok;
        switch (kind)
        {
            case SignInMethodKinds.Totp when policy.AllowAuthenticatorApp:
                ok = await VerifyAuthenticatorAsync(user, code, now, cancellationToken);
                break;
            case SignInMethodKinds.Email or SignInMethodKinds.Sms when policy.Allows(kind):
            {
                var method = await FindCodeMethodAsync(user, methodId, cancellationToken);
                if (method is null || method.Kind != kind)
                {
                    await FailedAsync(user, kind, "the method is not set up", cancellationToken);
                    return SecondFactorOutcome.NotAvailable;
                }
                ok = codes.Verify(OneTimeCodeStore.Key(SignInPurpose, user.Id, method.Id.ToString("N")), code, out _);
                if (ok)
                    await db.SignInMethods.Where(m => m.Id == method.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.LastUsedAt, (DateTimeOffset?)now), cancellationToken);
                break;
            }
            case SignInMethodKinds.RecoveryCode:
            {
                var (succeeded, left) = await recovery.RedeemForSignInAsync(user, code, cancellationToken);
                ok = succeeded;
                if (ok)
                    await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.recovery-code-used", Target = user.UserName,
                        Details = $"a recovery code replaced the second factor; {left} unused code(s) left" + (left == 0 ? "; a new set is shown after the sign-in" : "")
                                  }, cancellationToken);
                break;
            }
            default:
                await FailedAsync(user, kind, "the method is not set up or not allowed", cancellationToken);
                return SecondFactorOutcome.NotAvailable;
        }
        if (ok)
        {
            throttles.SecondFactor.Reset(user.Id);
            return SecondFactorOutcome.Succeeded;
        }
        throttles.SecondFactor.RecordFailure(user.Id, now);
        await FailedAsync(user, kind, "wrong, used or expired code", cancellationToken);
        return SecondFactorOutcome.Invalid;
    }

    /// <summary>A failed passkey assertion in the second step counts like a wrong code.</summary>
    public async Task PasskeyFailedAsync(ApplicationUser user, string reason, CancellationToken cancellationToken)
    {
        throttles.SecondFactor.RecordFailure(user.Id, DateTimeOffset.UtcNow);
        await FailedAsync(user, SignInMethodKinds.Passkey, reason, cancellationToken);
    }

    private Task FailedAsync(ApplicationUser user, string? kind, string reason, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.second-factor-failed", Target = user.UserName, Success = false,
            Details = $"kind={(SignInMethodKinds.IsSecondFactor(kind) || kind == SignInMethodKinds.RecoveryCode ? kind : "unknown")}; {reason}" },
            cancellationToken);

    /// <summary>Checks the code against every authenticator app of the account; the matched step is stored atomically (a code works once).</summary>
    private async Task<bool> VerifyAuthenticatorAsync(ApplicationUser user, string? code, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var methods = await db.SignInMethods.AsNoTracking().Where(m => m.UserId == user.Id && m.Kind == SignInMethodKinds.Totp).ToListAsync(cancellationToken);
        Guid? matched = null;
        long step = 0;
        foreach (var method in methods)
        {
            var key = method.ProtectedSecret is null ? null : protector.Unprotect(method.ProtectedSecret, SignInProtectionPurposes.AuthenticatorKey);
            if (key is null) continue;
            if (AuthenticatorApp.Verify(key, code, method.LastTimeStep, now) is { } accepted && matched is null)
            {
                matched = method.Id;
                step = accepted;
            }
        }
        if (matched is not { } id) return false;
        var updated = await db.SignInMethods.Where(m => m.Id == id && m.LastTimeStep < step)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LastTimeStep, step).SetProperty(m => m.LastUsedAt, (DateTimeOffset?)now), cancellationToken);
        return updated == 1;
    }

    private async Task<UserSignInMethod?> FindCodeMethodAsync(ApplicationUser user, string? methodId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(methodId, "N", out var id)) return null;
        return await db.SignInMethods.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id && m.UserId == user.Id
            && (m.Kind == SignInMethodKinds.Email || m.Kind == SignInMethodKinds.Sms) && m.Target != null, cancellationToken);
    }
}

/// <summary>
/// Whether a signed-in local account still has to set up a second factor (the policy requires one and none of an allowed kind is set up;
/// administrators need one besides SMS), cached for a few seconds per user. Changes in this process invalidate the entry at once.
/// </summary>
public sealed class TwoFactorEnrollmentGate
{
    public static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(15);
    private readonly IServiceScopeFactory scopes;
    private readonly IMemoryCache cache;
    private readonly SignInPolicyStore policies;
    private int version;

    public TwoFactorEnrollmentGate(IServiceScopeFactory scopes, IMemoryCache cache, SignInPolicyStore policies)
    {
        this.scopes = scopes;
        this.cache = cache;
        this.policies = policies;
        policies.Changed += () => Interlocked.Increment(ref version);
    }

    public async Task<bool> IsRequiredAsync(string userId, CancellationToken cancellationToken = default)
    {
        var key = Key(userId);
        if (cache.TryGetValue(key, out bool required)) return required;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.ExternalProvider }).FirstOrDefaultAsync(cancellationToken);
        required = false;
        if (user is { ExternalProvider: null })
        {
            var policy = await policies.GetAsync(cancellationToken);
            var administrator = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                                       where ur.UserId == userId && r.Name == Roles.Administrator select ur.UserId).AnyAsync(cancellationToken);
            required = policy.RequiresSecondFactor(administrator) && !await SignInFactors.HasRequiredFactorAsync(db, userId, administrator, policy, cancellationToken);
        }
        cache.Set(key, required, CacheTime);
        return required;
    }

    public void Invalidate(string userId) => cache.Remove(Key(userId));

    private string Key(string userId) => "two-factor-setup-required:" + Volatile.Read(ref version) + ":" + userId;
}
