// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// One report that was actually transmitted to the receiver: the exact body, when, and the receiver's answer. Only the last
/// <see cref="UsageStatisticsService.SentReportHistory"/> are kept, in the local management database only; nothing of it is ever sent.
/// </summary>
public sealed class UsageSentReport
{
    public long Id { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public string BatchId { get; set; } = "";
    public int Schema { get; set; }
    public int Buckets { get; set; }
    /// <summary>The request body exactly as it was sent (UTF-8 JSON).</summary>
    public string Payload { get; set; } = "{}";
    public int PayloadBytes { get; set; }
    /// <summary><see cref="UsageSentReportOutcomes"/>: accepted, rejected, unauthorized, conflict or transient.</summary>
    public string Outcome { get; set; } = "";
    /// <summary>HTTP status of the answer (0: no answer, a network error or timeout).</summary>
    public int StatusCode { get; set; }
    /// <summary>The receiver's error code (null when accepted).</summary>
    public string? Code { get; set; }
    /// <summary>The receiver had already stored this batch id (an idempotent repeat).</summary>
    public bool Duplicate { get; set; }
    /// <summary>Where the send came from: ui, api, system or reconnect.</summary>
    public string Channel { get; set; } = UsageAuditChannels.System;

    public const int BatchIdLength = 36;
    public const int OutcomeLength = 16;
    public const int CodeLength = 64;
    public const int ChannelLength = 16;
}

/// <summary>The receiver's answer to one sent report (<see cref="UsageSentReport.Outcome"/>).</summary>
public static class UsageSentReportOutcomes
{
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";
    public const string Unauthorized = "unauthorized";
    public const string Conflict = "conflict";
    public const string Transient = "transient";

    public static string Of(UsageSendOutcome outcome) => outcome switch
    {
        UsageSendOutcome.Accepted => Accepted,
        UsageSendOutcome.Rejected => Rejected,
        UsageSendOutcome.Unauthorized => Unauthorized,
        UsageSendOutcome.Conflict => Conflict,
        _ => Transient,
    };
}

/// <summary>A sent report in the list of the last sends (without the payload).</summary>
public sealed record UsageSentReportSummary
{
    public long Id { get; init; }
    public DateTimeOffset SentAt { get; init; }
    public required string BatchId { get; init; }
    public int Schema { get; init; }
    public int Buckets { get; init; }
    public int PayloadBytes { get; init; }
    /// <summary>accepted, rejected, unauthorized, conflict or transient.</summary>
    public required string Outcome { get; init; }
    public bool Accepted { get; init; }
    public int StatusCode { get; init; }
    public string? Code { get; init; }
    public bool Duplicate { get; init; }
    public required string Channel { get; init; }

    internal static UsageSentReportSummary From(UsageSentReport row) => new()
    {
        Id = row.Id, SentAt = row.SentAt, BatchId = row.BatchId, Schema = row.Schema, Buckets = row.Buckets, PayloadBytes = row.PayloadBytes,
        Outcome = row.Outcome, Accepted = row.Outcome == UsageSentReportOutcomes.Accepted, StatusCode = row.StatusCode, Code = row.Code,
        Duplicate = row.Duplicate, Channel = row.Channel,
    };
}

/// <summary>A sent report with the exact payload (the body as it was transmitted).</summary>
public sealed record UsageSentReportDetail
{
    public required UsageSentReportSummary Report { get; init; }
    /// <summary>The request body exactly as it was sent (compact JSON).</summary>
    public required string Payload { get; init; }

    /// <summary>The payload indented for reading (same content; falls back to the exact text when it is not valid JSON).</summary>
    public string PrettyPayload()
    {
        try
        {
            using var document = JsonDocument.Parse(Payload);
            return JsonSerializer.Serialize(document.RootElement, UsageReportJson.Indented);
        }
        catch (JsonException)
        {
            return Payload;
        }
    }

    internal static UsageSentReportDetail From(UsageSentReport row) => new() { Report = UsageSentReportSummary.From(row), Payload = row.Payload };
}
