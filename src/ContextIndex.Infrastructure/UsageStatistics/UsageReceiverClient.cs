// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>Outcome of a request to the receiver.</summary>
public enum UsageSendOutcome
{
    /// <summary>Stored (or already stored: the same batch id was accepted before).</summary>
    Accepted,
    /// <summary>The installation is unknown or the signature was refused: register again.</summary>
    Unauthorized,
    /// <summary>The receiver refused the report for good (schema, chain, plausibility): it is not sent again.</summary>
    Rejected,
    /// <summary>The batch id belongs to another installation: the buckets get a new batch id.</summary>
    Conflict,
    /// <summary>Network error, timeout, rate limit (429) or server error: retried later with back-off.</summary>
    Transient,
}

public sealed record UsageSendResult(UsageSendOutcome Outcome, int StatusCode, string? Code, bool Duplicate = false);

/// <summary>
/// HTTP client of the receiver: <c>GET {endpoint}/v1/pow-challenge</c>, <c>POST {endpoint}/v1/register</c> and
/// <c>POST {endpoint}/v1/report</c>. HTTPS to public addresses only (the update check's guarded handler), no redirects, no cookies, a fixed user agent,
/// nothing but the registration and the report itself.
/// </summary>
public sealed class UsageReceiverClient(IHttpClientFactory clients, TimeProvider time)
{
    public const string HttpClientName = "usage-statistics";
    public const string UserAgent = "ContextIndex-UsageStatistics/1";

    /// <summary>
    /// Registers with a solved <see cref="ProofOfWork"/> when the receiver asks for one. A plain refusal (4xx, but not 429: the network's
    /// registrations of the day are used up) is tried once more with a fresh challenge; every other failure waits for the next send.
    /// </summary>
    public async Task<(string InstallationId, string Secret)?> RegisterAsync(Uri endpoint, string productVersion, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var (known, proof) = await SolveChallengeAsync(endpoint, cancellationToken);
            if (!known) return null;
            var (registration, tryAgain) = await RegisterOnceAsync(endpoint, productVersion, proof, cancellationToken);
            if (registration is not null || !tryAgain) return registration;
        }
        return null;
    }

    /// <summary>The <c>pow</c> value of a registration.</summary>
    private sealed record RegistrationProof(string Challenge, long Counter);

    /// <summary>
    /// Gets a challenge and solves it. No proof is needed when the receiver asks for 0 bits or does not know the endpoint (404: a receiver
    /// from before the proof of work). <c>Known</c> is false for every other answer and when the work took too long: no registration now.
    /// </summary>
    private async Task<(bool Known, RegistrationProof? Proof)> SolveChallengeAsync(Uri endpoint, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "v1/pow-challenge"));
        request.Headers.UserAgent.ParseAdd(UserAgent);
        using var response = await clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return (true, null);
        if (!response.IsSuccessStatusCode) return (false, null);
        JsonElement body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        }
        catch (JsonException)
        {
            return (false, null);
        }
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("bits", out var bitsValue) || bitsValue.ValueKind != JsonValueKind.Number
            || !bitsValue.TryGetInt32(out var bits) || bits is < 0 or > ProofOfWork.MaxBits)
            return (false, null);
        if (bits == 0) return (true, null);
        if (!body.TryGetProperty("challenge", out var challengeValue) || challengeValue.ValueKind != JsonValueKind.String
            || challengeValue.GetString() is not { } challenge || !ProofOfWork.IsChallenge(challenge))
            return (false, null);
        return await ProofOfWork.SolveAsync(challenge, bits, cancellationToken) is { } counter
            ? (true, new RegistrationProof(challenge, counter))
            : (false, null);
    }

    private async Task<((string InstallationId, string Secret)? Registration, bool TryAgain)> RegisterOnceAsync(Uri endpoint, string productVersion,
        RegistrationProof? pow, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "v1/register"))
        {
            // The schema is unchanged since schema 1 (receivers that know only schema 1 refuse any other value here); they ignore "pow".
            Content = pow is null
                ? JsonContent.Create(new { schema = UsageReport.BasicSchema, productVersion })
                : JsonContent.Create(new { schema = UsageReport.BasicSchema, productVersion, pow }),
        };
        request.Headers.UserAgent.ParseAdd(UserAgent);
        using var response = await clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return (null, (int)response.StatusCode is >= 400 and < 500 && response.StatusCode != HttpStatusCode.TooManyRequests);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("installationId", out var id) || !body.TryGetProperty("secret", out var secret)
            || id.GetString() is not { Length: > 0 and <= 64 } installationId || secret.GetString() is not { Length: >= 16 and <= 256 } value)
            return (null, false);
        return ((installationId, value), false);
    }

    public async Task<UsageSendResult> SendAsync(Uri endpoint, string installationId, string secret, byte[] body, CancellationToken cancellationToken)
    {
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "v1/report")) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        request.Headers.UserAgent.ParseAdd(UserAgent);
        request.Headers.Add(UsageReportSigner.InstallationHeader, installationId);
        request.Headers.Add(UsageReportSigner.TimestampHeader, timestamp);
        request.Headers.Add(UsageReportSigner.SignatureHeader, UsageReportSigner.Sign(secret, timestamp, body));
        HttpResponseMessage response;
        try
        {
            response = await clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new UsageSendResult(UsageSendOutcome.Transient, 0, "network");
        }
        using (response)
        {
            var status = (int)response.StatusCode;
            string? code = null;
            var duplicate = false;
            try
            {
                var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
                if (json.ValueKind == JsonValueKind.Object)
                {
                    if (json.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String) code = error.GetString();
                    if (json.TryGetProperty("duplicate", out var dup) && dup.ValueKind == JsonValueKind.True) duplicate = true;
                }
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or HttpRequestException)
            {
            }
            code = code is null ? null : UsageMetrics.Value(code);
            return response.StatusCode switch
            {
                HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Accepted => new UsageSendResult(UsageSendOutcome.Accepted, status, null, duplicate),
                HttpStatusCode.Unauthorized => new UsageSendResult(UsageSendOutcome.Unauthorized, status, code ?? "unauthorized"),
                HttpStatusCode.Conflict => new UsageSendResult(UsageSendOutcome.Conflict, status, code ?? "conflict"),
                HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.UnprocessableEntity =>
                    new UsageSendResult(UsageSendOutcome.Rejected, status, code ?? "rejected"),
                _ => new UsageSendResult(UsageSendOutcome.Transient, status, code ?? "http-" + status.ToString(CultureInfo.InvariantCulture)),
            };
        }
    }
}
