// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Identity;

/// <summary>
/// Format of recovery codes: <see cref="Count"/> codes per set, each 10 characters of a 32-letter alphabet (50 bits) written as
/// <c>xxxxx-xxxxx</c>. The alphabet leaves out the look-alikes 0, 1, l and o; input is compared without case, spaces and dashes.
/// </summary>
public static class RecoveryCodeFormat
{
    public const int Count = 10;
    public const int Length = 10;
    public const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    public static string NewCode()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(chars[..5]) + "-" + new string(chars[5..]);
    }

    /// <summary>The code without separators in lower case, or null when it cannot be a code (wrong length or characters).</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 64) return null;
        var chars = input.Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToLowerInvariant).ToArray();
        return chars.Length == Length && chars.All(c => Alphabet.Contains(c, StringComparison.Ordinal)) ? new string(chars) : null;
    }
}

/// <summary>Failed attempts per key (an account name) within a sliding window; used to limit guessing per account.</summary>
public sealed class AttemptThrottle(int maxFailures, TimeSpan window)
{
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> failures = new(StringComparer.Ordinal);

    public int MaxFailures => maxFailures;
    public TimeSpan Window => window;

    public bool Allows(string key, DateTimeOffset now)
    {
        if (!failures.TryGetValue(key, out var list)) return true;
        lock (list)
        {
            list.RemoveAll(t => now - t >= window);
            return list.Count < maxFailures;
        }
    }

    public void RecordFailure(string key, DateTimeOffset now)
    {
        var list = failures.GetOrAdd(key, _ => []);
        lock (list)
        {
            list.RemoveAll(t => now - t >= window);
            list.Add(now);
        }
    }

    public void Reset(string key) => failures.TryRemove(key, out _);
}

/// <summary>
/// The per-account limits of failed attempts, one instance per host (a singleton): every host counts its own attempts. They were static
/// fields before, shared by every host of a process: the test hosts of one test run counted the wrong codes of each other's accounts of
/// the same name and refused a right code as "too many attempts".
/// </summary>
public sealed class AccountThrottles
{
    /// <summary>Wrong recovery codes per account name: 5 in 15 minutes (the sign-in rate limit per client address applies as well).</summary>
    public AttemptThrottle RecoveryCodes { get; } = new(5, TimeSpan.FromMinutes(15));

    /// <summary>Wrong second-step codes per account (also the codes that confirm a new method and failed passkey checks): 5 in 15 minutes.</summary>
    public AttemptThrottle SecondFactor { get; } = new(5, TimeSpan.FromMinutes(15));

    /// <summary>Wrong current passwords per account (password changes, new recovery codes, confirmations of identity): 5 in 15 minutes.</summary>
    public AttemptThrottle CurrentPassword { get; } = new(5, TimeSpan.FromMinutes(15));

    /// <summary>Sign-in links per account: 3 in 15 minutes.</summary>
    public AttemptThrottle SignInLinks { get; } = new(3, TimeSpan.FromMinutes(15));

    /// <summary>Password reset e-mails per account: 3 per hour.</summary>
    public AttemptThrottle PasswordResetMails { get; } = new(3, TimeSpan.FromHours(1));
}

/// <summary>
/// Whether a signed-in user still has to save recovery codes (<see cref="ApplicationUser.RecoveryCodesRequired"/>), cached for a few
/// seconds per user; changes made in this process invalidate the entry at once, the command-line tool's changes take effect after the
/// cache time.
/// </summary>
public sealed class RecoveryCodeGate(IServiceScopeFactory scopes, IMemoryCache cache)
{
    public static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(15);

    public async Task<bool> IsRequiredAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(Key(userId), out bool required)) return required;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        required = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.RecoveryCodesRequired && u.ExternalProvider == null)
            .FirstOrDefaultAsync(cancellationToken);
        cache.Set(Key(userId), required, CacheTime);
        return required;
    }

    public void Invalidate(string userId) => cache.Remove(Key(userId));

    private static string Key(string userId) => "recovery-codes-required:" + userId;
}

/// <summary>A new set of recovery codes (shown once) and the id that confirms exactly this set.</summary>
public sealed record RecoveryCodeSet(string BatchId, IReadOnlyList<string> Codes, DateTimeOffset CreatedAt);

