// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>
/// SMS codes through the provider of the sign-in policy (docs/SECURITY.md, "SMS codes"): Twilio's Programmable Messaging API or any HTTP gateway
/// (URL template, optional body template, authorization header). The secrets (Twilio auth token, gateway header value) are stored encrypted.
/// SMS is the weakest factor (SIM swapping, interception) and off by default. Requests go only to the configured provider, with a 15-second
/// timeout; errors name the HTTP status, never the secret or the message text.
/// </summary>
public sealed class SmsSender(SignInPolicyStore policies, IHttpClientFactory httpClients, ILogger<SmsSender> logger) : ISmsSender
{
    public const string HttpClientName = "ContextIndex.Sms";
    public const string TwilioBaseUrl = "https://api.twilio.com";
    private const string JsonContentType = "application/json";
    private const string FormContentType = "application/x-www-form-urlencoded";

    public async Task<bool> AvailableAsync(CancellationToken cancellationToken = default)
    {
        var policy = await policies.GetAsync(cancellationToken);
        if (policy.Sms.Provider == SmsProviders.None) return false;
        return await policies.GetSmsTestAsync(cancellationToken) is { } test && test.Proves(policy.Sms);
    }

    public async Task<SignInSendResult> SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default) =>
        await SendWithAsync((await policies.GetAsync(cancellationToken)).Sms, phoneNumber, message, cancellationToken);

    /// <summary>Sends with <paramref name="sms"/> (the saved settings, or the ones being tested).</summary>
    internal async Task<SignInSendResult> SendWithAsync(SmsProviderSettings sms, string phoneNumber, string message, CancellationToken cancellationToken)
    {
        // The request carries the number rebuilt from '+' and digits, not the text it was given.
        if (PhoneNumbers.Canonical(phoneNumber) is not { } number) return SignInSendResult.Failed("the phone number is not in international format");
        using var request = sms.Provider switch
        {
            SmsProviders.Twilio => await TwilioRequestAsync(sms, number, message, cancellationToken),
            SmsProviders.Http => await HttpRequestAsync(sms, number, message, cancellationToken),
            _ => null,
        };
        if (request is null) return SignInSendResult.Failed("no SMS provider is set up");
        try
        {
            var client = httpClients.CreateClient(HttpClientName);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var response = await client.SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode) return SignInSendResult.Ok;
            logger.LogWarning("The SMS provider {Provider} answered {Status}", sms.Provider, (int)response.StatusCode);
            return SignInSendResult.Failed($"the provider answered HTTP {(int)response.StatusCode} ({response.ReasonPhrase})");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SignInSendResult.Failed("the provider did not answer within 15 seconds");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "The SMS provider {Provider} could not be reached", sms.Provider);
            return SignInSendResult.Failed("the provider could not be reached");
        }
    }

    private async Task<HttpRequestMessage?> TwilioRequestAsync(SmsProviderSettings sms, string to, string message, CancellationToken cancellationToken)
    {
        var token = await policies.GetSecretAsync(SignInSecrets.TwilioAuthToken, cancellationToken);
        if (sms.TwilioAccountSid is null || sms.TwilioFrom is null || string.IsNullOrEmpty(token)) return null;
        var form = new Dictionary<string, string> { ["To"] = to, ["Body"] = message };
        form[sms.TwilioFrom.StartsWith("MG", StringComparison.Ordinal) ? "MessagingServiceSid" : "From"] = sms.TwilioFrom;
        var request = new HttpRequestMessage(HttpMethod.Post, $"{TwilioBaseUrl}/2010-04-01/Accounts/{Uri.EscapeDataString(sms.TwilioAccountSid)}/Messages.json")
        {
            Content = new FormUrlEncodedContent(form),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(sms.TwilioAccountSid + ":" + token)));
        return request;
    }

    private async Task<HttpRequestMessage?> HttpRequestAsync(SmsProviderSettings sms, string to, string message, CancellationToken cancellationToken)
    {
        if (sms.HttpUrl is null) return null;
        var url = sms.HttpUrl.Replace("{to}", Uri.EscapeDataString(to), StringComparison.Ordinal).Replace("{message}", Uri.EscapeDataString(message), StringComparison.Ordinal);
        var request = new HttpRequestMessage(sms.HttpMethod == "GET" ? HttpMethod.Get : HttpMethod.Post, url);
        if (request.Method == HttpMethod.Post && sms.HttpBody is { } body)
        {
            // Only the two documented body types are ever sent (never HTML); the placeholders are JSON-escaped or URL-encoded for that type.
            var json = sms.HttpContentType != FormContentType;
            string Escape(string value) => json ? JsonEncodedText.Encode(value).ToString() : Uri.EscapeDataString(value);
            request.Content = new StringContent(body.Replace("{to}", Escape(to), StringComparison.Ordinal).Replace("{message}", Escape(message), StringComparison.Ordinal),
                Encoding.UTF8, json ? JsonContentType : FormContentType);
        }
        if (sms.HttpAuthHeader is { } header && await policies.GetSecretAsync(SignInSecrets.SmsHttpAuthValue, cancellationToken) is { Length: > 0 } value)
            request.Headers.TryAddWithoutValidation(header, value);
        return request;
    }
}

/// <summary>Administration of the SMS provider: the test SMS and its record (the condition for offering SMS codes).</summary>
public sealed class SmsAdministration(SignInPolicyStore policies, ISmsSender sender, IAuditLog audit)
{
    /// <summary>Sends a test SMS with the saved settings to <paramref name="phoneNumber"/> and records the result. Audited (the number masked).</summary>
    public async Task<SignInSendResult> TestAsync(AccessScope scope, string? phoneNumber, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        var number = PhoneNumbers.Normalize(phoneNumber) ?? throw ValidationException.For("sms.testTo", ServiceMessages.SignInPhoneInvalid);
        var sms = (await policies.GetAsync(cancellationToken)).Sms;
        if (sms.Provider == SmsProviders.None) throw ValidationException.For("sms.provider", ServiceMessages.SignInSmsUnavailable);
        var result = sender is SmsSender real
            ? await real.SendWithAsync(sms, number, "ContextIndex: test message. SMS codes for sign-in work.", cancellationToken)
            : await sender.SendAsync(number, "ContextIndex: test message. SMS codes for sign-in work.", cancellationToken);
        await policies.RecordSmsTestAsync(sms, result.Success, result.Error, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "sign-in.sms-tested", Target = sms.Provider, Success = result.Success,
            Details = $"test SMS to {PhoneNumbers.Mask(number)}" + (result.Success ? "" : ": " + result.Error) + $"",
        }, cancellationToken);
        return result;
    }

    /// <summary>Stores or removes a provider secret (administrators); audited without the value.</summary>
    public async Task SetSecretAsync(AccessScope scope, string name, string? value, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        await policies.SetSecretAsync(name, value, scope.DisplayName, scope.UserId, cancellationToken);
    }
}
