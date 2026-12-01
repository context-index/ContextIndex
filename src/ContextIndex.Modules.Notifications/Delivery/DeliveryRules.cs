// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Notifications;

namespace ContextIndex.Modules.Notifications.Delivery;

/// <summary>Exponential backoff of failed deliveries: 30 s, 1, 2, 4, 8 … minutes (at most 1 hour), with up to 20 % jitter.</summary>
public static class DeliveryBackoff
{
    public static readonly TimeSpan Base = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Maximum = TimeSpan.FromHours(1);

    /// <summary>Delay before the next attempt after <paramref name="attempts"/> failed attempts (1 = after the first failure).</summary>
    /// <param name="jitter">A value in [0, 1) (random in production) that adds up to 20 % of the delay.</param>
    public static TimeSpan DelayAfter(int attempts, double jitter)
    {
        var exponent = Math.Clamp(attempts - 1, 0, 20);
        var seconds = Math.Min(Base.TotalSeconds * Math.Pow(2, exponent), Maximum.TotalSeconds);
        seconds += seconds * 0.2 * Math.Clamp(jitter, 0, 0.999);
        return TimeSpan.FromSeconds(Math.Min(seconds, Maximum.TotalSeconds * 1.2));
    }

    /// <summary>A server-provided Retry-After wins when it is longer (capped at one hour).</summary>
    public static TimeSpan DelayAfter(int attempts, double jitter, TimeSpan? retryAfter) =>
        retryAfter is { } after && after > DelayAfter(attempts, jitter) ? (after > Maximum ? Maximum : after) : DelayAfter(attempts, jitter);
}

/// <summary>What happens to a new delivery before it is queued.</summary>
public enum ThrottleDecision
{
    Send,
    /// <summary>The same deduplication key was delivered (or queued) to the same target within the window.</summary>
    Duplicate,
    /// <summary>The target already received the hourly maximum.</summary>
    RateLimited,
}

/// <summary>Deduplication and rate limiting (docs/NOTIFICATIONS.md#delivery).</summary>
public static class DeliveryThrottle
{
    /// <param name="lastSameKeyAt">Creation time of the newest delivery with the same key to the same target and channel that was not suppressed, or null.</param>
    /// <param name="sentInLastHour">Deliveries to the target on the channel created within the last hour (not suppressed).</param>
    public static ThrottleDecision Decide(NotificationSeverity severity, DateTimeOffset now, DateTimeOffset? lastSameKeyAt, TimeSpan dedupWindow,
        int sentInLastHour, int maxPerHour)
    {
        if (lastSameKeyAt is { } last && dedupWindow > TimeSpan.Zero && now - last < dedupWindow) return ThrottleDecision.Duplicate;
        // Critical events always go out (a flood of critical alerts is itself worth knowing about).
        if (severity < NotificationSeverity.Critical && sentInLastHour >= maxPerHour) return ThrottleDecision.RateLimited;
        return ThrottleDecision.Send;
    }
}

/// <summary>Quiet hours: non-critical messages to e-mail, Telegram and webhooks wait until the quiet period ends (in-app is never delayed).</summary>
public static class QuietHours
{
    /// <summary>
    /// The end of the quiet period containing <paramref name="now"/>, or null when <paramref name="now"/> is outside it.
    /// <paramref name="start"/> and <paramref name="end"/> are minutes after midnight in the user's time zone; a period may cross midnight
    /// (22:00–07:00). Equal start and end mean no quiet hours.
    /// </summary>
    public static DateTimeOffset? QuietUntil(DateTimeOffset now, int? start, int? end, TimeZoneInfo zone)
    {
        if (start is not { } s || end is not { } e || s == e) return null;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var minute = local.Hour * 60 + local.Minute;
        var inside = s < e ? minute >= s && minute < e : minute >= s || minute < e;
        if (!inside) return null;
        var endDate = local.Date;
        if (s > e && minute >= s) endDate = endDate.AddDays(1);
        var endLocal = endDate.AddMinutes(e);
        var offset = zone.GetUtcOffset(endLocal);
        return new DateTimeOffset(DateTime.SpecifyKind(endLocal, DateTimeKind.Unspecified), offset).ToUniversalTime();
    }

    /// <summary>
    /// The time zone quiet hours are evaluated in: the user's saved zone, or - when none is saved or the saved id is unknown on this
    /// server - the server's local time zone (<paramref name="serverZone"/>, default <see cref="TimeZoneInfo.Local"/>). The settings
    /// page pre-selects the same zone, so an unsaved choice behaves like the zone the user sees.
    /// </summary>
    public static TimeZoneInfo FindZone(string? id, TimeZoneInfo? serverZone = null) => TryFindZone(id) ?? serverZone ?? TimeZoneInfo.Local;

    /// <summary>The saved time zone, or null when none is saved or the id is unknown on this server.</summary>
    public static TimeZoneInfo? TryFindZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id.Trim()); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { return null; }
    }
}
