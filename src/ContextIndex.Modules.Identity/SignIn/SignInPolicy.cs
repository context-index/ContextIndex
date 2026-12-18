// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>Kinds of sign-in methods (audit details, the stored <see cref="UserSignInMethod.Kind"/>, URLs and form values).</summary>
public static class SignInMethodKinds
{
    public const string Totp = "totp";
    public const string Passkey = "passkey";
    public const string Email = "email";
    public const string Sms = "sms";
    /// <summary>Not a method of its own: a recovery code accepted in the second step.</summary>
    public const string RecoveryCode = "recovery-code";

    /// <summary>Second factors, strongest first (the order of the second step and the profile).</summary>
    public static readonly IReadOnlyList<string> SecondFactors = [Passkey, Totp, Email, Sms];

    public static bool IsSecondFactor(string? kind) => kind is Passkey or Totp or Email or Sms;
}

/// <summary>Who has to use a second factor.</summary>
public enum TwoFactorRequirement
{
    /// <summary>Users decide; a second factor they set up is always asked.</summary>
    Optional = 0,
    /// <summary>Administrators must set up a second factor (other than SMS); other users decide.</summary>
    Administrators = 1,
    /// <summary>Every local account must set up a second factor.</summary>
    Everyone = 2,
}

/// <summary>SMS providers (docs/SECURITY.md, "SMS codes").</summary>
public static class SmsProviders
{
    public const string None = "none";
    /// <summary>Twilio's Programmable Messaging HTTP API (account SID, auth token, sender).</summary>
    public const string Twilio = "twilio";
    /// <summary>Any HTTP gateway: a URL template with <c>{to}</c> and <c>{message}</c>, an optional body template and an authorization header.</summary>
    public const string Http = "http";

    public static bool IsValid(string? value) => value is None or Twilio or Http;
}

/// <summary>The SMS provider (secrets are stored separately, encrypted: <see cref="SignInSecrets"/>).</summary>
public sealed class SmsProviderSettings
{
    public string Provider { get; set; } = SmsProviders.None;
    public string? TwilioAccountSid { get; set; }
    /// <summary>Sender: a Twilio phone number (E.164) or a messaging service SID (MG…).</summary>
    public string? TwilioFrom { get; set; }
    /// <summary>Gateway URL; <c>{to}</c> and <c>{message}</c> are replaced URL-encoded.</summary>
    public string? HttpUrl { get; set; }
    /// <summary>POST (default) or GET.</summary>
    public string HttpMethod { get; set; } = "POST";
    /// <summary>Request body of a POST; <c>{to}</c> and <c>{message}</c> are replaced JSON-escaped (JSON) or URL-encoded (form). Empty: no body.</summary>
    public string? HttpBody { get; set; }
    /// <summary><c>application/json</c> (default) or <c>application/x-www-form-urlencoded</c>.</summary>
    public string HttpContentType { get; set; } = "application/json";
    /// <summary>Name of the authorization header (e.g. <c>Authorization</c>); its value is the secret <see cref="SignInSecrets.SmsHttpAuthValue"/>.</summary>
    public string? HttpAuthHeader { get; set; }
}

/// <summary>Names of the protected sign-in secrets.</summary>
public static class SignInSecrets
{
    public const string TwilioAuthToken = "sms-twilio-auth-token";
    public const string SmsHttpAuthValue = "sms-http-auth-value";

    public static bool IsKnown(string name) => name is TwilioAuthToken or SmsHttpAuthValue;
}

/// <summary>
/// The administrator's sign-in policy (ci_settings key <c>sign-in</c>): who needs a second factor, which methods are allowed, whether
/// devices may be remembered, and the SMS provider. Defaults: second factors optional; authenticator apps, passkeys and e-mail codes allowed;
/// SMS and sign-in links off; devices are not remembered.
/// </summary>
public sealed class SignInPolicy
{
    public const int MaxRememberDeviceDays = 90;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TwoFactorRequirement Requirement { get; set; } = TwoFactorRequirement.Optional;
    public bool AllowAuthenticatorApp { get; set; } = true;
    public bool AllowPasskeys { get; set; } = true;
    public bool AllowEmailCodes { get; set; } = true;
    /// <summary>The weakest factor (SIM swapping, interception): off by default, never the only second factor of an administrator.</summary>
    public bool AllowSms { get; set; }
    /// <summary>Passwordless sign-in with a link by e-mail (off by default; needs working e-mail and a public address).</summary>
    public bool AllowSignInLinks { get; set; }
    /// <summary>"Remember this device" in the second step for this many days (0: off).</summary>
    public int RememberDeviceDays { get; set; }
    public SmsProviderSettings Sms { get; set; } = new();

