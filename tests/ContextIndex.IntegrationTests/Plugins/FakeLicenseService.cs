// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// A local license service for tests: the contract of <see cref="LicenseServiceProtocol"/> behind the license service's HTTP client (no network). It
/// checks requests like a real service (installation signature, license, hardware binding, free seats, reserved seats, transfer limit),
/// signs seat certificates with the publisher key, answers retries of the same request id with the first answer, and records every call.
/// Tests can take it offline or script answers (503, 429, ...).
/// </summary>
public sealed class FakeLicenseService(PublisherKeyPair publisher) : HttpMessageHandler
{
    public sealed record Call(string Path, string? ContentType, IReadOnlyDictionary<string, string> Headers, byte[] Body);

    private sealed record Holder(int Seat, string InstanceId, IReadOnlyDictionary<string, string>? Machine, string CertificateId, bool Active);

    private readonly ConcurrentDictionary<string, LicensePayload> licenses = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte[]> answers = new(StringComparer.Ordinal);
    private readonly List<Holder> holders = [];
    private readonly List<DateTimeOffset> transfers = [];

    public ConcurrentQueue<Call> Calls { get; } = new();

    /// <summary>No connection: every call fails like an unreachable host.</summary>
    public bool Offline { get; set; }

    /// <summary>Answers given before the contract logic (status code and problem code), one per call.</summary>
    public ConcurrentQueue<(HttpStatusCode Status, string Code)> Scripted { get; } = new();

    public int TransfersPerPeriod { get; set; } = 3;

    public void Register(byte[] license) => licenses[LicenseVerifier.Peek(license).Payload!.Subscription] = LicenseVerifier.Peek(license).Payload!;