/// <summary>Recovery code state of an account.</summary>
public sealed record RecoveryCodeStatus(bool IsLocal, bool Required, int Unused);

public enum PasswordRecoveryOutcome
{
    Succeeded,
    /// <summary>Unknown or disabled account, wrong or used code, invalid or expired link: one generic answer.</summary>
    Invalid,
    /// <summary>The account signs in with an identity provider; the password is reset there.</summary>
    ExternalAccount,
    /// <summary>Too many failed attempts for the account.</summary>
    Throttled,
    /// <summary>The new password breaks the password rules (<see cref="PasswordRecoveryResult.Errors"/>).</summary>
    PasswordRejected,
}

public sealed record PasswordRecoveryResult(PasswordRecoveryOutcome Outcome, IReadOnlyList<string> Errors)
{
    public static PasswordRecoveryResult Of(PasswordRecoveryOutcome outcome) => new(outcome, []);
}

/// <summary>
/// Recovery codes (offline password reset) and the completion of an e-mail password reset. Codes are stored as password hashes
/// (the configured <see cref="IPasswordHasher{TUser}"/>: PBKDF2), are compared in constant time and work once. Redeeming a code or a
/// reset link ends every session of the account (security stamp), ends a lockout and is audited without the secret.
/// </summary>
public sealed class PasswordRecoveryService(
    IIdentityDb db,
    UserManager<ApplicationUser> users,
    IAuditLog audit,
    AccessScopeResolver resolver,
    RecoveryCodeGate gate,
    AccountThrottles throttles)
{
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), RecoveryCodeFormat.NewCode()));

    public async Task<RecoveryCodeStatus> GetStatusAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.ExternalProvider, u.RecoveryCodesRequired }).FirstOrDefaultAsync(cancellationToken)
                   ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        var unused = await db.RecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAt == null, cancellationToken);
        return new RecoveryCodeStatus(user.ExternalProvider is null, user.ExternalProvider is null && user.RecoveryCodesRequired, unused);
    }

    /// <summary>
    /// Replaces the codes of a local account with a new set and returns it (plain codes exist only in the result). Audited as
    /// <c>user.recovery-codes-generated</c> (never the codes) with the channel that shows them once.
    /// </summary>
    public async Task<RecoveryCodeSet> GenerateAsync(ApplicationUser user, CancellationToken cancellationToken, string channel = "system", string? reason = null)
    {
        var unused = await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken);
        var set = await GenerateCoreAsync(user, cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.recovery-codes-generated", Target = user.UserName,
            Details = $"{RecoveryCodeFormat.Count} new codes, shown once ({reason ?? "generated"}); {unused} unused code(s) of the previous set invalidated; channel={channel}" },
            cancellationToken);
        return set;
    }

    private async Task<RecoveryCodeSet> GenerateCoreAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        if (user.ExternalProvider is not null) throw ValidationException.For("user", ServiceMessages.RecoveryCodesLocalOnly);
        var batch = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var codes = Enumerable.Range(0, RecoveryCodeFormat.Count).Select(_ => RecoveryCodeFormat.NewCode()).ToList();
        await db.RecoveryCodes.Where(c => c.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        foreach (var code in codes)
            db.RecoveryCodes.Add(new RecoveryCode
            {
                UserId = user.Id, BatchId = batch, CreatedAt = now,
                Hash = users.PasswordHasher.HashPassword(user, RecoveryCodeFormat.Normalize(code)!),
            });
        await db.SaveChangesAsync(cancellationToken);
        return new RecoveryCodeSet(batch, codes, now);
    }

    /// <summary>
    /// The set the user has to save now: a new set while the account must save codes (every call replaces the previous unsaved set), or null
    /// when nothing is pending.
    /// </summary>
    public async Task<RecoveryCodeSet?> PendingSetAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (user.ExternalProvider is not null || !user.RecoveryCodesRequired) return null;
        return await GenerateAsync(user, cancellationToken, "ui", "shown on the recovery codes page after sign-in");
    }

    /// <summary>The user saved the set <paramref name="batchId"/>: the requirement ends if it is still the account's current set.</summary>
    public async Task<bool> ConfirmAsync(string userId, string? batchId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (!user.RecoveryCodesRequired) return true;
        var batches = await db.RecoveryCodes.Where(c => c.UserId == userId && c.UsedAt == null).Select(c => c.BatchId).Distinct().ToListAsync(cancellationToken);
        if (batches.Count != 1 || !string.Equals(batches[0], batchId, StringComparison.Ordinal))
        {
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.recovery-codes-save-failed", Target = user.UserName, Success = false,
                Details = "the confirmed set is not the current one (replaced, e.g. in another tab); channel=ui" }, cancellationToken);
            return false;
        }
        user.RecoveryCodesRequired = false;
        await users.UpdateAsync(user);
        gate.Invalidate(userId);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.recovery-codes-saved", Target = user.UserName,
            Details = "recovery codes required: true -> false; channel=ui" }, cancellationToken);
        return true;
    }

    /// <summary>
    /// Invalidates the codes of a local account; the user gets and has to save a new set at the next sign-in. With a
    /// <paramref name="reason"/> it is audited as <c>user.recovery-codes-invalidated</c> (callers that audit the whole action pass none).
    /// </summary>
    public async Task RequireNewCodesAsync(ApplicationUser user, CancellationToken cancellationToken, string? reason = null, string? actor = null, string? actorId = null)
    {
        if (user.ExternalProvider is not null) return;
        var unused = await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken);
        await db.RecoveryCodes.Where(c => c.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        var wasRequired = user.RecoveryCodesRequired;
        user.RecoveryCodesRequired = true;
        await users.UpdateAsync(user);
        gate.Invalidate(user.Id);
        if (reason is not null)
            await audit.WriteAsync(new AuditEvent { Actor = actor ?? user.UserName!, ActorId = actorId ?? user.Id, Action = "user.recovery-codes-invalidated", Target = user.UserName,
                Details = $"{reason}; {unused} unused code(s) invalidated; recovery codes required: {(wasRequired ? "true" : "false")} -> true" }, cancellationToken);
    }

    /// <summary>Administrator: invalidates the user's codes; the user sees a new set at the next sign-in. Audited.</summary>
    public async Task RegenerateForUserAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (user.ExternalProvider is not null) throw ValidationException.For("user", ServiceMessages.RecoveryCodesLocalOnly);
        var unused = await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken);
        await RequireNewCodesAsync(user, cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.recovery-codes-regenerated", Target = user.UserName,
            Details = $"by an administrator; {unused} unused code(s) invalidated; new codes are shown at the next sign-in; channel={scope.Channel}" }, cancellationToken);
    }

    /// <summary>
    /// The signed-in user replaces their own codes (current password required; wrong passwords are limited like password changes). Returns
    /// the new set, shown once.
    /// </summary>
    public async Task<RecoveryCodeSet> RegenerateOwnAsync(AccessScope scope, string currentPassword, CancellationToken cancellationToken)
    {
        if (scope.UserId is null || scope.ApiKeyId is not null) throw new AccessDeniedException(ServiceMessages.PasswordChangeSignIn);
        var user = await users.FindByIdAsync(scope.UserId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (user.ExternalProvider is not null) throw ValidationException.For("user", ServiceMessages.RecoveryCodesLocalOnly);
        if (!throttles.CurrentPassword.Allows(user.Id, DateTimeOffset.UtcNow))
            throw ValidationException.For("recoveryPassword", ServiceMessages.PasswordChangeThrottled);
        if (!await users.CheckPasswordAsync(user, currentPassword ?? ""))
        {
            throttles.CurrentPassword.RecordFailure(user.Id, DateTimeOffset.UtcNow);
            await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.recovery-codes-regenerate-failed", Target = user.UserName,
                Success = false, Details = $"wrong current password; channel={scope.Channel}" }, cancellationToken);
            throw ValidationException.For("recoveryPassword", ServiceMessages.WrongCurrentPassword);
        }
        throttles.CurrentPassword.Reset(user.Id);
        var unused = await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken);
        var set = await GenerateCoreAsync(user, cancellationToken);
        if (user.RecoveryCodesRequired)
        {
            user.RecoveryCodesRequired = false;
            await users.UpdateAsync(user);
            gate.Invalidate(user.Id);
        }
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.recovery-codes-regenerated", Target = user.UserName,
            Details = $"by the user (current password confirmed); {RecoveryCodeFormat.Count} new codes shown once; {unused} unused code(s) invalidated; channel={scope.Channel}" },
            cancellationToken);
        return set;
    }

    /// <summary>
    /// Sets a new password with a recovery code. The password rules are checked first (independent of the account); unknown accounts,
    /// disabled accounts and wrong codes take the same time and give the same answer.
    /// </summary>
    public async Task<PasswordRecoveryResult> RedeemAsync(string? userName, string? code, string? newPassword, CancellationToken cancellationToken)
    {
        var name = (userName ?? "").Trim();
        var key = name.ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;
        var rules = await ValidatePasswordAsync(newPassword ?? "");
        if (rules.Count > 0)
        {
            await audit.WriteAsync(new AuditEvent { Actor = Short(name.Length == 0 ? "?" : name), Action = "user.recovery-code-failed", Success = false,
                Details = "the new password breaks the password rules (the code was not checked)" }, cancellationToken);
            return new PasswordRecoveryResult(PasswordRecoveryOutcome.PasswordRejected, rules);
        }
        if (!throttles.RecoveryCodes.Allows(key, now))
        {
            await audit.WriteAsync(new AuditEvent { Actor = Short(name), Action = "user.recovery-code-failed", Success = false, Details = "too many attempts" }, cancellationToken);
            return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Throttled);
        }
        var normalized = RecoveryCodeFormat.Normalize(code);
        var user = name.Length is 0 or > 256 ? null : await users.FindByNameAsync(name);
        if (user is { ExternalProvider: not null, IsEnabled: true })
        {
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.recovery-code-failed", Success = false,
                Details = "account of an identity provider" }, cancellationToken);
            return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.ExternalAccount);
        }
        var codes = user is { IsEnabled: true }
            ? await db.RecoveryCodes.Where(c => c.UserId == user.Id && c.UsedAt == null).ToListAsync(cancellationToken)
            : [];
        // Every stored code is verified (and missing ones replaced by a dummy check), so the time does not tell whether the account
        // exists, how many codes it has left or which code matched.
        RecoveryCode? match = null;
        var subject = user ?? new ApplicationUser();
        for (var i = 0; i < Math.Max(codes.Count, RecoveryCodeFormat.Count); i++)
        {
            var hash = i < codes.Count ? codes[i].Hash : DummyHash.Value;
            var verified = users.PasswordHasher.VerifyHashedPassword(subject, hash, normalized ?? "-") != PasswordVerificationResult.Failed;
            if (verified && i < codes.Count && normalized is not null) match ??= codes[i];
        }
        if (user is null || match is null)
        {
            throttles.RecoveryCodes.RecordFailure(key, now);
            await audit.WriteAsync(new AuditEvent { Actor = Short(name.Length == 0 ? "?" : name), ActorId = user?.Id, Action = "user.recovery-code-failed", Success = false,
                Details = user is null ? "unknown or disabled user" : "wrong or used recovery code" }, cancellationToken);
            return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Invalid);
        }
        // Claim the code (a concurrent use of the same code finds it used).
        var claimed = await db.RecoveryCodes.Where(c => c.Id == match.Id && c.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, (DateTimeOffset?)now), cancellationToken);
        if (claimed == 0) return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Invalid);
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var reset = await users.ResetPasswordAsync(user, token, newPassword!);
        if (!reset.Succeeded)
        {
            await db.RecoveryCodes.Where(c => c.Id == match.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, (DateTimeOffset?)null), cancellationToken);
            return new PasswordRecoveryResult(PasswordRecoveryOutcome.PasswordRejected, reset.Errors.Select(e => e.Description).ToList());
        }
        var left = codes.Count - 1;
        await FinishResetAsync(user, cancellationToken);
        if (left == 0)
        {
            // The last code is used: the account gets a new set at the next sign-in.
            user.RecoveryCodesRequired = true;
            await users.UpdateAsync(user);
            gate.Invalidate(user.Id);
        }
        throttles.RecoveryCodes.Reset(key);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.recovery-code-used", Target = user.UserName,
            Details = $"password reset with a recovery code; {left} unused code(s) left; all sessions ended" }, cancellationToken);
        return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Succeeded);
    }

    /// <summary>
    /// The second step of a sign-in with a recovery code instead of the second factor (docs/SECURITY.md, "Sign-in methods"): the code is used up;
    /// after the last one the account saves a new set right after the sign-in. Every stored code is checked (the same time per account). The
    /// caller limits attempts and audits.
    /// </summary>
    public async Task<(bool Succeeded, int Left)> RedeemForSignInAsync(ApplicationUser user, string? code, CancellationToken cancellationToken)
    {
        var normalized = RecoveryCodeFormat.Normalize(code);
        var codes = user.ExternalProvider is null
            ? await db.RecoveryCodes.Where(c => c.UserId == user.Id && c.UsedAt == null).ToListAsync(cancellationToken)
            : [];
        RecoveryCode? match = null;
        for (var i = 0; i < Math.Max(codes.Count, RecoveryCodeFormat.Count); i++)
        {
            var hash = i < codes.Count ? codes[i].Hash : DummyHash.Value;
            var verified = users.PasswordHasher.VerifyHashedPassword(user, hash, normalized ?? "-") != PasswordVerificationResult.Failed;
            if (verified && i < codes.Count && normalized is not null) match ??= codes[i];
        }
        if (match is null) return (false, codes.Count);
        var now = DateTimeOffset.UtcNow;
        var claimed = await db.RecoveryCodes.Where(c => c.Id == match.Id && c.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, (DateTimeOffset?)now), cancellationToken);
        if (claimed == 0) return (false, codes.Count);
        var left = codes.Count - 1;
        if (left == 0)
        {
            // The last code is used: the account saves a new set right after this sign-in.
            user.RecoveryCodesRequired = true;
            await users.UpdateAsync(user);
            gate.Invalidate(user.Id);
        }
        return (true, left);
    }

    /// <summary>Completes an e-mail password reset: the link's token is bound to the account's security stamp and expires (30 minutes).</summary>
    public async Task<PasswordRecoveryResult> ResetWithEmailTokenAsync(string? userId, string? token, string? newPassword, CancellationToken cancellationToken)
    {
        var rules = await ValidatePasswordAsync(newPassword ?? "");
        if (rules.Count > 0)
        {
            await audit.WriteAsync(new AuditEvent { Actor = "?", ActorId = userId is { Length: <= 450 } ? userId : null, Action = "user.password-reset-link-failed",
                Success = false, Details = "the new password breaks the password rules (the link stays valid)" }, cancellationToken);
            return new PasswordRecoveryResult(PasswordRecoveryOutcome.PasswordRejected, rules);
        }
        var user = string.IsNullOrEmpty(userId) || userId.Length > 450 ? null : await users.FindByIdAsync(userId);
        if (user is null || !user.IsEnabled || user.ExternalProvider is not null || string.IsNullOrEmpty(token) || token.Length > 2048)
        {
            await audit.WriteAsync(new AuditEvent { Actor = user?.UserName ?? "?", ActorId = user?.Id, Action = "user.password-reset-link-failed", Success = false,
                Details = "unknown, disabled or external account, or no token" }, cancellationToken);
            return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Invalid);
        }
        var reset = await users.ResetPasswordAsync(user, token, newPassword!);
        if (!reset.Succeeded)
        {
            if (reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
            {
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.password-reset-link-failed", Success = false,
                    Details = "invalid, used or expired link" }, cancellationToken);
                return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Invalid);
            }
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.password-reset-link-failed", Success = false,
                Details = "the new password was rejected (the link stays valid)" }, cancellationToken);
            return new PasswordRecoveryResult(PasswordRecoveryOutcome.PasswordRejected, reset.Errors.Select(e => e.Description).ToList());
        }
        await FinishResetAsync(user, cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.password-reset-by-email", Target = user.UserName,
            Details = "password reset with an e-mail link; all sessions ended" }, cancellationToken);
        return PasswordRecoveryResult.Of(PasswordRecoveryOutcome.Succeeded);
    }

    /// <summary>After a reset: the lockout ends and a new security stamp ends every session.</summary>
    private async Task FinishResetAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await users.UpdateSecurityStampAsync(user);
        resolver.Invalidate(user.Id);
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>The password rules (they do not depend on the account), as messages.</summary>
    private async Task<IReadOnlyList<string>> ValidatePasswordAsync(string password)
    {
        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, new ApplicationUser(), password);
            if (!result.Succeeded) errors.AddRange(result.Errors.Select(e => e.Description));
        }
        return errors;
    }

    private static string Short(string value) => value.Length <= 100 ? value : value[..100];
}
