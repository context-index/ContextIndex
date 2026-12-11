// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Chat.Conversations;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Chat.Analytics;

/// <summary>Filters of the chat analytics.</summary>
public sealed record ChatUsageQuery
{
    /// <summary>24h, 7d, 30d (default), 90d or 365d (1y); ignored when <see cref="From"/> and <see cref="To"/> are given.</summary>
    public string? Range { get; init; }
    /// <summary>Custom range (UTC, at most 3660 days): both or neither.</summary>
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    /// <summary>One user (administrators only; other users always see their own data).</summary>
    public string? UserId { get; init; }
    public string? Model { get; init; }
    /// <summary>Only the caller's own usage (the "My usage" page), also for administrators.</summary>
    public bool OwnOnly { get; init; }
}

/// <summary>Aggregated chat usage (no question or answer text).</summary>
public sealed record ChatUsageTotals
{
    public long Conversations { get; init; }
    /// <summary>Answers (questions asked, regenerations included).</summary>
    public long Questions { get; init; }
    public long PromptTokens { get; init; }
    public long CompletionTokens { get; init; }
    public long TotalTokens => PromptTokens + CompletionTokens;
    /// <summary>Generated tokens per second (completion tokens over the generation time after the first token).</summary>
    public double TokensPerSecond { get; init; }
    public double AverageLatencyMs { get; init; }
    public double P95LatencyMs { get; init; }
    public double AverageFirstTokenMs { get; init; }
    public long Errors { get; init; }
    public long Stopped { get; init; }
    public long FeedbackUp { get; init; }
    public long FeedbackDown { get; init; }
    public long ToolCalls { get; init; }
    public long WebSearches { get; init; }
    public long ReasoningAnswers { get; init; }
    public int Users { get; init; }
}

public sealed record ChatUsageGroup(string Key, ChatUsageTotals Totals);

public sealed record ChatUsageDay(DateTimeOffset Day, long Questions, long PromptTokens, long CompletionTokens, long Errors);

public sealed record ChatUsageReport
{
    public required string Range { get; init; }
    public DateTimeOffset From { get; init; }
    public DateTimeOffset To { get; init; }
    public required ChatUsageTotals Totals { get; init; }
    /// <summary>Per user (administrators only; empty for a user's own report).</summary>
    public IReadOnlyList<ChatUsageGroup> ByUser { get; init; } = [];
    public IReadOnlyList<ChatUsageGroup> ByModel { get; init; } = [];
    public IReadOnlyList<ChatUsageDay> ByDay { get; init; } = [];
    /// <summary>The report is limited to the caller's own usage.</summary>
    public bool OwnOnly { get; init; }
    public IReadOnlyList<string> Models { get; init; } = [];
    public bool Truncated { get; init; }
}

/// <summary>
/// Chat analytics per user, model and day from <see cref="ChatUsageRecord"/>s (one per answer): conversations, questions, prompt and answer
/// tokens, tokens per second, latency, errors, ratings, tool calls and web searches. Administrators see every user; every other caller sees
/// only their own usage (the user filter is ignored for them). The records hold no text and follow the usage retention.
/// </summary>
public sealed class ChatAnalyticsService(IChatDb db)
{
    public const int MaxRows = 200_000;
    public static readonly IReadOnlyList<string> Ranges = ["1h", "24h", "7d", "30d", "90d", "365d"];