    /// <summary>Whether a second factor of this kind may be set up and used.</summary>
    public bool Allows(string kind) => kind switch
    {
        SignInMethodKinds.Totp => AllowAuthenticatorApp,
        SignInMethodKinds.Passkey => AllowPasskeys,
        SignInMethodKinds.Email => AllowEmailCodes,
        SignInMethodKinds.Sms => AllowSms,
        _ => false,
    };

    /// <summary>Whether a local account with these roles must have a second factor.</summary>
    public bool RequiresSecondFactor(bool administrator) => Requirement switch
    {
        TwoFactorRequirement.Everyone => true,
        TwoFactorRequirement.Administrators => administrator,
        _ => false,
    };

    public SignInPolicy Clone() => JsonSerializer.Deserialize<SignInPolicy>(JsonSerializer.Serialize(this, SignInJson.Options), SignInJson.Options)!;

    /// <summary>Validates and normalizes; throws <see cref="ValidationException"/> with field keys.</summary>
    public void Validate()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Fail(string key, string message) => errors[key] = [message];
        if (!Enum.IsDefined(Requirement)) Fail("requirement", ServiceMessages.SignInRequirementInvalid);
        if (RememberDeviceDays is < 0 or > MaxRememberDeviceDays) Fail("rememberDeviceDays", ServiceMessages.Format(ServiceMessages.ChatRange, 0, MaxRememberDeviceDays));
        // SMS is never the only second factor: administrators always need a stronger one.
        if (AllowSms && !AllowAuthenticatorApp && !AllowPasskeys && !AllowEmailCodes) Fail("allowSms", ServiceMessages.SignInSmsNotAlone);
        if (Requirement != TwoFactorRequirement.Optional && !AllowAuthenticatorApp && !AllowPasskeys && !AllowEmailCodes && !AllowSms)
            Fail("requirement", ServiceMessages.SignInRequirementNeedsMethod);
        Sms ??= new SmsProviderSettings();
        Sms.Provider = string.IsNullOrWhiteSpace(Sms.Provider) ? SmsProviders.None : Sms.Provider.Trim().ToLowerInvariant();
        Sms.TwilioAccountSid = Trim(Sms.TwilioAccountSid);
        Sms.TwilioFrom = Trim(Sms.TwilioFrom);
        Sms.HttpUrl = Trim(Sms.HttpUrl);
        Sms.HttpBody = string.IsNullOrWhiteSpace(Sms.HttpBody) ? null : Sms.HttpBody;
        Sms.HttpAuthHeader = Trim(Sms.HttpAuthHeader);
        Sms.HttpMethod = string.Equals(Sms.HttpMethod?.Trim(), "GET", StringComparison.OrdinalIgnoreCase) ? "GET" : "POST";
        Sms.HttpContentType = string.Equals(Sms.HttpContentType?.Trim(), "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            ? "application/x-www-form-urlencoded" : "application/json";
        if (!SmsProviders.IsValid(Sms.Provider)) Fail("sms.provider", ServiceMessages.SmsProviderInvalid);
        if (Sms.Provider == SmsProviders.Twilio)
        {
            if (Sms.TwilioAccountSid is null || Sms.TwilioAccountSid.Length > 64 || !Sms.TwilioAccountSid.StartsWith("AC", StringComparison.Ordinal)
                || !Sms.TwilioAccountSid.All(char.IsAsciiLetterOrDigit))
                Fail("sms.twilioAccountSid", ServiceMessages.SmsTwilioAccountInvalid);
            if (Sms.TwilioFrom is null || !(PhoneNumbers.IsE164(Sms.TwilioFrom) || (Sms.TwilioFrom.StartsWith("MG", StringComparison.Ordinal) && Sms.TwilioFrom.Length <= 64
                                                                                     && Sms.TwilioFrom.All(char.IsAsciiLetterOrDigit))))
                Fail("sms.twilioFrom", ServiceMessages.SmsTwilioFromInvalid);
        }
        if (Sms.Provider == SmsProviders.Http)
        {
            if (Sms.HttpUrl is null || Sms.HttpUrl.Length > 2000 || !Uri.TryCreate(Sms.HttpUrl.Replace("{to}", "x", StringComparison.Ordinal).Replace("{message}", "x", StringComparison.Ordinal),
                    UriKind.Absolute, out var uri) || !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) || !string.IsNullOrEmpty(uri.UserInfo))
                Fail("sms.httpUrl", ServiceMessages.SmsHttpUrlInvalid);
            if (Sms.HttpBody is { Length: > 4000 }) Fail("sms.httpBody", ServiceMessages.Format(ServiceMessages.NtfTooLong, 4000));
            if (Sms.HttpAuthHeader is { } header && (header.Length > 100 || !header.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
                Fail("sms.httpAuthHeader", ServiceMessages.SmsHttpHeaderInvalid);
            if (Sms.HttpUrl?.Contains("{to}", StringComparison.Ordinal) != true && Sms.HttpBody?.Contains("{to}", StringComparison.Ordinal) != true)
                Fail("sms.httpUrl", ServiceMessages.SmsHttpNeedsPlaceholders);
            else if (Sms.HttpUrl?.Contains("{message}", StringComparison.Ordinal) != true && Sms.HttpBody?.Contains("{message}", StringComparison.Ordinal) != true)
                Fail("sms.httpUrl", ServiceMessages.SmsHttpNeedsPlaceholders);
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The changed settings as "name: old → new; …" (AuditChanges: the audit's format and masking; secrets are not part of the policy), or null.</summary>
    public static string? Changes(SignInPolicy before, SignInPolicy after) => AuditChanges.Describe(
        ("requirement", before.Requirement.ToString().ToLowerInvariant(), after.Requirement.ToString().ToLowerInvariant()),
        ("allowAuthenticatorApp", before.AllowAuthenticatorApp, after.AllowAuthenticatorApp),
        ("allowPasskeys", before.AllowPasskeys, after.AllowPasskeys),
        ("allowEmailCodes", before.AllowEmailCodes, after.AllowEmailCodes),
        ("allowSms", before.AllowSms, after.AllowSms),
        ("allowSignInLinks", before.AllowSignInLinks, after.AllowSignInLinks),
        ("rememberDeviceDays", before.RememberDeviceDays, after.RememberDeviceDays),
        ("sms.provider", before.Sms.Provider, after.Sms.Provider),
        ("sms.twilioAccountSid", before.Sms.TwilioAccountSid, after.Sms.TwilioAccountSid),
        ("sms.twilioFrom", before.Sms.TwilioFrom, after.Sms.TwilioFrom),
        ("sms.httpUrl", before.Sms.HttpUrl, after.Sms.HttpUrl),
        ("sms.httpMethod", before.Sms.HttpMethod, after.Sms.HttpMethod),
        ("sms.httpContentType", before.Sms.HttpContentType, after.Sms.HttpContentType),
        ("sms.httpBody", before.Sms.HttpBody is null ? null : $"({before.Sms.HttpBody.Length} characters)",
            after.Sms.HttpBody is null ? null : $"({after.Sms.HttpBody.Length} characters)"),
        ("sms.httpAuthHeader", before.Sms.HttpAuthHeader, after.Sms.HttpAuthHeader));
}

internal static class SignInJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

/// <summary>Phone numbers of SMS codes: E.164 (<c>+</c>, country code, 7 to 15 digits in all).</summary>
public static class PhoneNumbers
{
    public static bool IsE164(string? value) =>
        value is { Length: >= 8 and <= 16 } && value[0] == '+' && value[1] is >= '1' and <= '9' && value.Skip(1).All(char.IsAsciiDigit);

    /// <summary>The number in E.164, from input with spaces, dashes, dots or brackets ("+41 79 123 45 67"); null when it is not one.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 40) return null;
        var trimmed = input.Trim();
        if (trimmed.StartsWith("00", StringComparison.Ordinal)) trimmed = "+" + trimmed[2..];
        var chars = trimmed.Where(c => !(char.IsWhiteSpace(c) || c is '-' or '.' or '(' or ')' or '/')).ToArray();
        return Canonical(new string(chars));
    }

    /// <summary>The characters of a number after its <c>+</c>. <see cref="Canonical"/> takes each character from here, not from the input.</summary>
    private const string Digits = "0123456789";

    /// <summary>
    /// The E.164 number <paramref name="value"/> rebuilt from <c>+</c> and <see cref="Digits"/>; null when it is not one. SMS requests carry only
    /// this rebuilt number, never the text that was entered or stored.
    /// </summary>
    public static string? Canonical(string? value)
    {
        if (value is null || !IsE164(value)) return null;
        var rebuilt = new char[value.Length];
        rebuilt[0] = '+';
        for (var i = 1; i < value.Length; i++) rebuilt[i] = Digits[Digits.IndexOf(value[i], StringComparison.Ordinal)];
        return new string(rebuilt);
    }

    /// <summary>The number with all but the country prefix and the last two digits hidden ("+41 ••••••• 67").</summary>
    public static string Mask(string number) =>
        number.Length <= 6 ? number : number[..3] + " " + new string('•', number.Length - 5) + " " + number[^2..];
}

/// <summary>E-mail addresses shown to users in the second step: the local part shortened ("m•••@example.com").</summary>
public static class EmailMask
{
    public static string Mask(string address)
    {
        var at = address.LastIndexOf('@');
        if (at <= 0) return "•••";
        var local = address[..at];
        return local[0] + new string('•', Math.Clamp(local.Length - 1, 1, 6)) + address[at..];
    }
}

/// <summary>Encrypts sign-in secrets (authenticator keys, SMS provider tokens) with the installation's Data Protection key ring.</summary>
public interface ISignInSecretProtector
{
    string Protect(string value, string purpose);
    /// <summary>Null when the value cannot be decrypted (key ring changed).</summary>
    string? Unprotect(string protectedValue, string purpose);
}

/// <summary>Purposes of <see cref="ISignInSecretProtector"/> (a key of one purpose cannot decrypt another's values).</summary>
public static class SignInProtectionPurposes
{
    public const string AuthenticatorKey = "ContextIndex.SignIn.AuthenticatorKey.v1";
    public const string ProviderSecret = "ContextIndex.SignIn.ProviderSecret.v1";
}

/// <summary>The last test SMS: when, the result and the provider settings it was sent with (as a fingerprint).</summary>
public sealed record SmsTestRecord(DateTimeOffset At, bool Succeeded, string? Error, string Fingerprint)
{
    public static string FingerprintOf(SmsProviderSettings sms) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n',
            sms.Provider, sms.TwilioAccountSid ?? "", sms.TwilioFrom ?? "", sms.HttpUrl ?? "", sms.HttpMethod, sms.HttpBody ?? "", sms.HttpContentType, sms.HttpAuthHeader ?? ""))));

    public bool Proves(SmsProviderSettings sms) => Succeeded && string.Equals(Fingerprint, FingerprintOf(sms), StringComparison.Ordinal);
}

