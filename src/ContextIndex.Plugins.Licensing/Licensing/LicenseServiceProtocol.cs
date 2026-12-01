// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Plugins.Licensing;

/// <summary>
/// The contract between a ContextIndex installation and a publisher's license service (<see cref="LicensePayload.ServiceUrl"/>), version 1.
/// The full specification, with the publisher's obligations, is docs/LICENSE-SERVICE.md.
/// <list type="bullet">
/// <item><c>POST {serviceUrl}/v1/activations</c>: body = the signed activation request (<c>.ciseatreq</c>, <see cref="SeatFiles.CreateRequest"/>),
/// content type <see cref="RequestContentType"/>; <c>200</c> = <see cref="SeatActivationResponse"/> with the seat certificate.</item>
/// <item><c>POST {serviceUrl}/v1/deactivations</c>: body = the signed deactivation receipt (<c>.ciseatrcpt</c>), content type
/// <see cref="ReceiptContentType"/>; <c>200</c> = <see cref="SeatDeactivationResponse"/>.</item>
/// <item>Every refusal is <c>application/problem+json</c> (RFC 9457) with a <see cref="LicenseServiceProblem.Code"/> of <see cref="LicenseServiceErrors"/>.</item>
/// <item>Headers: <see cref="ProtocolHeader"/> (the protocol version), <see cref="IdempotencyHeader"/> (the request or receipt id: a retried
/// request must return the first answer), <c>User-Agent: ContextIndex/&lt;version&gt;</c>. HTTPS only; redirects are not followed.</item>
/// </list>
/// </summary>
public static class LicenseServiceProtocol
{
    public const string Version = "1";
    public const string ActivationsPath = "v1/activations";
    public const string DeactivationsPath = "v1/deactivations";
    public const string RequestContentType = "application/vnd.contextindex.seat-request+json";
    public const string ReceiptContentType = "application/vnd.contextindex.seat-receipt+json";
    public const string ProblemContentType = "application/problem+json";
    public const string ProtocolHeader = "ContextIndex-License-Protocol";
    public const string IdempotencyHeader = "Idempotency-Key";
    /// <summary>Largest answer the client reads (a seat certificate is at most 16 KB, Base64 in JSON).</summary>
    public const int MaxResponseBytes = 64 * 1024;

    /// <summary>The address of an endpoint below the service URL.</summary>
    public static Uri Endpoint(string serviceUrl, string path) => new(serviceUrl.TrimEnd('/') + "/" + path);

    public static SeatActivationResponse? ReadActivation(byte[] json) => Read(json, LicenseServiceJson.Default.SeatActivationResponse);
    public static SeatDeactivationResponse? ReadDeactivation(byte[] json) => Read(json, LicenseServiceJson.Default.SeatDeactivationResponse);
    public static LicenseServiceProblem? ReadProblem(byte[] json) => Read(json, LicenseServiceJson.Default.LicenseServiceProblem);

    public static byte[] Write(SeatActivationResponse response) => JsonSerializer.SerializeToUtf8Bytes(response, LicenseServiceJson.Default.SeatActivationResponse);
    public static byte[] Write(SeatDeactivationResponse response) => JsonSerializer.SerializeToUtf8Bytes(response, LicenseServiceJson.Default.SeatDeactivationResponse);
    public static byte[] Write(LicenseServiceProblem problem) => JsonSerializer.SerializeToUtf8Bytes(problem, LicenseServiceJson.Default.LicenseServiceProblem);

    private static T? Read<T>(byte[] json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try { return JsonSerializer.Deserialize(json, type); }
        catch (JsonException) { return null; }
    }
}

/// <summary>The answer to an activation request.</summary>
public sealed record SeatActivationResponse
{
    /// <summary><c>activated</c> (a new seat certificate) or <c>already-active</c> (the same request id was answered before: the same certificate).</summary>
    public string Status { get; init; } = "activated";
    /// <summary>Base64 of the seat certificate (<c>.ciseat</c>), signed with the publisher key. It must echo the request's request id, installation,
    /// subscription, e-mail and hardware binding.</summary>
    public string Certificate { get; init; } = "";
    /// <summary>Hardware transfers left in the current period of the subscription (informational).</summary>
    public int? TransfersRemaining { get; init; }
    /// <summary>When the current transfer period ends (informational).</summary>
    public DateTimeOffset? TransferPeriodEndsAt { get; init; }
    /// <summary>A short text for the administrator (at most 500 characters, shown as is).</summary>
    public string? Message { get; init; }
}

/// <summary>The answer to a deactivation receipt.</summary>
public sealed record SeatDeactivationResponse
{
    /// <summary><c>released</c> or <c>already-released</c>.</summary>
    public string Status { get; init; } = "released";
    public string? Message { get; init; }
}