    public async Task<ChatUsageReport> GetAsync(AccessScope scope, ChatUsageQuery query, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated || string.IsNullOrEmpty(scope.UserId)) throw new AccessDeniedException("Authentication is required.");
        var admin = scope.IsAdministrator && !query.OwnOnly;
        var range = string.IsNullOrWhiteSpace(query.Range) ? "30d" : query.Range.Trim();
        if (range == "1y") range = "365d";
        DateTimeOffset from, to;
        if (query.From is { } customFrom && query.To is { } customTo)
        {
            from = customFrom.ToUniversalTime();
            to = customTo.ToUniversalTime();
            if (from >= to) throw new ArgumentException("'from' must be before 'to'.");
            if (to - from > TimeSpan.FromDays(3660)) throw new ArgumentException("The time range is limited to 3660 days.");
            range = "custom";
        }
        else
        {
            if (!Ranges.Contains(range, StringComparer.Ordinal)) throw new ArgumentException("range must be one of: " + string.Join(", ", Ranges) + ".");
            to = DateTimeOffset.UtcNow;
            from = to - Span(range);
        }
        var userId = admin ? NullIfEmpty(query.UserId) : scope.UserId;
        var rows = db.ChatUsage.AsNoTracking().Where(u => u.Timestamp >= from && u.Timestamp <= to);
        if (userId is not null) rows = rows.Where(u => u.UserId == userId);
        var all = await rows.OrderBy(u => u.Id).Take(MaxRows + 1).ToListAsync(cancellationToken);
        var truncated = all.Count > MaxRows;
        if (truncated) all.RemoveAt(all.Count - 1);
        var models = all.Select(u => u.Model).Distinct(StringComparer.Ordinal).OrderBy(m => m, StringComparer.Ordinal).ToList();
        if (NullIfEmpty(query.Model) is { } model) all = all.Where(u => u.Model == model).ToList();
        var daily = to - from <= TimeSpan.FromDays(2) ? TimeSpan.FromHours(1) : TimeSpan.FromDays(1);
        return new ChatUsageReport
        {
            Range = range, From = from, To = to, Totals = Totals(all), OwnOnly = !admin, Models = models, Truncated = truncated,
            ByUser = admin ? Group(all, u => u.UserId) : [],
            ByModel = Group(all, u => u.Model),
            ByDay = all.GroupBy(u => Floor(u.Timestamp, daily)).OrderBy(g => g.Key)
                .Select(g => new ChatUsageDay(g.Key, g.Count(), g.Sum(u => (long)u.PromptTokens), g.Sum(u => (long)u.CompletionTokens),
                    g.Count(u => u.Status == ChatMessageStatus.Error))).ToList(),
        };
    }

    /// <summary>The report as CSV: one row per day, user and model (no text).</summary>
    public static string ToCsv(IReadOnlyList<ChatUsageRecord> rows, Func<string, string>? userName = null)
    {
        var csv = new StringBuilder("day,user,model,conversations,questions,prompt_tokens,completion_tokens,tokens_per_second,avg_latency_ms,errors,stopped,feedback_up,feedback_down,tool_calls,web_searches\r\n");
        foreach (var group in rows.GroupBy(r => (Day: r.Timestamp.UtcDateTime.Date, r.UserId, r.Model)).OrderBy(g => g.Key.Day).ThenBy(g => g.Key.UserId, StringComparer.Ordinal))
        {
            var t = Totals(group.ToList());
            csv.Append(string.Join(",", new[]
            {
                group.Key.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Escape(userName?.Invoke(group.Key.UserId) ?? group.Key.UserId), Escape(group.Key.Model),
                Number(t.Conversations), Number(t.Questions), Number(t.PromptTokens), Number(t.CompletionTokens), t.TokensPerSecond.ToString("0.0", CultureInfo.InvariantCulture),
                t.AverageLatencyMs.ToString("0", CultureInfo.InvariantCulture), Number(t.Errors), Number(t.Stopped), Number(t.FeedbackUp), Number(t.FeedbackDown),
                Number(t.ToolCalls), Number(t.WebSearches),
            })).Append("\r\n");
        }
        return csv.ToString();
    }

    /// <summary>The raw records of a report's filters for the CSV export (same authorization as <see cref="GetAsync"/>).</summary>
    public async Task<IReadOnlyList<ChatUsageRecord>> ExportAsync(AccessScope scope, ChatUsageQuery query, CancellationToken cancellationToken)
    {
        var report = await GetAsync(scope, query, cancellationToken);
        var userId = scope.IsAdministrator && !query.OwnOnly ? NullIfEmpty(query.UserId) : scope.UserId;
        var rows = db.ChatUsage.AsNoTracking().Where(u => u.Timestamp >= report.From && u.Timestamp <= report.To);
        if (userId is not null) rows = rows.Where(u => u.UserId == userId);
        if (NullIfEmpty(query.Model) is { } model) rows = rows.Where(u => u.Model == model);
        return await rows.OrderBy(u => u.Id).Take(MaxRows).ToListAsync(cancellationToken);
    }

    /// <summary>Deletes records older than the usage retention.</summary>
    public async Task<int> PurgeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        await db.ChatUsage.Where(u => u.Timestamp < cutoff).ExecuteDeleteAsync(cancellationToken);

    internal static ChatUsageTotals Totals(IReadOnlyCollection<ChatUsageRecord> rows)
    {
        if (rows.Count == 0) return new ChatUsageTotals();
        var generated = rows.Where(r => r.CompletionTokens > 1 && r.DurationMs > r.FirstTokenMs && r.FirstTokenMs > 0).ToList();
        var generationSeconds = generated.Sum(r => (r.DurationMs - r.FirstTokenMs) / 1000.0);
        var latencies = rows.Select(r => (double)r.DurationMs).Order().ToList();
        var firstTokens = rows.Where(r => r.FirstTokenMs > 0).Select(r => (double)r.FirstTokenMs).ToList();
        return new ChatUsageTotals
        {
            Conversations = rows.Select(r => r.ConversationId).Distinct().Count(),
            Questions = rows.Count,
            PromptTokens = rows.Sum(r => (long)r.PromptTokens),
            CompletionTokens = rows.Sum(r => (long)r.CompletionTokens),
            TokensPerSecond = generationSeconds > 0 ? Math.Round(generated.Sum(r => r.CompletionTokens - 1) / generationSeconds, 1) : 0,
            AverageLatencyMs = Math.Round(latencies.Average(), 0),
            P95LatencyMs = latencies[Math.Clamp((int)Math.Ceiling(latencies.Count * 0.95) - 1, 0, latencies.Count - 1)],
            AverageFirstTokenMs = firstTokens.Count > 0 ? Math.Round(firstTokens.Average(), 0) : 0,
            Errors = rows.Count(r => r.Status == ChatMessageStatus.Error),
            Stopped = rows.Count(r => r.Status == ChatMessageStatus.Stopped),
            FeedbackUp = rows.Count(r => r.Feedback == ChatFeedback.Up),
            FeedbackDown = rows.Count(r => r.Feedback == ChatFeedback.Down),
            ToolCalls = rows.Sum(r => (long)r.ToolCalls),
            WebSearches = rows.Sum(r => (long)r.WebSearches),
            ReasoningAnswers = rows.Count(r => r.Reasoning),
            Users = rows.Select(r => r.UserId).Distinct(StringComparer.Ordinal).Count(),
        };
    }

    private static IReadOnlyList<ChatUsageGroup> Group(IEnumerable<ChatUsageRecord> rows, Func<ChatUsageRecord, string> key) =>
        rows.GroupBy(key, StringComparer.Ordinal).Select(g => new ChatUsageGroup(g.Key, Totals(g.ToList())))
            .OrderByDescending(g => g.Totals.TotalTokens).ThenBy(g => g.Key, StringComparer.Ordinal).Take(500).ToList();

    private static TimeSpan Span(string range) => range switch
    {
        "1h" => TimeSpan.FromHours(1),
        "24h" => TimeSpan.FromHours(24),
        "7d" => TimeSpan.FromDays(7),
        "90d" => TimeSpan.FromDays(90),
        "365d" => TimeSpan.FromDays(365),
        _ => TimeSpan.FromDays(30),
    };

    private static DateTimeOffset Floor(DateTimeOffset value, TimeSpan bucket)
    {
        var utc = value.UtcDateTime;
        return new DateTimeOffset(utc.Ticks - utc.Ticks % bucket.Ticks, TimeSpan.Zero);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Escape(string value)
    {
        // CSV injection: a leading formula character is neutralized.
        var text = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return text.Contains(',') || text.Contains('"') || text.Contains('\n') ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
    }
}
