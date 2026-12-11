// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>A sign-in method as the user and administrators see it (never a secret; addresses and numbers masked).</summary>
public sealed record SignInMethodInfo(string Kind, string Id, string Name, string? Target, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

/// <summary>The sign-in methods of the signed-in user, the policy that applies and what can be set up.</summary>
public sealed record SignInMethodsOverview(
    bool IsLocal,
    bool IsAdministrator,
    IReadOnlyList<SignInMethodInfo> Methods,
    SignInPolicy Policy,
    bool SecondFactorRequired,
    bool HasRequiredFactor,
    bool EmailCodesAvailable,
    bool SmsAvailable,
    bool HasEmailAddress,
    int RecoveryCodesLeft);

/// <summary>A new authenticator key to show as QR code and text until its first code is confirmed.</summary>
public sealed record AuthenticatorSetup(string Key, string FormattedKey);

/// <summary>Per kind: how many methods a user has (the Users &amp; Access list).</summary>
public sealed record SignInMethodCounts(int AuthenticatorApps, int Passkeys, int EmailCodes, int Sms)
{
    public static readonly SignInMethodCounts None = new(0, 0, 0, 0);
    public int Total => AuthenticatorApps + Passkeys + EmailCodes + Sms;
}

/// <summary>
/// Sign-in methods of local accounts (docs/SECURITY.md, "Sign-in methods"): users add, rename and remove their second factors and passkeys
/// after confirming their identity (current password, a passkey, or a sign-in within the last minutes), administrators see and reset them.
/// Accounts of an identity provider have none (managed there). Every change and every refusal is audited (<c>user.sign-in-method-*</c>).
/// </summary>
public sealed class SignInMethodService(
    IIdentityDb db,
    UserManager<ApplicationUser> users,
    IAuditLog audit,
    SignInPolicyStore policies,
    ReauthenticationTokens reauthentication,
    PendingAuthenticatorKeys pendingKeys,
    OneTimeCodeStore codes,
    ISignInSecretProtector protector,
    ISignInMailer mailer,
    ISmsSender sms,
    TwoFactorEnrollmentGate gate,
    PasswordRecoveryService recovery,
    AccessScopeResolver resolver,
    AccountThrottles throttles)
{
    public const int MaxNameLength = 64;
    /// <summary>Methods per kind and user.</summary>
    public const int MaxPerKind = 10;
    internal const string VerifyPurpose = "verify";

    public async Task<SignInMethodsOverview> OverviewAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope, allowExternal: true);
        var policy = await policies.GetAsync(cancellationToken);
        var administrator = await users.IsInRoleAsync(user, Roles.Administrator);
        if (user.ExternalProvider is not null)
            return new SignInMethodsOverview(false, administrator, [], policy, false, true, false, false, false, 0);
        var methods = await ListAsync(user, cancellationToken);
        var left = await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken);
        return new SignInMethodsOverview(true, administrator, methods, policy, policy.RequiresSecondFactor(administrator),
            await SignInFactors.HasRequiredFactorAsync(db, user.Id, administrator, policy, cancellationToken),
            await mailer.CodesAvailableAsync(cancellationToken), await sms.AvailableAsync(cancellationToken), !string.IsNullOrWhiteSpace(user.Email), left);
    }

    /// <summary>The methods of a user, strongest first (passkeys, authenticator apps, e-mail, SMS), each kind by creation.</summary>
    public async Task<IReadOnlyList<SignInMethodInfo>> ListAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var list = new List<SignInMethodInfo>();
        var passkeys = await db.UserPasskeys.AsNoTracking().Where(p => p.UserId == user.Id).ToListAsync(cancellationToken);
        list.AddRange(passkeys.OrderBy(p => p.Data.CreatedAt).Select(p => new SignInMethodInfo(SignInMethodKinds.Passkey, PasskeyIds.Encode(p.CredentialId),
            string.IsNullOrWhiteSpace(p.Data.Name) ? "" : p.Data.Name, null, p.Data.CreatedAt, null)));
        var methods = await db.SignInMethods.AsNoTracking().Where(m => m.UserId == user.Id).ToListAsync(cancellationToken);
        foreach (var kind in new[] { SignInMethodKinds.Totp, SignInMethodKinds.Email, SignInMethodKinds.Sms })
            list.AddRange(methods.Where(m => m.Kind == kind).OrderBy(m => m.CreatedAt).Select(m => new SignInMethodInfo(m.Kind, m.Id.ToString("N"), m.Name,
                m.Target is null ? null : m.Kind == SignInMethodKinds.Sms ? PhoneNumbers.Mask(m.Target) : EmailMask.Mask(m.Target), m.CreatedAt, m.LastUsedAt)));
        return list;
    }

    // ------------------------------------------------------------------ confirming the identity

    /// <summary>
    /// Confirms the identity with the current password: a token for changes of the sign-in methods, valid
    /// <see cref="ReauthenticationTokens.Lifetime"/>. Wrong passwords are limited like password changes and audited.
    /// </summary>
    public async Task<(string Token, DateTimeOffset ValidUntil)> ConfirmPasswordAsync(AccessScope scope, string? password, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        if (!throttles.CurrentPassword.Allows(user.Id, DateTimeOffset.UtcNow))
        {
            await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.reauthentication-failed", Target = user.UserName,
                Success = false, Details = "too many wrong current passwords (5 in 15 minutes)" }, cancellationToken);
            throw ValidationException.For("confirmPassword", ServiceMessages.PasswordChangeThrottled);
        }
        if (!await users.CheckPasswordAsync(user, password ?? ""))
        {
            throttles.CurrentPassword.RecordFailure(user.Id, DateTimeOffset.UtcNow);
            await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.reauthentication-failed", Target = user.UserName,
                Success = false, Details = "wrong current password" }, cancellationToken);
            throw ValidationException.For("confirmPassword", ServiceMessages.WrongCurrentPassword);
        }
        throttles.CurrentPassword.Reset(user.Id);
        return await IssueAsync(user, "current password", cancellationToken);
    }

    /// <summary>A token after a passkey confirmed the identity (the web host verified the assertion for <paramref name="user"/>).</summary>
    public Task<(string Token, DateTimeOffset ValidUntil)> ConfirmedWithPasskeyAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        IssueAsync(user, "passkey", cancellationToken);

    private async Task<(string Token, DateTimeOffset ValidUntil)> IssueAsync(ApplicationUser user, string with, CancellationToken cancellationToken)
    {
        var token = reauthentication.Issue(user.Id);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.reauthenticated", Target = user.UserName,
            Details = $"identity confirmed with the {with} for changes of the sign-in methods ({(int)ReauthenticationTokens.Lifetime.TotalMinutes} minutes)" },
            cancellationToken);
        return (token, reauthentication.Now + ReauthenticationTokens.Lifetime);
    }

    /// <summary>Until when <paramref name="proof"/> allows changes (null: the identity must be confirmed first).</summary>
    public DateTimeOffset? ProofValidUntil(AccessScope scope, SignInProof? proof) =>
        scope.UserId is null ? null : reauthentication.ValidUntil(scope.UserId, proof);

    private void RequireProof(ApplicationUser user, SignInProof? proof)
    {
        if (!reauthentication.IsValid(user.Id, proof)) throw ValidationException.For("proof", ServiceMessages.SignInConfirmIdentity);
    }

    // ------------------------------------------------------------------ authenticator apps

    /// <summary>
    /// Starts setting up an authenticator app: the key to show (the same one until it is confirmed or expires). The key becomes a sign-in
    /// method only with its first code and a valid confirmation of identity (<see cref="AddAuthenticatorAsync"/>).
    /// </summary>
    public async Task<AuthenticatorSetup> StartAuthenticatorAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        await RequireAllowedAsync(SignInMethodKinds.Totp, cancellationToken);
        await RequireRoomAsync(user, SignInMethodKinds.Totp, cancellationToken);
        var key = pendingKeys.GetOrCreate(user.Id);
        return new AuthenticatorSetup(key, AuthenticatorApp.FormatKey(key));
    }

    /// <summary>Confirms the pending authenticator key with its first code and stores it (encrypted). Audited.</summary>
    public Task<SignInMethodInfo> AddAuthenticatorAsync(AccessScope scope, SignInProof? proof, string? name, string? code, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-add-failed", SignInMethodKinds.Totp, () => AddAuthenticatorCoreAsync(scope, proof, name, code, cancellationToken), cancellationToken);

    private async Task<SignInMethodInfo> AddAuthenticatorCoreAsync(AccessScope scope, SignInProof? proof, string? name, string? code, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        RequireProof(user, proof);
        await RequireAllowedAsync(SignInMethodKinds.Totp, cancellationToken);
        await RequireRoomAsync(user, SignInMethodKinds.Totp, cancellationToken);
        var label = NormalizeName(name);
        var key = pendingKeys.Get(user.Id) ?? throw ValidationException.For("code", ServiceMessages.SignInSetupExpired);
        if (!throttles.SecondFactor.Allows(user.Id, DateTimeOffset.UtcNow)) throw ValidationException.For("code", ServiceMessages.SignInCodeThrottled);
        if (AuthenticatorApp.Verify(key, code, 0, DateTimeOffset.UtcNow) is not { } step)
        {
            throttles.SecondFactor.RecordFailure(user.Id, DateTimeOffset.UtcNow);
            throw ValidationException.For("code", ServiceMessages.SignInCodeInvalid);
        }
        var method = new UserSignInMethod
        {
            UserId = user.Id, Kind = SignInMethodKinds.Totp, Name = label, ProtectedSecret = protector.Protect(key, SignInProtectionPurposes.AuthenticatorKey),
            LastTimeStep = step,
        };
        db.SignInMethods.Add(method);
        await db.SaveChangesAsync(cancellationToken);
        pendingKeys.Remove(user.Id);
        await AddedAsync(scope, user, method.Kind, label, null, cancellationToken);
        return (await ListAsync(user, cancellationToken)).First(m => m.Id == method.Id.ToString("N"));
    }

    // ------------------------------------------------------------------ e-mail and SMS codes

    /// <summary>Sends a code to the account's e-mail address to set up e-mail codes. Returns the masked address.</summary>
    public Task<string> StartEmailAsync(AccessScope scope, SignInProof? proof, string culture, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-add-failed", SignInMethodKinds.Email, () => StartEmailCoreAsync(scope, proof, culture, cancellationToken), cancellationToken);

    private async Task<string> StartEmailCoreAsync(AccessScope scope, SignInProof? proof, string culture, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        RequireProof(user, proof);
        await RequireAllowedAsync(SignInMethodKinds.Email, cancellationToken);
        if (!await mailer.CodesAvailableAsync(cancellationToken)) throw ValidationException.For("email", ServiceMessages.SignInEmailUnavailable);
        if (string.IsNullOrWhiteSpace(user.Email)) throw ValidationException.For("email", ServiceMessages.SignInNoEmailAddress);
        var address = user.Email.Trim();
        if (await db.SignInMethods.AnyAsync(m => m.UserId == user.Id && m.Kind == SignInMethodKinds.Email && m.Target == address, cancellationToken))
            throw ValidationException.For("email", ServiceMessages.SignInAlreadySetUp);
        await SendVerificationAsync(scope, user, SignInMethodKinds.Email, address, culture, cancellationToken);
        return EmailMask.Mask(address);
    }

    /// <summary>Sends a code by SMS to <paramref name="phoneNumber"/> to set up SMS codes. Returns the masked number.</summary>
    public Task<string> StartSmsAsync(AccessScope scope, SignInProof? proof, string? phoneNumber, string culture, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-add-failed", SignInMethodKinds.Sms, () => StartSmsCoreAsync(scope, proof, phoneNumber, culture, cancellationToken), cancellationToken);

    private async Task<string> StartSmsCoreAsync(AccessScope scope, SignInProof? proof, string? phoneNumber, string culture, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        RequireProof(user, proof);
        await RequireAllowedAsync(SignInMethodKinds.Sms, cancellationToken);
        if (!await sms.AvailableAsync(cancellationToken)) throw ValidationException.For("phone", ServiceMessages.SignInSmsUnavailable);
        var number = PhoneNumbers.Normalize(phoneNumber) ?? throw ValidationException.For("phone", ServiceMessages.SignInPhoneInvalid);
        await RequireRoomAsync(user, SignInMethodKinds.Sms, cancellationToken);
        if (await users.IsInRoleAsync(user, Roles.Administrator) && !await HasStrongFactorAsync(user.Id, cancellationToken))
            throw ValidationException.For("phone", ServiceMessages.SignInAdminSmsNotAlone);
        if (await db.SignInMethods.AnyAsync(m => m.UserId == user.Id && m.Kind == SignInMethodKinds.Sms && m.Target == number, cancellationToken))
            throw ValidationException.For("phone", ServiceMessages.SignInAlreadySetUp);
        await SendVerificationAsync(scope, user, SignInMethodKinds.Sms, number, culture, cancellationToken);
        return PhoneNumbers.Mask(number);
    }

    private async Task SendVerificationAsync(AccessScope scope, ApplicationUser user, string kind, string target, string culture, CancellationToken cancellationToken)
    {
        var key = OneTimeCodeStore.Key(VerifyPurpose, user.Id, kind);
        var issue = codes.Issue(key, target);
        ThrowIfRefused(issue, kind == SignInMethodKinds.Sms ? "phone" : "email");
        var result = kind == SignInMethodKinds.Sms
            ? await sms.SendAsync(target, SmsText.Code(issue.Code!, SignInCodePurpose.Verify), cancellationToken)
            : await mailer.SendCodeAsync(user, target, issue.Code!, SignInCodePurpose.Verify, culture, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = user.Id, Action = "user.verification-code-sent", Target = user.UserName, Success = result.Success,
            Details = $"kind={kind}; to {(kind == SignInMethodKinds.Sms ? PhoneNumbers.Mask(target) : EmailMask.Mask(target))}" +
                      (result.Success ? "" : "; sending failed: " + result.Error),
        }, cancellationToken);
        if (!result.Success)
        {
            codes.Cancel(key);
            throw ValidationException.For(kind == SignInMethodKinds.Sms ? "phone" : "email", ServiceMessages.Format(ServiceMessages.SignInCodeSendFailed, result.Error));
        }
    }

    /// <summary>
    /// Confirms the code sent by <see cref="StartEmailAsync"/> or <see cref="StartSmsAsync"/> and stores the method. The code was sent only after a
    /// confirmation of identity, so it proves both the identity and the address. Audited.
    /// </summary>
    public Task<SignInMethodInfo> AddCodeMethodAsync(AccessScope scope, string kind, string? name, string? code, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-add-failed", kind, () => AddCodeMethodCoreAsync(scope, kind, name, code, cancellationToken), cancellationToken);

    private async Task<SignInMethodInfo> AddCodeMethodCoreAsync(AccessScope scope, string kind, string? name, string? code, CancellationToken cancellationToken)
    {
        if (kind is not (SignInMethodKinds.Email or SignInMethodKinds.Sms)) throw ValidationException.For("kind", ServiceMessages.SignInMethodNotAllowed);
        var user = await RequireUserAsync(scope);
        await RequireAllowedAsync(kind, cancellationToken);
        await RequireRoomAsync(user, kind, cancellationToken);
        if (!throttles.SecondFactor.Allows(user.Id, DateTimeOffset.UtcNow)) throw ValidationException.For("code", ServiceMessages.SignInCodeThrottled);
        var key = OneTimeCodeStore.Key(VerifyPurpose, user.Id, kind);
        if (codes.PendingTarget(key) is null) throw ValidationException.For("code", ServiceMessages.SignInSetupExpired);
        if (!codes.Verify(key, code, out var target) || target is null)
        {
            throttles.SecondFactor.RecordFailure(user.Id, DateTimeOffset.UtcNow);
            throw ValidationException.For("code", ServiceMessages.SignInCodeInvalid);
        }
        if (kind == SignInMethodKinds.Sms && await users.IsInRoleAsync(user, Roles.Administrator) && !await HasStrongFactorAsync(user.Id, cancellationToken))
            throw ValidationException.For("code", ServiceMessages.SignInAdminSmsNotAlone);
        var label = NormalizeName(name);
        var method = new UserSignInMethod { UserId = user.Id, Kind = kind, Name = label, Target = target };
        db.SignInMethods.Add(method);
        await db.SaveChangesAsync(cancellationToken);
        await AddedAsync(scope, user, kind, label, kind == SignInMethodKinds.Sms ? PhoneNumbers.Mask(target) : EmailMask.Mask(target), cancellationToken);
        return (await ListAsync(user, cancellationToken)).First(m => m.Id == method.Id.ToString("N"));
    }

    // ------------------------------------------------------------------ passkeys (stored by ASP.NET Core Identity)

    /// <summary>Stores a passkey the web host verified (attestation) for <paramref name="user"/>; audited.</summary>
    public Task<SignInMethodInfo> AddPasskeyAsync(AccessScope scope, ApplicationUser user, UserPasskeyInfo passkey, string? name, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-add-failed", SignInMethodKinds.Passkey, () => AddPasskeyCoreAsync(scope, user, passkey, name, cancellationToken), cancellationToken);

    private async Task<SignInMethodInfo> AddPasskeyCoreAsync(AccessScope scope, ApplicationUser user, UserPasskeyInfo passkey, string? name, CancellationToken cancellationToken)
    {
        if (user.ExternalProvider is not null) throw ValidationException.For("user", ServiceMessages.SignInLocalOnly);
        await RequireAllowedAsync(SignInMethodKinds.Passkey, cancellationToken);
        await RequireRoomAsync(user, SignInMethodKinds.Passkey, cancellationToken);
        passkey.Name = NormalizeName(name);
        var result = await users.AddOrUpdatePasskeyAsync(user, passkey);
        if (!result.Succeeded) throw ValidationException.For("passkey", ServiceMessages.SignInPasskeyFailed);
        await AddedAsync(scope, user, SignInMethodKinds.Passkey, passkey.Name, null, cancellationToken);
        return (await ListAsync(user, cancellationToken)).First(m => m.Id == PasskeyIds.Encode(passkey.CredentialId));
    }

    // ------------------------------------------------------------------ rename, remove

    public Task RenameAsync(AccessScope scope, SignInProof? proof, string kind, string id, string? name, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-change-failed", kind, () => RenameCoreAsync(scope, proof, kind, id, name, cancellationToken), cancellationToken);

    private async Task RenameCoreAsync(AccessScope scope, SignInProof? proof, string kind, string id, string? name, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        RequireProof(user, proof);
        var label = NormalizeName(name, required: true);
        string old;
        if (kind == SignInMethodKinds.Passkey)
        {
            var credentialId = PasskeyIds.Decode(id) ?? throw new NotFoundException(ServiceMessages.SignInMethodNotFound);
            var passkey = await users.GetPasskeyAsync(user, credentialId) ?? throw new NotFoundException(ServiceMessages.SignInMethodNotFound);
            old = passkey.Name ?? "";
            passkey.Name = label;
            await users.AddOrUpdatePasskeyAsync(user, passkey);
        }
        else
        {
            var method = await FindAsync(user, kind, id, cancellationToken);
            old = method.Name;
            method.Name = label;
            await db.SaveChangesAsync(cancellationToken);
        }
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.sign-in-method-renamed", Target = user.UserName,
            Details = $"kind={kind}; " + AuditChanges.Describe(("name", old, label)) }, cancellationToken);
    }

    /// <summary>
    /// Removes a method. Refused when it is the last second factor the policy requires of the account, or the last factor besides SMS of an
    /// administrator. Devices remembered for the second step are forgotten. Audited.
    /// </summary>
    public Task RemoveAsync(AccessScope scope, SignInProof? proof, string kind, string id, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, "user.sign-in-method-change-failed", kind, () => RemoveCoreAsync(scope, proof, kind, id, cancellationToken), cancellationToken);

    private async Task RemoveCoreAsync(AccessScope scope, SignInProof? proof, string kind, string id, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        RequireProof(user, proof);
        var policy = await policies.GetAsync(cancellationToken);
        var administrator = await users.IsInRoleAsync(user, Roles.Administrator);
        var before = await SignInFactors.CountsAsync(db, user.Id, cancellationToken);
        string name;
        byte[]? credentialId = null;
        UserSignInMethod? method = null;
        if (kind == SignInMethodKinds.Passkey)
        {
            credentialId = PasskeyIds.Decode(id) ?? throw new NotFoundException(ServiceMessages.SignInMethodNotFound);
            var passkey = await users.GetPasskeyAsync(user, credentialId) ?? throw new NotFoundException(ServiceMessages.SignInMethodNotFound);
            name = passkey.Name ?? "";
        }
        else
        {
            method = await FindAsync(user, kind, id, cancellationToken);
            name = method.Name;
        }
        var after = kind switch
        {
            SignInMethodKinds.Passkey => before with { Passkeys = before.Passkeys - 1 },
            SignInMethodKinds.Totp => before with { AuthenticatorApps = before.AuthenticatorApps - 1 },
            SignInMethodKinds.Email => before with { EmailCodes = before.EmailCodes - 1 },
            _ => before with { Sms = before.Sms - 1 },
        };
        if (policy.RequiresSecondFactor(administrator) && SignInFactors.Qualifies(before, administrator, policy) && !SignInFactors.Qualifies(after, administrator, policy))
            throw ValidationException.For("method", ServiceMessages.SignInLastRequiredFactor);
        if (administrator && kind != SignInMethodKinds.Sms && after.Sms > 0 && after.AuthenticatorApps + after.Passkeys + after.EmailCodes == 0)
            throw ValidationException.For("method", ServiceMessages.SignInAdminSmsNotAlone);
        if (credentialId is not null)
            await db.UserPasskeys.Where(p => p.UserId == user.Id && p.CredentialId == credentialId).ExecuteDeleteAsync(cancellationToken);
        else
        {
            db.SignInMethods.Remove(method!);
            await db.SaveChangesAsync(cancellationToken);
        }
        user.RememberedDevicesValidFrom = DateTimeOffset.UtcNow;
        await users.UpdateAsync(user);
        gate.Invalidate(user.Id);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.sign-in-method-removed", Target = user.UserName,
            Details = $"kind={kind}; name={name}; " + AuditChanges.Describe(("methods", Describe(before), Describe(after))) + "; remembered devices forgotten" }, cancellationToken);
    }

    /// <summary>Devices remembered for the second step must use a second factor again. Audited.</summary>
    public async Task ForgetRememberedDevicesAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(scope);
        user.RememberedDevicesValidFrom = DateTimeOffset.UtcNow;
        await users.UpdateAsync(user);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.remembered-devices-forgotten", Target = user.UserName,
            Details = "every remembered device asks for the second factor again" }, cancellationToken);
    }

    // ------------------------------------------------------------------ administrators

    /// <summary>The sign-in policy (administrators).</summary>
    public async Task<SignInPolicy> GetPolicyAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        return (await policies.GetAsync(cancellationToken)).Clone();
    }

    /// <summary>Validates and stores the sign-in policy; audited as <c>sign-in.policy-updated</c> with every change as old -> new.</summary>
    public async Task<SignInPolicy> SavePolicyAsync(AccessScope scope, SignInPolicy policy, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        return await policies.SaveAsync(policy, scope.DisplayName, scope.UserId, cancellationToken);
    }

    /// <summary>Local accounts and how many of them have a second factor of an allowed kind (the policy page).</summary>
    public async Task<(int Local, int WithSecondFactor)> CoverageAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        var policy = await policies.GetAsync(cancellationToken);
        var local = await db.Users.AsNoTracking().Where(u => u.ExternalProvider == null).Select(u => u.Id).ToListAsync(cancellationToken);
        var counts = await SignInFactors.AllCountsAsync(db, cancellationToken);
        return (local.Count, local.Count(id => counts.TryGetValue(id, out var c) && SignInFactors.Qualifies(c, false, policy)));
    }

    /// <summary>The methods of every local account (Users &amp; Access).</summary>
    public async Task<IReadOnlyDictionary<string, SignInMethodCounts>> CountsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        return await SignInFactors.AllCountsAsync(db, cancellationToken);
    }

    /// <summary>The methods of a user as an administrator sees them.</summary>
    public async Task<IReadOnlyList<SignInMethodInfo>> ListForUserAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        return await ListAsync(user, cancellationToken);
    }

    /// <summary>
    /// Administrator: removes every second factor and passkey of a local account, ends its sessions and remembered devices; the user saves new
    /// recovery codes at the next sign-in (the rule for credentials reset by an administrator) and sets up a second factor again if one is
    /// required. Audited as <c>user.sign-in-methods-reset</c> with the methods before and after.
    /// </summary>
    public async Task ResetForUserAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        await ResetCoreAsync(user, scope.DisplayName, scope.UserId, "by an administrator", cancellationToken);
    }

    /// <summary>The reset of <see cref="ResetForUserAsync"/> (also <c>contextindex reset-sign-in-methods</c>).</summary>
    public async Task ResetCoreAsync(ApplicationUser user, string actor, string? actorId, string reason, CancellationToken cancellationToken)
    {
        if (user.ExternalProvider is not null) throw ValidationException.For("user", ServiceMessages.SignInLocalOnly);
        var before = await SignInFactors.CountsAsync(db, user.Id, cancellationToken);
        await db.SignInMethods.Where(m => m.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        await db.UserPasskeys.Where(p => p.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        user.RememberedDevicesValidFrom = DateTimeOffset.UtcNow;
        await users.UpdateAsync(user);
        pendingKeys.Remove(user.Id);
        reauthentication.Revoke(user.Id);
        await recovery.RequireNewCodesAsync(user, cancellationToken);
        await users.UpdateSecurityStampAsync(user);
        resolver.Invalidate(user.Id);
        gate.Invalidate(user.Id);
        await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = "user.sign-in-methods-reset", Target = user.UserName,
            Details = $"{reason}; " + AuditChanges.Describe(("methods", Describe(before), "none")) + "; sessions and remembered devices ended; new recovery codes at the next sign-in" },
            cancellationToken);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Runs a change; a refusal (validation, unknown method) is audited as <paramref name="action"/> with its reason, then rethrown.</summary>
    private async Task<T> RefusalsAsync<T>(AccessScope scope, string action, string kind, Func<Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await work();
        }
        catch (Exception ex) when (ex is ValidationException or NotFoundException)
        {
            var reason = ex is ValidationException validation ? string.Join(" ", validation.Errors.SelectMany(e => e.Value).Distinct()) : ex.Message;
            await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = scope.DisplayName, Success = false,
                Details = $"kind={kind}; {reason}" }, cancellationToken);
            throw;
        }
    }

    private Task RefusalsAsync(AccessScope scope, string action, string kind, Func<Task> work, CancellationToken cancellationToken) =>
        RefusalsAsync(scope, action, kind, async () => { await work(); return true; }, cancellationToken);

    internal static string Describe(SignInMethodCounts counts) => counts.Total == 0 ? "none"
        : string.Join(", ", new[] { ("passkeys", counts.Passkeys), ("authenticator apps", counts.AuthenticatorApps), ("e-mail", counts.EmailCodes), ("sms", counts.Sms) }
            .Where(c => c.Item2 > 0).Select(c => $"{c.Item1} {c.Item2}"));

    private async Task AddedAsync(AccessScope scope, ApplicationUser user, string kind, string name, string? target, CancellationToken cancellationToken)
    {
        gate.Invalidate(user.Id);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.sign-in-method-added", Target = user.UserName,
            Details = $"kind={kind}; name={name}" + (target is null ? "" : "; to " + target) + $"" }, cancellationToken);
    }

    private async Task<UserSignInMethod> FindAsync(ApplicationUser user, string kind, string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(id, "N", out var guid)) throw new NotFoundException(ServiceMessages.SignInMethodNotFound);
        return await db.SignInMethods.FirstOrDefaultAsync(m => m.Id == guid && m.UserId == user.Id && m.Kind == kind, cancellationToken)
               ?? throw new NotFoundException(ServiceMessages.SignInMethodNotFound);
    }

    private async Task<bool> HasStrongFactorAsync(string userId, CancellationToken cancellationToken)
    {
        var counts = await SignInFactors.CountsAsync(db, userId, cancellationToken);
        return counts.AuthenticatorApps + counts.Passkeys + counts.EmailCodes > 0;
    }

    private async Task RequireAllowedAsync(string kind, CancellationToken cancellationToken)
    {
        if (!(await policies.GetAsync(cancellationToken)).Allows(kind)) throw ValidationException.For("kind", ServiceMessages.SignInMethodNotAllowed);
    }

    private async Task RequireRoomAsync(ApplicationUser user, string kind, CancellationToken cancellationToken)
    {
        var count = kind == SignInMethodKinds.Passkey
            ? await db.UserPasskeys.CountAsync(p => p.UserId == user.Id, cancellationToken)
            : await db.SignInMethods.CountAsync(m => m.UserId == user.Id && m.Kind == kind, cancellationToken);
        if (count >= MaxPerKind) throw ValidationException.For("kind", ServiceMessages.Format(ServiceMessages.SignInTooMany, MaxPerKind));
    }

    private static void ThrowIfRefused(CodeIssue issue, string field)
    {
        if (issue.Outcome == CodeIssueOutcome.TooSoon)
            throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.SignInCodeTooSoon, Math.Max(1, (int)Math.Ceiling(issue.RetryAfter.TotalSeconds))));
        if (issue.Outcome == CodeIssueOutcome.TooMany)
            throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.SignInCodeTooMany, Math.Max(1, (int)Math.Ceiling(issue.RetryAfter.TotalMinutes))));
    }

    /// <summary>The name, trimmed and checked; an empty name is allowed when adding (the UI shows the translated name of the kind).</summary>
    private static string NormalizeName(string? name, bool required = false)
    {
        var value = (name ?? "").Trim();
        if (value.Length == 0 && !required) return "";
        if (value.Length is 0 or > MaxNameLength || value.Any(char.IsControl)) throw ValidationException.For("name", ServiceMessages.SignInNameInvalid);
        return value;
    }

    private async Task<ApplicationUser> RequireUserAsync(AccessScope scope, bool allowExternal = false)
    {
        if (scope.UserId is null || scope.ApiKeyId is not null) throw new AccessDeniedException(ServiceMessages.PasswordChangeSignIn);
        var user = await users.FindByIdAsync(scope.UserId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (!allowExternal && user.ExternalProvider is not null) throw ValidationException.For("user", ServiceMessages.SignInLocalOnly);
        return user;
    }
}