/// <summary>A refusal of the license service (RFC 9457 problem details with a machine-readable <see cref="Code"/>).</summary>
public sealed record LicenseServiceProblem
{
    public string? Type { get; init; }
    public string? Title { get; init; }
    public int Status { get; init; }
    public string? Detail { get; init; }
    /// <summary>One of <see cref="LicenseServiceErrors"/>.</summary>
    public string Code { get; init; } = "";
    /// <summary><c>rate-limited</c>, <c>service-unavailable</c>: seconds before the client may try again (also the <c>Retry-After</c> header).</summary>
    public int? RetryAfterSeconds { get; init; }
    /// <summary><c>transfer-limit-reached</c>: when the next hardware transfer is possible.</summary>
    public DateTimeOffset? NextTransferAt { get; init; }
    /// <summary><c>transfer-limit-reached</c>: the transfers allowed per period and the period in days (informational).</summary>
    public int? TransfersPerPeriod { get; init; }
    public int? TransferPeriodDays { get; init; }
}

/// <summary>The error codes of the license service (<see cref="LicenseServiceProblem.Code"/>) and their HTTP status.</summary>
public static class LicenseServiceErrors
{
    /// <summary>400: the body is not a readable, valid request or receipt.</summary>
    public const string RequestInvalid = "request-invalid";
    /// <summary>400: the installation signature does not verify, or a hash-only request where the publisher requires a signature.</summary>
    public const string SignatureInvalid = "signature-invalid";
    /// <summary>404: the service does not know the license or subscription.</summary>
    public const string LicenseUnknown = "license-unknown";
    /// <summary>403: the publisher revoked the license (refund, abuse).</summary>
    public const string LicenseRevoked = "license-revoked";
    /// <summary>403: the license term (with its grace period) has ended.</summary>
    public const string LicenseExpired = "license-expired";
    /// <summary>403: the e-mail of the request is not allowed for the license (for example not a seat e-mail the customer named).</summary>
    public const string EmailNotAllowed = "email-not-allowed";
    /// <summary>409: every seat of the subscription is in use (on other installations or machines).</summary>
    public const string SeatUnavailable = "seat-unavailable";
    /// <summary>409: the requested reserved seat is reserved for another e-mail, or already activated elsewhere.</summary>
    public const string SeatReserved = "seat-reserved";
    /// <summary>409: the installation seat is already active on as many servers as the publisher allows.</summary>
    public const string ServerLimitReached = "server-limit-reached";
    /// <summary>409: the seat was moved to other hardware as often as allowed in the current period (<see cref="LicenseServiceProblem.NextTransferAt"/>).</summary>
    public const string TransferLimitReached = "transfer-limit-reached";
    /// <summary>409: a hardware transfer names no seat this installation holds.</summary>
    public const string TransferNotFound = "transfer-not-found";
    /// <summary>400: the attached or posted deactivation receipt is not valid (signature, key, seat).</summary>
    public const string ReceiptInvalid = "receipt-invalid";
    /// <summary>400: the hardware binding is missing or does not follow the license's hardware policy.</summary>
    public const string HardwareInvalid = "hardware-invalid";
    /// <summary>426: the protocol version is not supported (update ContextIndex).</summary>
    public const string ProtocolUnsupported = "protocol-unsupported";
    /// <summary>429: too many requests (<see cref="LicenseServiceProblem.RetryAfterSeconds"/>); retried by the client.</summary>
    public const string RateLimited = "rate-limited";
    /// <summary>503: maintenance or overload; retried by the client.</summary>
    public const string ServiceUnavailable = "service-unavailable";
    /// <summary>500: an error of the service; retried by the client.</summary>
    public const string InternalError = "internal-error";

    /// <summary>Every code (usage keys and documentation use this list).</summary>
    public static readonly IReadOnlyList<string> All =
    [
        RequestInvalid, SignatureInvalid, LicenseUnknown, LicenseRevoked, LicenseExpired, EmailNotAllowed, SeatUnavailable, SeatReserved, ServerLimitReached,
        TransferLimitReached, TransferNotFound, ReceiptInvalid, HardwareInvalid, ProtocolUnsupported, RateLimited, ServiceUnavailable, InternalError,
    ];

    /// <summary>The code of a known value, else <see cref="InternalError"/> for 5xx and <see cref="RequestInvalid"/> for other statuses.</summary>
    public static string Normalize(string? code, int status) =>
        code is not null && All.Contains(code, StringComparer.Ordinal) ? code : status >= 500 ? InternalError : status == 429 ? RateLimited : RequestInvalid;
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SeatActivationResponse))]
[JsonSerializable(typeof(SeatDeactivationResponse))]
[JsonSerializable(typeof(LicenseServiceProblem))]
internal sealed partial class LicenseServiceJson : JsonSerializerContext;
