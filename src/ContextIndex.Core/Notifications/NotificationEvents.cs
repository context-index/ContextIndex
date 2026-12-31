// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Notifications;

/// <summary>Severity of a notification event (ordered: a channel's minimum severity compares with these values).</summary>
public enum NotificationSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2,
}

public static class NotificationSeverities
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static string ToId(this NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Critical => Critical,
        NotificationSeverity.Warning => Warning,
        _ => Info,
    };

    /// <summary>Parses "info", "warning", "critical" (also "error" as critical); anything else is info.</summary>
    public static NotificationSeverity Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Critical or "error" => NotificationSeverity.Critical,
        Warning => NotificationSeverity.Warning,
        _ => NotificationSeverity.Info,
    };

    public static bool IsValid(string? value) => value is Info or Warning or Critical;
}

/// <summary>
/// Something worth telling a person about, raised by a module (docs/NOTIFICATIONS.md). The notification system decides who may
/// receive it (administrators; for events about a project also its readers; for events about a user also that user) and on which
/// channels, renders it in each recipient's language and delivers it through a durable outbox.
/// <para>
/// Events never carry project content or secrets: a title, a short body, a link into the application and the ids needed for the
/// permission checks. <see cref="Title"/> and <see cref="Body"/> are the English texts; the localized templates
/// <c>NtfTitle_&lt;type&gt;</c> / <c>NtfBody_&lt;type&gt;</c> are formatted with <see cref="Arguments"/> (<c>{0}</c>, <c>{1}</c> …).
/// </para>
/// </summary>
public sealed record NotificationEvent
{
    /// <summary>Unique id of this occurrence.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Stable event type id (see <see cref="NotificationEventTypes"/>).</summary>
    public required string Type { get; init; }

    public NotificationSeverity Severity { get; init; } = NotificationSeverity.Info;

    /// <summary>English title (used when no localized template exists).</summary>
    public required string Title { get; init; }

    /// <summary>English body: one or two short sentences, no project content.</summary>
    public string Body { get; init; } = "";

    /// <summary>Arguments of the localized templates, in placeholder order.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Application-relative link (e.g. <c>/admin/updates</c>); made absolute with the public base URL.</summary>
    public string? Link { get; init; }

    /// <summary>Project the event is about: readers of the project may receive it (unless the type is for administrators only).</summary>
    public string? ProjectId { get; init; }

    /// <summary>User the event is about: that user may receive it (unless the type is for administrators only).</summary>
    public string? UserId { get; init; }

    /// <summary>Deduplication key (default: type, project and user). The same key is delivered at most once per deduplication window.</summary>
    public string? DedupKey { get; init; }

    /// <summary>Machine-readable context of the event (AI model events: <c>model</c> and <c>instance</c>); short values, no secrets.</summary>
    public IReadOnlyDictionary<string, string>? Data { get; init; }

    /// <summary>Overrides the configured deduplication window (e.g. a new version is announced once).</summary>
    public TimeSpan? DedupWindow { get; init; }

    /// <summary>
    /// The event mirrors a health alert that the notification bell already shows (administrators for system alerts, readers for
    /// project alerts): the in-app channel then adds no second entry for those who can see the alert.
    /// </summary>
    public bool ShownInBell { get; init; }

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Title and body in other languages (plugin notifications, plugin API 1.6): culture → texts, used when no localized template exists
    /// ("pt-PT" falls back to "pt", then to <see cref="Title"/> and <see cref="Body"/>).
    /// </summary>
    public IReadOnlyDictionary<string, NotificationText>? Translations { get; init; }

    /// <summary>The effective deduplication key.</summary>
    public string EffectiveDedupKey => DedupKey ?? $"{Type}|{ProjectId}|{UserId}";

    /// <summary>The translated texts of a culture, or null.</summary>
    public NotificationText? TranslationFor(string? culture)
    {
        if (Translations is not { Count: > 0 } texts || string.IsNullOrEmpty(culture)) return null;
        return texts.TryGetValue(culture, out var exact) ? exact : texts.GetValueOrDefault(culture.Split('-')[0]);
    }
}

/// <summary>A title (or name) and a body (or description) in one language.</summary>
public sealed record NotificationText(string Title, string Body);

/// <summary>
/// Raises notification events. Publishing never throws: failures are logged, and events that cannot be stored (database
/// unreachable) are kept in memory and stored when the database answers again.
/// </summary>
public interface INotificationPublisher
{
    Task PublishAsync(NotificationEvent notification, CancellationToken cancellationToken = default);
}

/// <summary>Publisher of hosts without notification delivery (CLI, stdio MCP).</summary>
public sealed class NullNotificationPublisher : INotificationPublisher
{
    public static readonly NullNotificationPublisher Instance = new();

