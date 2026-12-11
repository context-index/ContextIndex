// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.UsageStatistics;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// An in-memory receiver (no network): issues an installation id and secret on <c>/v1/register</c>, verifies the signature of
/// <c>/v1/report</c> like the real receiver, answers duplicates of a batch id idempotently, and can fail on demand.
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
            if (request.RequestUri.AbsolutePath == "/v1/register")
            {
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