/// <summary>Credential ids of passkeys in URLs and forms: base64url without padding.</summary>
public static class PasskeyIds
{
    public static string Encode(byte[] id) => ReauthenticationTokens.Base64UrlEncode(id);

    public static byte[]? Decode(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 1400) return null;
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>The text of SMS codes (short, the same in every language: digits and the product name).</summary>
public static class SmsText
{
    public static string Code(string code, SignInCodePurpose purpose) => purpose == SignInCodePurpose.Verify
        ? $"ContextIndex: {code} confirms this phone number for sign-in codes. Valid 10 minutes."
        : $"ContextIndex: {code} is your sign-in code. Valid 10 minutes. Never share it.";
}

/// <summary>Counting and checking the second factors of accounts.</summary>
public static class SignInFactors
{
    public static async Task<SignInMethodCounts> CountsAsync(IIdentityDb db, string userId, CancellationToken cancellationToken)
    {
        var kinds = await db.SignInMethods.AsNoTracking().Where(m => m.UserId == userId).Select(m => m.Kind).ToListAsync(cancellationToken);
        var passkeys = await db.UserPasskeys.AsNoTracking().CountAsync(p => p.UserId == userId, cancellationToken);
        return new SignInMethodCounts(kinds.Count(k => k == SignInMethodKinds.Totp), passkeys, kinds.Count(k => k == SignInMethodKinds.Email),
            kinds.Count(k => k == SignInMethodKinds.Sms));
    }

