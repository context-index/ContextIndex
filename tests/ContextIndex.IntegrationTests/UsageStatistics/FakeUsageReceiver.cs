// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.UsageStatistics;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// An in-memory receiver (no network): issues an installation id and secret on <c>/v1/register</c>, verifies the signature of
/// <c>/v1/report</c> like the real receiver, asks for a proof of work when <see cref="PowBits"/> is set, answers duplicates of a batch id idempotently, and can fail on demand.
/// </summary>
public sealed class FakeUsageReceiver : HttpMessageHandler
{
    public const string Endpoint = "https://usage.example.test";
    public const string Secret = "fake-secret-0123456789abcdef";
    private readonly Lock gate = new();

    public List<(string Path, byte[] Body, Dictionary<string, string> Headers)> Requests { get; } = [];
    public HashSet<string> AcceptedBatches { get; } = [];
    public List<JsonElement> AcceptedReports { get; } = [];
    public int Registrations { get; private set; }
    /// <summary>Answers the next report requests with this status (one entry per request).</summary>
    public Queue<HttpStatusCode> ReportFailures { get; } = new();
    /// <summary>Simulates a lost answer: the report is stored but the client sees a 503.</summary>
    public bool LoseNextAnswer { get; set; }
    /// <summary>Behaves like a receiver before schema 2: any other schema is refused with 400 <c>invalid-schema</c> (nothing stored).</summary>
    public bool SchemaOneOnly { get; set; }

    /// <summary>The proof of work of a registration: null = a receiver from before it (404), 0 = off, else the zero bits it asks for.</summary>
    public int? PowBits { get; set; }
    /// <summary>Answers of <c>/v1/pow-challenge</c> other than a challenge.</summary>
    public (HttpStatusCode Status, string Body)? ChallengeAnswer { get; set; }
    /// <summary>Answers the next registrations with this status before they are checked (null: the registration is checked).</summary>
    public Queue<HttpStatusCode?> RegistrationFailures { get; } = new();
    /// <summary>The receiver's clock for challenges (Unix seconds).</summary>
    public long Now { get; set; } = 1_795_000_000;
    /// <summary>Called when a registration arrives, before it is checked (its number from 1).</summary>
    public Action<int>? OnRegistration { get; set; }
    /// <summary>Error codes of refused proofs of work.</summary>
    public List<string> PowErrors { get; } = [];
    private readonly HashSet<string> usedChallenges = [];

    public string IssueChallenge()
    {
        var payload = new byte[24];
        RandomNumberGenerator.Fill(payload.AsSpan(0, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(16), Now + 600);
        var text = Base64Url(payload);
        return text + "." + Tag(text);
    }

    private static string Base64Url(ReadOnlySpan<byte> bytes) => System.Buffers.Text.Base64Url.EncodeToString(bytes);

    private static string Tag(string payload) =>
        Base64Url(HMACSHA256.HashData(HMACSHA256.HashData("master-key"u8, "pow-challenge-tag"u8), Encoding.ASCII.GetBytes(payload)));

    /// <summary>The checks of the real receiver (contextindex-stats, receiver/src/pow.ts): form and tag, expiry, zero bits, reuse.</summary>
    private string? PowProblem(byte[] body)
    {
        if (PowBits is not > 0) return null;
        using var json = JsonDocument.Parse(body);
        if (!json.RootElement.TryGetProperty("pow", out var pow)) return "pow-required";
        var challenge = pow.GetProperty("challenge").GetString()!;
        var parts = challenge.Split('.');
        if (parts.Length != 2 || Tag(parts[0]) != parts[1]) return "pow-invalid";
        if (Now >= BinaryPrimitives.ReadInt64BigEndian(System.Buffers.Text.Base64Url.DecodeFromChars(parts[0]).AsSpan(16))) return "pow-expired";
        if (!ProofOfWork.IsSolution(challenge, pow.GetProperty("counter").GetInt64(), PowBits.Value)) return "pow-insufficient";
        return usedChallenges.Add(challenge) ? null : "pow-used";
    }

    public int Reports
    {
        get { lock (gate) return Requests.Count(r => r.Path == "/v1/report"); }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        lock (gate)
        {
            Requests.Add((request.RequestUri!.AbsolutePath, body, headers));
            if (request.RequestUri.AbsolutePath == "/v1/pow-challenge" && (ChallengeAnswer is not null || PowBits is not null))
            {
                if (ChallengeAnswer is { } answer)
                    return new(answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") };
                return PowBits == 0
                    ? Json(HttpStatusCode.OK, new { challenge = (string?)null, bits = 0, expires = (long?)null })
                    : Json(HttpStatusCode.OK, new { challenge = IssueChallenge(), bits = PowBits, expires = Now + 600 });
            }
            if (request.RequestUri.AbsolutePath == "/v1/register")
            {
                OnRegistration?.Invoke(Requests.Count(r => r.Path == "/v1/register"));
                if (RegistrationFailures.TryDequeue(out var refused) && refused is { } status) return Json(status, new { error = "test-refusal" });
                if (PowProblem(body) is { } problem)
                {
                    PowErrors.Add(problem);
                    return Json(HttpStatusCode.BadRequest, new { error = problem });
                }
                Registrations++;
                return Json(HttpStatusCode.Created, new { installationId = "00000000-0000-4000-8000-00000000000" + Registrations, secret = Secret });
            }
            if (request.RequestUri.AbsolutePath != "/v1/report") return Json(HttpStatusCode.NotFound, new { error = "not-found" });
            if (ReportFailures.TryDequeue(out var failure)) return Json(failure, new { error = "test-failure" });
            var timestamp = headers.GetValueOrDefault(UsageReportSigner.TimestampHeader) ?? "";
            if (headers.GetValueOrDefault(UsageReportSigner.SignatureHeader) != UsageReportSigner.Sign(Secret, timestamp, body))
                return Json(HttpStatusCode.Unauthorized, new { error = "invalid-signature" });
            var report = JsonDocument.Parse(body).RootElement.Clone();
            if (SchemaOneOnly && report.GetProperty("schema").GetInt32() != 1)
                return Json(HttpStatusCode.BadRequest, new { error = "invalid-schema", detail = "schema: must be 1" });
            var batchId = report.GetProperty("batchId").GetString()!;
            if (!AcceptedBatches.Add(batchId)) return Json(HttpStatusCode.OK, new { accepted = true, duplicate = true, batchId });
            AcceptedReports.Add(report);
            if (LoseNextAnswer)
            {
                LoseNextAnswer = false;
                return Json(HttpStatusCode.ServiceUnavailable, new { error = "lost" });
            }
            return Json(HttpStatusCode.OK, new { accepted = true, duplicate = false, batchId });
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
}
