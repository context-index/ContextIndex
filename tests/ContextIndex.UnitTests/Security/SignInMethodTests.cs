// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Projects;

namespace ContextIndex.UnitTests.Security;

/// <summary>The building blocks of the sign-in methods: TOTP, one-time codes, confirmations of identity, the policy and phone numbers.</summary>
public sealed class SignInMethodTests
{
    /// <summary>RFC 6238 appendix B (SHA-1), shortened to 6 digits: the secret "12345678901234567890".</summary>
    private const string RfcKey = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    private sealed class Clock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    public void Authenticator_codes_follow_rfc_6238(long unixSeconds, string expected)
    {
        var time = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        Assert.Equal(expected, AuthenticatorApp.Code(RfcKey, time));
        Assert.Equal(AuthenticatorApp.StepOf(time), AuthenticatorApp.Verify(RfcKey, expected, 0, time));
    }

    [Fact]
    public void Codes_of_one_step_before_and_after_are_accepted_and_none_further_away()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_015);
        var step = AuthenticatorApp.StepOf(now);
        foreach (var offset in new[] { -1, 0, 1 })
            Assert.Equal(step + offset, AuthenticatorApp.Verify(RfcKey, AuthenticatorApp.Code(RfcKey, now.AddSeconds(30.0 * offset)), 0, now));
        foreach (var offset in new[] { -3, -2, 2, 3 })
            Assert.Null(AuthenticatorApp.Verify(RfcKey, AuthenticatorApp.Code(RfcKey, now.AddSeconds(30.0 * offset)), 0, now));
    }

    [Fact]
    public void An_accepted_step_is_never_accepted_again()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_015);
        var code = AuthenticatorApp.Code(RfcKey, now);
        var step = AuthenticatorApp.Verify(RfcKey, code, 0, now);
        Assert.NotNull(step);
        Assert.Null(AuthenticatorApp.Verify(RfcKey, code, step.Value, now));
        // An older code of the window is refused too once a newer step was used.
        Assert.Null(AuthenticatorApp.Verify(RfcKey, AuthenticatorApp.Code(RfcKey, now.AddSeconds(-30)), step.Value, now));
    }

    [Theory]
    [InlineData("123 456", "123456")]
    [InlineData("123-456", "123456")]
    [InlineData(" 000001 ", "000001")]
    [InlineData("12345", null)]
    [InlineData("1234567", null)]
    [InlineData("12a456", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Codes_are_normalized(string? input, string? expected) => Assert.Equal(expected, AuthenticatorApp.NormalizeCode(input));

    [Fact]
    public void New_keys_have_160_bits_and_a_uri_for_the_qr_code()
    {
        var key = AuthenticatorApp.NewKey();
        Assert.Equal(32, key.Length);
        Assert.NotEqual(key, AuthenticatorApp.NewKey());
        Assert.Equal(39, AuthenticatorApp.FormatKey(key).Length);
        var uri = AuthenticatorApp.Uri("ContextIndex (ci.example.com)", "mira", key);
        Assert.StartsWith("otpauth://totp/ContextIndex%20%28ci.example.com%29:mira?secret=" + key, uri, StringComparison.Ordinal);
        Assert.Contains("&digits=6&period=30", uri, StringComparison.Ordinal);
        // A key that is not Base32 never verifies (and never throws).
        Assert.Null(AuthenticatorApp.Verify("not base32!", "123456", 0, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void One_time_codes_work_once_expire_and_allow_five_guesses()
    {
        var clock = new Clock(DateTimeOffset.Parse("2026-11-20T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var store = new OneTimeCodeStore(clock);
        var key = OneTimeCodeStore.Key("sign-in", "u1", "m1");
        var issue = store.Issue(key, "mira@example.com");
        Assert.Equal(CodeIssueOutcome.Issued, issue.Outcome);
        Assert.Matches("^[0-9]{6}$", issue.Code!);
        Assert.True(store.Verify(key, issue.Code, out var target));
        Assert.Equal("mira@example.com", target);
        Assert.False(store.Verify(key, issue.Code, out _));

        // Expired after 10 minutes.
        clock.Now += TimeSpan.FromMinutes(1);
        var second = store.Issue(key, "mira@example.com");
        clock.Now += OneTimeCodeStore.Lifetime;
        Assert.False(store.Verify(key, second.Code, out _));

        // Five wrong guesses end the code.
        clock.Now += TimeSpan.FromMinutes(1);
        var third = store.Issue(key, "mira@example.com");
        var wrong = third.Code == "000000" ? "111111" : "000000";
        for (var i = 0; i < OneTimeCodeStore.MaxAttempts; i++) Assert.False(store.Verify(key, wrong, out _));
        Assert.False(store.Verify(key, third.Code, out _));
        // Another key's code is independent.
        Assert.False(store.Verify(OneTimeCodeStore.Key("sign-in", "u2", "m1"), third.Code, out _));
    }

    [Fact]
    public void Sending_codes_is_limited_per_key()
    {
        var clock = new Clock(DateTimeOffset.Parse("2026-11-20T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var store = new OneTimeCodeStore(clock);
        var key = OneTimeCodeStore.Key("sign-in", "u1", "m1");
        Assert.Equal(CodeIssueOutcome.Issued, store.Issue(key, "t").Outcome);
        var soon = store.Issue(key, "t");
        Assert.Equal(CodeIssueOutcome.TooSoon, soon.Outcome);
        Assert.Null(soon.Code);
        Assert.InRange(soon.RetryAfter, TimeSpan.FromSeconds(29), TimeSpan.FromSeconds(30));
        for (var i = 1; i < OneTimeCodeStore.MaxSendsPerWindow; i++)
        {
            clock.Now += OneTimeCodeStore.ResendInterval;
            Assert.Equal(CodeIssueOutcome.Issued, store.Issue(key, "t").Outcome);
        }
        clock.Now += OneTimeCodeStore.ResendInterval;
        Assert.Equal(CodeIssueOutcome.TooMany, store.Issue(key, "t").Outcome);
        clock.Now += OneTimeCodeStore.SendWindow;
        Assert.Equal(CodeIssueOutcome.Issued, store.Issue(key, "t").Outcome);
    }

    [Fact]
    public void Confirmations_of_identity_are_bound_to_the_user_and_expire()
    {
        var clock = new Clock(DateTimeOffset.Parse("2026-11-20T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var tokens = new ReauthenticationTokens(clock);
        var token = tokens.Issue("u1");
        Assert.True(tokens.IsValid("u1", new SignInProof(token, null)));
        Assert.False(tokens.IsValid("u2", new SignInProof(token, null)));
        Assert.False(tokens.IsValid("u1", new SignInProof(token + "x", null)));
        Assert.False(tokens.IsValid("u1", SignInProof.None));
        // A recent sign-in counts; an old one does not, nor one in the future.
        Assert.True(tokens.IsValid("u9", new SignInProof(null, clock.Now - TimeSpan.FromMinutes(3))));
        Assert.False(tokens.IsValid("u9", new SignInProof(null, clock.Now - TimeSpan.FromMinutes(11))));
        Assert.False(tokens.IsValid("u9", new SignInProof(null, clock.Now + TimeSpan.FromMinutes(30))));
        clock.Now += ReauthenticationTokens.Lifetime;
        Assert.False(tokens.IsValid("u1", new SignInProof(token, null)));
        var again = tokens.Issue("u1");
        tokens.Revoke("u1");
        Assert.False(tokens.IsValid("u1", new SignInProof(again, null)));
    }

    [Fact]
    public void The_policy_defaults_are_safe_and_sms_is_never_alone()
    {
        var policy = new SignInPolicy();
        Assert.Equal(TwoFactorRequirement.Optional, policy.Requirement);
        Assert.True(policy.AllowAuthenticatorApp && policy.AllowPasskeys && policy.AllowEmailCodes);
        Assert.False(policy.AllowSms);
        Assert.False(policy.AllowSignInLinks);
        Assert.Equal(0, policy.RememberDeviceDays);
        policy.Validate();

        var smsOnly = new SignInPolicy { AllowAuthenticatorApp = false, AllowPasskeys = false, AllowEmailCodes = false, AllowSms = true };
        Assert.Contains("allowSms", Assert.Throws<ValidationException>(smsOnly.Validate).Errors.Keys);
        var nothing = new SignInPolicy { Requirement = TwoFactorRequirement.Everyone, AllowAuthenticatorApp = false, AllowPasskeys = false, AllowEmailCodes = false };
        Assert.Contains("requirement", Assert.Throws<ValidationException>(nothing.Validate).Errors.Keys);
        Assert.Contains("rememberDeviceDays", Assert.Throws<ValidationException>(new SignInPolicy { RememberDeviceDays = 91 }.Validate).Errors.Keys);

        Assert.False(policy.RequiresSecondFactor(administrator: true));
        Assert.True(new SignInPolicy { Requirement = TwoFactorRequirement.Administrators }.RequiresSecondFactor(administrator: true));
        Assert.False(new SignInPolicy { Requirement = TwoFactorRequirement.Administrators }.RequiresSecondFactor(administrator: false));
        Assert.True(new SignInPolicy { Requirement = TwoFactorRequirement.Everyone }.RequiresSecondFactor(administrator: false));
    }

    [Fact]
    public void Sms_does_not_satisfy_the_requirement_of_administrators()
    {
        var policy = new SignInPolicy { AllowSms = true };
        var smsOnly = new SignInMethodCounts(0, 0, 0, 1);
        Assert.True(SignInFactors.Qualifies(smsOnly, administrator: false, policy));
        Assert.False(SignInFactors.Qualifies(smsOnly, administrator: true, policy));
        Assert.True(SignInFactors.Qualifies(new SignInMethodCounts(1, 0, 0, 1), administrator: true, policy));
        // A disallowed kind does not count.
        Assert.False(SignInFactors.Qualifies(new SignInMethodCounts(1, 0, 0, 0), administrator: false, new SignInPolicy { AllowAuthenticatorApp = false }));
    }

    [Fact]
    public void Policy_changes_are_described_old_to_new()
    {
        var before = new SignInPolicy();
        var after = new SignInPolicy { Requirement = TwoFactorRequirement.Administrators, AllowSms = true, RememberDeviceDays = 30 };
        Assert.Equal("requirement: optional → administrators; allowSms: false → true; rememberDeviceDays: 0 → 30", SignInPolicy.Changes(before, after));
        Assert.Null(SignInPolicy.Changes(before, new SignInPolicy()));
    }

    [Theory]
    [InlineData("+41 79 123 45 67", "+41791234567")]
    [InlineData("0041 (79) 123-45-67", "+41791234567")]
    [InlineData("+1 415 555 0100", "+14155550100")]
    [InlineData("079 123 45 67", null)]
    [InlineData("+0 123 456 789", null)]
    [InlineData("+41 79 123 45 67 89 01 23", null)]
    [InlineData("+41abc", null)]
    public void Phone_numbers_are_e164(string input, string? expected) => Assert.Equal(expected, PhoneNumbers.Normalize(input));

    [Theory]
    [InlineData("+41791234567", "+41791234567")]
    [InlineData("+14155550100", "+14155550100")]
    [InlineData(null, null)]
    [InlineData("41791234567", null)]
    [InlineData("+4179123456<", null)]
    [InlineData("+41\u0667\u0669123456", null)]
    [InlineData("+41\uFF17\uFF19123456", null)]
    [InlineData("+41791234567\"", null)]
    public void Sms_numbers_are_rebuilt_from_plus_and_ascii_digits(string? input, string? expected)
    {
        var rebuilt = PhoneNumbers.Canonical(input);
        Assert.Equal(expected, rebuilt);
        if (rebuilt is not null) Assert.False(ReferenceEquals(input, rebuilt));
    }

    [Fact]
    public void Targets_are_masked()
    {
        Assert.Equal("+41 ••••••• 67", PhoneNumbers.Mask("+41791234567"));
        Assert.Equal("m•••@example.com", EmailMask.Mask("mira@example.com"));
        Assert.Equal("a•@example.com", EmailMask.Mask("a@example.com"));
    }

    [Fact]
    public void Passkey_ids_round_trip_as_base64url()
    {
        var id = Enumerable.Range(0, 64).Select(i => (byte)(i * 7)).ToArray();
        var text = PasskeyIds.Encode(id);
        Assert.DoesNotContain('+', text);
        Assert.DoesNotContain('/', text);
        Assert.DoesNotContain('=', text);
        Assert.Equal(id, PasskeyIds.Decode(text));
        Assert.Null(PasskeyIds.Decode("not*base64"));
    }
}