    public static async Task<IReadOnlyDictionary<string, SignInMethodCounts>> AllCountsAsync(IIdentityDb db, CancellationToken cancellationToken)
    {
        var methods = await db.SignInMethods.AsNoTracking().GroupBy(m => new { m.UserId, m.Kind }).Select(g => new { g.Key.UserId, g.Key.Kind, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var passkeys = await db.UserPasskeys.AsNoTracking().GroupBy(p => p.UserId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        var ids = methods.Select(m => m.UserId).Concat(passkeys.Select(p => p.UserId)).Distinct(StringComparer.Ordinal);
        return ids.ToDictionary(id => id, id => new SignInMethodCounts(
            methods.Where(m => m.UserId == id && m.Kind == SignInMethodKinds.Totp).Sum(m => m.Count),
            passkeys.Where(p => p.UserId == id).Sum(p => p.Count),
            methods.Where(m => m.UserId == id && m.Kind == SignInMethodKinds.Email).Sum(m => m.Count),
            methods.Where(m => m.UserId == id && m.Kind == SignInMethodKinds.Sms).Sum(m => m.Count)), StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether the counts satisfy a second-factor requirement: a method of an allowed kind; for administrators SMS does not count (it is never
    /// their only factor).
    /// </summary>
    public static bool Qualifies(SignInMethodCounts counts, bool administrator, SignInPolicy policy) =>
        (policy.AllowAuthenticatorApp && counts.AuthenticatorApps > 0) || (policy.AllowPasskeys && counts.Passkeys > 0)
        || (policy.AllowEmailCodes && counts.EmailCodes > 0) || (!administrator && policy.AllowSms && counts.Sms > 0);

    public static async Task<bool> HasRequiredFactorAsync(IIdentityDb db, string userId, bool administrator, SignInPolicy policy, CancellationToken cancellationToken) =>
        Qualifies(await CountsAsync(db, userId, cancellationToken), administrator, policy);
}