    public Task PublishAsync(NotificationEvent notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>Stable ids of the notification event types (docs/NOTIFICATIONS.md#event-types). Never rename an id: subscriptions refer to it.</summary>
public static class NotificationEventTypes
{
    // ---------------------------------------------------------------- system
    public const string ServiceStarted = "system.started";
    public const string ServiceStopping = "system.stopping";
    public const string CrashRecovered = "system.crash_recovered";
    public const string DatabaseUnreachable = "database.unreachable";
    public const string StorageChangeFailed = "storage.change_failed";
    public const string LargeSqliteProject = "storage.large_sqlite";
    public const string DatabaseConnectorCheckFailed = "storage.connector_check_failed";
    /// <summary>Leftover project databases or failed project deletions were found at startup (administrators).</summary>
    public const string StorageCleanupNeeded = "storage.cleanup_needed";
    public const string IndexingFailed = "indexing.failed";
    public const string IndexingFileErrors = "indexing.file_errors";
    public const string IndexStale = "index.stale";
    public const string IndexingWatchFailed = "indexing.watch_failed";

    // ---------------------------------------------------------------- resources (the monitoring alert thresholds)
    public const string CpuHigh = "resource.cpu";
    public const string MemoryHigh = "resource.memory";
    public const string DiskLow = "resource.disk";
    public const string DiskBusy = "resource.disk_active";
    public const string NetworkErrors = "resource.network_errors";
    public const string GpuMemoryHigh = "resource.gpu_memory";
    public const string TemperatureHigh = "resource.temperature";

    // ---------------------------------------------------------------- usage
    public const string ApiErrorSpike = "api.error_spike";
    public const string McpAuthFailures = "mcp.auth_failures";
    public const string RateLimited = "usage.rate_limited";

    // ---------------------------------------------------------------- AI models
    public const string EmbeddingUnavailable = "embedding.unavailable";
    /// <summary>Embedding of passages paused: the device at hand would produce other vectors than the ones in the vector space (administrators).</summary>
    public const string EmbeddingPaused = "embedding.paused";
    /// <summary>Embedding resumed: the device that made the vectors is back (administrators).</summary>
    public const string EmbeddingResumed = "embedding.resumed";
    /// <summary>
    /// A re-probe (new driver, ONNX Runtime, operating system or machine) or a spot check found that a device now produces other vectors than
    /// its vector space holds; the fallback policy applied (administrators).
    /// </summary>
    public const string EmbeddingVectorsDrifted = "embedding.vectors_drifted";
    /// <summary>
    /// The device that made a vector space's vectors is not on this machine (the data folder moved) or has been missing for the configured
    /// days: re-embed here, continue and mark, or keep waiting (administrators).
    /// </summary>
    public const string EmbeddingDecisionNeeded = "embedding.decision_needed";
    public const string AiModelLoaded = "ai.model.loaded";
    public const string AiModelUnloaded = "ai.model.unloaded";
    public const string AiModelLoadFailed = "ai.model.load_failed";
    public const string AiModelOutOfMemory = "ai.model.out_of_memory";
    public const string AiModelEnergySaveUnload = "ai.model.energy_save_unload";
    public const string AiModelDownloadFinished = "ai.model.download_finished";
    public const string AiModelDownloadFailed = "ai.model.download_failed";

    // ---------------------------------------------------------------- updates
    public const string UpdateAvailable = "update.available";

    // ---------------------------------------------------------------- plugin licenses
    /// <summary>A plugin license expires soon (at the configured warning period, 7 days and 1 day before).</summary>
    public const string PluginLicenseExpiring = "plugin.license_expiring";
    /// <summary>A plugin license is not fully valid: grace period, expired, no seat, e-mail mismatch, clock turned back, invalid signature.</summary>
    public const string PluginLicenseProblem = "plugin.license_problem";
    /// <summary>A new plugin became available in the ContextIndex Cloud store (only with the release switch on; administrators).</summary>
    public const string PluginNew = "plugin.new";
    /// <summary>
    /// The licensing of an installed free plugin changes on an announced date (catalog <c>licensingChangesAt</c>): its free licence is renewed
    /// until then (at first sight, again 7 days before), or the announced change no longer applies (administrators).
    /// </summary>
    public const string PluginLicensingChange = "plugin.licensing_change";
    /// Free licences but no free-licence statement (an installation updated from 0.9.0-beta.5; once per licence-terms version; administrators;
    /// only with the release switch on).
    /// </summary>
    public const string FreeLicenseStatementMissing = "plugin.free_license_statement";

    // ---------------------------------------------------------------- security
    public const string SignInLockout = "security.lockout";
    public const string ApiKeyCreated = "security.api_key_created";
    public const string ApiKeyRotated = "security.api_key_rotated";
    public const string AdminChange = "security.admin_change";

    // ---------------------------------------------------------------- client agent
    /// <summary>The client agent is available and switched off: raised once per installation in Central mode (administrators).</summary>
    public const string ClientAgentAvailable = "agent.available";
    /// <summary>A client agent enrolled as a new device of the user (the user who owns it).</summary>
    public const string ClientAgentDeviceEnrolled = "agent.device_enrolled";
    /// <summary>A client agent device was not seen for the policy's days (its owner and the administrators).</summary>
    public const string ClientAgentDeviceStale = "agent.device_stale";
    /// <summary>A personal area uses the policy's share of its storage quota (its owner and the administrators).</summary>
    public const string ClientAgentQuotaWarning = "agent.quota_warning";
    /// <summary>A sync was refused because the personal area's storage quota is used up (its owner and the administrators).</summary>
    public const string ClientAgentQuotaExceeded = "agent.quota_exceeded";
    /// <summary>A synced folder could not be indexed, or its content must be uploaded again (its owner only: the text names the personal project).</summary>
    public const string ClientAgentSyncFailed = "agent.sync_failed";
    /// <summary>A revoked client agent device keeps calling the server (its owner and the administrators).</summary>
    public const string ClientAgentRevokedDeviceCalling = "agent.revoked_device_calling";
    /// <summary>A superseded device token was used after its rotation and the device was revoked (administrators; critical).</summary>
    public const string ClientAgentTokenReuse = "agent.token_reuse";

    /// <summary>Test messages of the "Send test" buttons (not subscribable).</summary>
    public const string Test = "notification.test";
}