    /// <summary>Every body the installation sent, as text, with the Base64 payloads of the signed files decoded.</summary>
    public string AllSentText => string.Join("\n", Calls.Select(c =>
    {
        var text = Encoding.UTF8.GetString(c.Body);
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(c.Body);
            if (json.RootElement.TryGetProperty("payload", out var payload)) text += "\n" + Encoding.UTF8.GetString(Convert.FromBase64String(payload.GetString()!));
        }
        catch (System.Text.Json.JsonException) { }
        return text + "\n" + string.Join("\n", c.Headers.Select(h => h.Key + ": " + h.Value));
    }));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        Calls.Enqueue(new Call(request.RequestUri!.AbsolutePath, request.Content?.Headers.ContentType?.MediaType, headers, body));
        if (Offline) throw new HttpRequestException("No such host is known. (licensing.example.test:443)");
        if (request.RequestUri.Scheme != Uri.UriSchemeHttps) return Problem(HttpStatusCode.BadRequest, LicenseServiceErrors.RequestInvalid, "HTTPS only.");
        if (Scripted.TryDequeue(out var scripted)) return Problem(scripted.Status, scripted.Code, "Scripted answer.", scripted.Status == HttpStatusCode.TooManyRequests ? 0 : null);
        if (headers.GetValueOrDefault(LicenseServiceProtocol.ProtocolHeader) != LicenseServiceProtocol.Version)
            return Problem((HttpStatusCode)426, LicenseServiceErrors.ProtocolUnsupported, "Protocol version 1 is required.");
        var key = headers.GetValueOrDefault(LicenseServiceProtocol.IdempotencyHeader) ?? "";
        lock (holders)
        {
            if (answers.TryGetValue(key, out var earlier)) return Json(earlier);
            (HttpResponseMessage Message, byte[]? Answer) response = request.RequestUri.AbsolutePath.EndsWith("/v1/activations", StringComparison.Ordinal) ? Activate(body)
                : request.RequestUri.AbsolutePath.EndsWith("/v1/deactivations", StringComparison.Ordinal) ? Deactivate(body)
                : (Problem(HttpStatusCode.NotFound, LicenseServiceErrors.RequestInvalid, "Unknown endpoint."), (byte[]?)null);
            if (response.Answer is { } answer) answers[key] = answer;
            return response.Message;
        }
    }

    private (HttpResponseMessage Message, byte[]? Answer) Activate(byte[] body)
    {
        var read = SeatFiles.ReadRequest(body);
        if (!read.Valid || read.Payload is not { } r) return (Problem(HttpStatusCode.BadRequest, LicenseServiceErrors.RequestInvalid, read.Message), null);
        if (read.Integrity != "installation") return (Problem(HttpStatusCode.BadRequest, LicenseServiceErrors.SignatureInvalid, "A signed request is required."), null);
        if (!licenses.TryGetValue(r.SubscriptionId, out var license)) return (Problem(HttpStatusCode.NotFound, LicenseServiceErrors.LicenseUnknown, "Unknown license."), null);
        if (license.Hardware is not null && r.Machine is null)
            return (Problem(HttpStatusCode.BadRequest, LicenseServiceErrors.HardwareInvalid, "The license binds seats to hardware."), null);
        int seat;
        string? replaced = null;
        if (r.Purpose == SeatActivationPurposes.HardwareTransfer)
        {
            if (transfers.Count(t => t > DateTimeOffset.UtcNow.AddDays(-365)) >= TransfersPerPeriod)
                return (Json(LicenseServiceProtocol.Write(new LicenseServiceProblem
                {
                    Status = 409, Code = LicenseServiceErrors.TransferLimitReached, Detail = "Transfer limit reached.", NextTransferAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    TransfersPerPeriod = TransfersPerPeriod, TransferPeriodDays = 365,
                }), HttpStatusCode.Conflict, LicenseServiceProtocol.ProblemContentType), null);
            var old = holders.LastOrDefault(h => h.Active && h.InstanceId == r.InstanceId && (r.PreviousCertificateId is null || h.CertificateId == r.PreviousCertificateId));
            seat = old?.Seat ?? r.Seat ?? 0;
            if (seat == 0) return (Problem(HttpStatusCode.Conflict, LicenseServiceErrors.TransferNotFound, "No seat to transfer."), null);
            if (old is not null)
            {
                holders[holders.IndexOf(old)] = old with { Active = false };
                replaced = old.CertificateId;
            }
            transfers.Add(DateTimeOffset.UtcNow);
        }
        else
        {
            var taken = holders.Where(h => h.Active && h.InstanceId != r.InstanceId).Select(h => h.Seat).ToHashSet();
            var reserved = license.Seats!.Assigned.FirstOrDefault(s => s.Seat == r.Seat && s.InstanceId is null);
            if (reserved is not null && !string.Equals(reserved.Email, r.Email, StringComparison.OrdinalIgnoreCase))
                return (Problem(HttpStatusCode.Conflict, LicenseServiceErrors.SeatReserved, $"Seat {r.Seat} is reserved for another e-mail."), null);
            var free = Enumerable.Range(1, license.Seats.Count).Where(n => !taken.Contains(n) && (license.Seats.Assigned.All(s => s.Seat != n || s.InstanceId is null))).ToList();
            if (r.Seat is { } wanted ? !free.Contains(wanted) : free.Count == 0)
                return (Problem(HttpStatusCode.Conflict, LicenseServiceErrors.SeatUnavailable, "Every seat of the subscription is in use."), null);
            seat = r.Seat ?? free[0];
        }
        var certificate = new SeatCertificate
        {
            CertificateId = "SEAT-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(), LicenseId = license.LicenseId, SubscriptionId = license.Subscription,
            PluginIds = license.CoveredPluginIds, Seat = seat, Email = r.Email, InstanceId = r.InstanceId, HostFingerprint = r.HostFingerprint,
            InstallationKeyFingerprint = r.InstallationKeyFingerprint, RequestId = r.RequestId, IssuedAt = DateTimeOffset.UtcNow.AddSeconds(-5),
            ValidUntil = license.ExpiresAt?.AddDays(license.GraceDays), Machine = license.Hardware is null ? null : r.Machine,
        };
        var file = SeatFiles.IssueCertificate(certificate, publisher.PrivateKeyPem);
        holders.Add(new Holder(seat, r.InstanceId, certificate.Machine, certificate.CertificateId, true));
        var answer = LicenseServiceProtocol.Write(new SeatActivationResponse
        {
            Certificate = Convert.ToBase64String(file), TransfersRemaining = Math.Max(0, TransfersPerPeriod - transfers.Count),
            Message = replaced is null ? null : "Moved from " + replaced,
        });
        return (Json(answer), answer);
    }

    private (HttpResponseMessage Message, byte[]? Answer) Deactivate(byte[] body)
    {
        var read = SeatFiles.ReadReceipt(body);
        if (!read.Valid || read.Payload is not { } r) return (Problem(HttpStatusCode.BadRequest, LicenseServiceErrors.ReceiptInvalid, read.Message), null);
        var held = holders.FirstOrDefault(h => h.Active && h.InstanceId == r.InstanceId && h.Seat == r.Seat);
        if (held is not null) holders[holders.IndexOf(held)] = held with { Active = false };
        var answer = LicenseServiceProtocol.Write(new SeatDeactivationResponse { Status = held is null ? "already-released" : "released" });
        return (Json(answer), answer);
    }

    private static HttpResponseMessage Json(byte[] body, HttpStatusCode status = HttpStatusCode.OK, string type = "application/json") =>
        new(status) { Content = new ByteArrayContent(body) { Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type) } } };

    private static HttpResponseMessage Problem(HttpStatusCode status, string code, string detail, int? retryAfter = null)
    {
        var response = Json(LicenseServiceProtocol.Write(new LicenseServiceProblem { Status = (int)status, Code = code, Title = code, Detail = detail, RetryAfterSeconds = retryAfter }),
            status, LicenseServiceProtocol.ProblemContentType);
        if (retryAfter is { } seconds) response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        return response;
    }
}