/// <summary>Reads and writes the sign-in policy (cached for 15 seconds; changes in this process apply at once) and the protected provider secrets.</summary>
public sealed class SignInPolicyStore(IServiceScopeFactory scopeFactory, ISignInSecretProtector protector)
{
    public const string Key = "sign-in";
    private const string SecretPrefix = "sign-in.secret.";
    internal const string SmsTestKey = "sign-in.sms.last-test";
    private readonly SemaphoreSlim gate = new(1, 1);
    private SignInPolicy current = new();
    private DateTimeOffset loadedAt = DateTimeOffset.MinValue;

    /// <summary>Raised after the policy was saved in this process (gates drop their cached decisions).</summary>
    public event Action? Changed;

    public async Task<SignInPolicy> GetAsync(CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(15)) return current;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(15)) return current;
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            current = Parse(row?.Value);
            loadedAt = DateTimeOffset.UtcNow;
            return current;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Validates, stores and audits the policy (<c>sign-in.policy-updated</c> with every change as old → new).</summary>
    public async Task<SignInPolicy> SaveAsync(SignInPolicy policy, string actor, string? actorId, CancellationToken cancellationToken = default)
    {
        policy = policy.Clone();
        policy.Validate();
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var previous = Parse(row?.Value);
        var json = JsonSerializer.Serialize(policy, SignInJson.Options);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        current = policy.Clone();
        loadedAt = DateTimeOffset.UtcNow;
        if (SignInPolicy.Changes(previous, policy) is { } changes)
            await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
            {
                Actor = actor, ActorId = actorId, Action = "sign-in.policy-updated", Target = Key, Details = changes,
            }, cancellationToken);
        Changed?.Invoke();
        return current;
    }

    public void Invalidate() => loadedAt = DateTimeOffset.MinValue;

    public async Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SecretPrefix + name, cancellationToken);
        return row is null || row.Value.Length == 0 ? null : protector.Unprotect(row.Value, SignInProtectionPurposes.ProviderSecret);
    }

    public async Task<bool> HasSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        return await db.Settings.AsNoTracking().AnyAsync(s => s.Key == SecretPrefix + name && s.Value != "", cancellationToken);
    }

    /// <summary>Stores (or with null/empty removes) a provider secret, encrypted; audited without the value. A new secret has not been tested.</summary>
    public async Task SetSecretAsync(string name, string? value, string actor, string? actorId, CancellationToken cancellationToken = default)
    {
        if (!SignInSecrets.IsKnown(name)) throw new ArgumentException("Unknown secret.", nameof(name));
        value = string.IsNullOrEmpty(value) ? null : value.Trim();
        if (value is { Length: > 512 }) throw ValidationException.For(name, ServiceMessages.NtfSecretTooLong);
        if (value is not null && value.Any(char.IsControl)) throw ValidationException.For(name, ServiceMessages.SmsSecretInvalid);
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SecretPrefix + name, cancellationToken);
        if (value is null)
        {
            if (row is null) return;
            db.Settings.Remove(row);
        }
        else if (row is null) db.Settings.Add(new SettingEntry { Key = SecretPrefix + name, Value = protector.Protect(value, SignInProtectionPurposes.ProviderSecret), UpdatedBy = actor });
        else
        {
            row.Value = protector.Protect(value, SignInProtectionPurposes.ProviderSecret);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        await RecordSmsTestAsync(null, false, null, cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = actor, ActorId = actorId, Action = value is null ? "sign-in.secret-removed" : "sign-in.secret-stored", Target = name,
            Details = (value is null ? "removed" : "stored (encrypted; the value is not logged)"),
        }, cancellationToken);
    }

    /// <summary>The last test SMS (null: never tested, or a provider secret changed since).</summary>
    public async Task<SmsTestRecord?> GetSmsTestAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SmsTestKey, cancellationToken);
        if (row is null || string.IsNullOrWhiteSpace(row.Value)) return null;
        try
        {
            return JsonSerializer.Deserialize<SmsTestRecord>(row.Value, SignInJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Records the result of a test SMS sent with <paramref name="sms"/> (or with null forgets it).</summary>
    public async Task RecordSmsTestAsync(SmsProviderSettings? sms, bool succeeded, string? error, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SmsTestKey, cancellationToken);
        if (sms is null)
        {
            if (row is null) return;
            db.Settings.Remove(row);
        }
        else
        {
            var value = JsonSerializer.Serialize(new SmsTestRecord(DateTimeOffset.UtcNow, succeeded, error is { Length: > 500 } ? error[..500] : error,
                SmsTestRecord.FingerprintOf(sms)), SignInJson.Options);
            if (row is null) db.Settings.Add(new SettingEntry { Key = SmsTestKey, Value = value, UpdatedBy = "sign-in" });
            else
            {
                row.Value = value;
                row.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static SignInPolicy Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new SignInPolicy();
        try
        {
            var policy = JsonSerializer.Deserialize<SignInPolicy>(json, SignInJson.Options) ?? new SignInPolicy();
            policy.Sms ??= new SmsProviderSettings();
            return policy;
        }
        catch (JsonException)
        {
            return new SignInPolicy();
        }
    }
}
