// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// Billing periods of the cloud's subscription prices (owner decision 2026-11-29): a price renews every <c>intervalCount</c> intervals (Stripe
/// <c>recurring.interval</c> × <c>recurring.interval_count</c>): monthly = month × 1, every 3 months = month × 3, every 6 months = month × 6,
/// yearly = year × 1. A cloud that does not send the count (older deployments) means 1.
/// </summary>
public static class CloudBillingPeriod
{
    /// <summary>Stripe's intervals.</summary>
    public static readonly IReadOnlyList<string> Intervals = ["day", "week", "month", "year"];

    /// <summary>The interval count as the cloud sent it: a positive whole number; missing, zero or negative = 1; at most 365 (one year of days).</summary>
    public static int Count(int? count) => count is >= 1 ? Math.Min(count.Value, 365) : 1;

    /// <summary>The interval in lower case when it is one of Stripe's (<see cref="Intervals"/>), else as sent (trimmed); null when empty.</summary>
    public static string? Interval(string? interval) =>
        string.IsNullOrWhiteSpace(interval) ? null
            : Intervals.FirstOrDefault(i => string.Equals(i, interval.Trim(), StringComparison.OrdinalIgnoreCase)) ?? interval.Trim();

    /// <summary>True when both name the same billing period (the interval ignoring case, the counts after <see cref="Count"/>).</summary>
    public static bool Same(string? interval, int? count, string? otherInterval, int? otherCount) =>
        string.Equals(Interval(interval), Interval(otherInterval), StringComparison.Ordinal) && Count(count) == Count(otherCount);

    /// <summary>The approximate length of one billing period in days (month = 30, year = 365), to order prices from the shortest period; unknown = 0.</summary>
    public static int ApproxDays(string? interval, int? count) => Interval(interval) switch
    {
        "day" => Count(count),
        "week" => 7 * Count(count),
        "month" => 30 * Count(count),
        "year" => 365 * Count(count),
        _ => 0,
    };

    /// <summary>
    /// The usage bucket of a billing period (<c>commerce.purchase.started.period.&lt;bucket&gt;</c>): monthly, quarterly (3 months), halfyearly
    /// (6 months), yearly, other.
    /// </summary>
    public static string Bucket(string? interval, int? count) => (Interval(interval), Count(count)) switch
    {
        ("month", 1) => "monthly",
        ("month", 3) => "quarterly",
        ("month", 6) => "halfyearly",
        ("year", 1) or ("month", 12) => "yearly",
        _ => "other",
    };

    /// <summary>The billing period for audit texts (English): "month", "3 months", "year"; "one-time" without an interval.</summary>
    public static string Describe(string? interval, int? count) =>
        Interval(interval) is not { } i ? "one-time" : Count(count) == 1 ? i : $"{Count(count)} {i}s";
}
