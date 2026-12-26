// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Infrastructure.TokenAnalytics;

/// <summary>
/// One measured request of the token analytics (table <c>ci_token_usage</c>): a search, an MCP tool call, a chat answer or an API call that
/// returned context. Counts only: no query, no passage, no file name. Kept for <c>TokenAnalyticsRawRetentionDays</c>; the daily rollups
/// (<see cref="TokenUsageDaily"/>) keep the totals afterwards.
/// </summary>
public sealed class TokenUsageRecord
{
    public const int ChannelLength = 16;
    public const int OperationLength = 128;
    public const int ProjectLength = 100;
    public const int UserLength = 450;
    public const int ClientKindLength = 16;
    public const int ClientIdLength = 128;
    public const int ClientNameLength = 64;
    public const int MethodLength = 16;

    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>The UTC day of <see cref="Timestamp"/> (<see cref="DateOnly.DayNumber"/>): the rollup and the retention work on it.</summary>
    public int Day { get; set; }
    public string Channel { get; set; } = "";
    public string Operation { get; set; } = "";
    public string? ProjectId { get; set; }
    public string? UserId { get; set; }
    public string ClientKind { get; set; } = "";
    public string? ClientId { get; set; }
    public string? ClientName { get; set; }
    public long ReturnedTokens { get; set; }
    public long? NaiveTokens { get; set; }
    public long NaiveCountedTokens { get; set; }
    public string EstimationMethod { get; set; } = "";
    public int EstimationVersion { get; set; }
    public string CountingMethod { get; set; } = "";
    public int ResultCount { get; set; }
    public int DurationMs { get; set; }
}

/// <summary>
/// The totals of one UTC day and combination of channel, operation, project, user, client and counting method (table
/// <c>ci_token_usage_daily</c>). Written by the daily rollup from the raw records; kept after the raw records' retention, so the history since
/// the installation stays small (one row per day and combination).
/// </summary>
public sealed class TokenUsageDaily
{
    public long Id { get; set; }
    /// <summary>The UTC day (<see cref="DateOnly.DayNumber"/>).</summary>
    public int Day { get; set; }
    public string Channel { get; set; } = "";
    public string Operation { get; set; } = "";
    /// <summary>"" for calls without a single project (no null in the combination key).</summary>
    public string ProjectId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string ClientKind { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientName { get; set; } = "";
    public string CountingMethod { get; set; } = "";
    public long Calls { get; set; }
    public long ReturnedTokens { get; set; }
    public long NaiveTokens { get; set; }
    public long NaiveCountedTokens { get; set; }
    public long NaiveCalls { get; set; }
    public long NaiveReturnedTokens { get; set; }
    public long Results { get; set; }
    public long DurationMs { get; set; }
}
