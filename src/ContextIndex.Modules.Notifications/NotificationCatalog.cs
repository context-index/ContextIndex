using ContextIndex.Core.Notifications;

namespace ContextIndex.Modules.Notifications;

/// <summary>Delivery channels (stable ids, also used in subscriptions and the API).</summary>
public static class NotificationChannels
{
    public const string InApp = "inapp";
    public const string Email = "email";
    public const string Telegram = "telegram";
    public const string Webhook = "webhook";

    public static readonly IReadOnlyList<string> All = [InApp, Email, Telegram, Webhook];

    public static bool IsValid(string? channel) => channel is InApp or Email or Telegram or Webhook;
}

/// <summary>Groups of the event type matrix.</summary>
public static class NotificationGroups
{
    public const string System = "system";
    public const string Resources = "resources";
    public const string Usage = "usage";
    public const string AiModels = "ai";
    public const string Updates = "updates";
    public const string Security = "security";
    /// <summary>Plugin licenses: expiry warnings and license problems.</summary>
    public const string Licenses = "licenses";

    public static readonly IReadOnlyList<string> All = [System, Resources, Usage, AiModels, Updates, Licenses, Security];
}

/// <summary>
/// One event type of the catalog.
/// </summary>
/// <param name="Id">Stable id (<see cref="NotificationEventTypes"/>).</param>
/// <param name="Group">Matrix group (<see cref="NotificationGroups"/>).</param>
/// <param name="TypicalSeverity">The severity the type usually has (shown in the matrix; each event carries its own).</param>
/// <param name="AdministratorsOnly">Default audience: true = only administrators may receive it (an administrator can open it to users).</param>
/// <param name="DefaultChannels">Channels a recipient receives it on until they change their subscription.</param>
/// <param name="Scope">What makes a user (not an administrator) eligible: "project" (readers of the event's project), "user" (the user it is about) or "system" (everyone the type is open to).</param>
/// <param name="Commerce">A type of the ContextIndex Cloud: offered only with the release switch <c>ContextIndex:Commerce:Enabled</c> on.</param>
public sealed record NotificationTypeDefinition(string Id, string Group, NotificationSeverity TypicalSeverity, bool AdministratorsOnly,
    IReadOnlyList<string> DefaultChannels, string Scope, bool Commerce = false);

/// <summary>
/// Which optional event types this installation offers in the settings (the ContextIndex Cloud types only with the release switch on).
/// Hidden types keep their stored settings; they are just not listed.
/// </summary>
public sealed record NotificationTypeAvailability(bool Commerce)
{
    public bool Offers(NotificationTypeDefinition type) => !type.Commerce || Commerce;
}

/// <summary>The notification event types (docs/NOTIFICATIONS.md#event-types).</summary>
public static class NotificationCatalog
{
    private static readonly string[] InApp = [NotificationChannels.InApp];
    private static readonly string[] InAppEmail = [NotificationChannels.InApp, NotificationChannels.Email];

    public const string ScopeProject = "project";
    public const string ScopeUser = "user";
    public const string ScopeSystem = "system";

    public static readonly IReadOnlyList<NotificationTypeDefinition> All =
    [
        // System
        new(NotificationEventTypes.ServiceStarted, NotificationGroups.System, NotificationSeverity.Info, true, InApp, ScopeSystem),
        new(NotificationEventTypes.ServiceStopping, NotificationGroups.System, NotificationSeverity.Info, true, InApp, ScopeSystem),
        new(NotificationEventTypes.CrashRecovered, NotificationGroups.System, NotificationSeverity.Warning, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.DatabaseUnreachable, NotificationGroups.System, NotificationSeverity.Critical, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.StorageChangeFailed, NotificationGroups.System, NotificationSeverity.Warning, true, InAppEmail, ScopeProject),
        new(NotificationEventTypes.LargeSqliteProject, NotificationGroups.System, NotificationSeverity.Info, true, InApp, ScopeProject),
        new(NotificationEventTypes.DatabaseConnectorCheckFailed, NotificationGroups.System, NotificationSeverity.Warning, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.StorageCleanupNeeded, NotificationGroups.System, NotificationSeverity.Warning, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.IndexingFailed, NotificationGroups.System, NotificationSeverity.Critical, false, InAppEmail, ScopeProject),
        new(NotificationEventTypes.IndexingFileErrors, NotificationGroups.System, NotificationSeverity.Warning, false, InApp, ScopeProject),
        new(NotificationEventTypes.IndexStale, NotificationGroups.System, NotificationSeverity.Warning, false, InApp, ScopeProject),
        new(NotificationEventTypes.IndexingWatchFailed, NotificationGroups.System, NotificationSeverity.Warning, false, InApp, ScopeProject),
        // Resources (raised by the monitoring alert thresholds)
        new(NotificationEventTypes.CpuHigh, NotificationGroups.Resources, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.MemoryHigh, NotificationGroups.Resources, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.DiskLow, NotificationGroups.Resources, NotificationSeverity.Warning, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.DiskBusy, NotificationGroups.Resources, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.NetworkErrors, NotificationGroups.Resources, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.GpuMemoryHigh, NotificationGroups.Resources, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.TemperatureHigh, NotificationGroups.Resources, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        // Usage
        new(NotificationEventTypes.ApiErrorSpike, NotificationGroups.Usage, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.McpAuthFailures, NotificationGroups.Usage, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.RateLimited, NotificationGroups.Usage, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        // AI models
        new(NotificationEventTypes.EmbeddingUnavailable, NotificationGroups.AiModels, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.EmbeddingPaused, NotificationGroups.AiModels, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.EmbeddingResumed, NotificationGroups.AiModels, NotificationSeverity.Info, true, InApp, ScopeSystem),
        new(NotificationEventTypes.EmbeddingVectorsDrifted, NotificationGroups.AiModels, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.EmbeddingDecisionNeeded, NotificationGroups.AiModels, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.AiModelLoaded, NotificationGroups.AiModels, NotificationSeverity.Info, true, [], ScopeSystem),
        new(NotificationEventTypes.AiModelUnloaded, NotificationGroups.AiModels, NotificationSeverity.Info, true, [], ScopeSystem),
        new(NotificationEventTypes.AiModelLoadFailed, NotificationGroups.AiModels, NotificationSeverity.Warning, true, InApp, ScopeSystem),
        new(NotificationEventTypes.AiModelOutOfMemory, NotificationGroups.AiModels, NotificationSeverity.Critical, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.AiModelEnergySaveUnload, NotificationGroups.AiModels, NotificationSeverity.Info, true, [], ScopeSystem),
        new(NotificationEventTypes.AiModelDownloadFinished, NotificationGroups.AiModels, NotificationSeverity.Info, true, InApp, ScopeUser),
        new(NotificationEventTypes.AiModelDownloadFailed, NotificationGroups.AiModels, NotificationSeverity.Warning, true, InApp, ScopeUser),
        // Updates (from the opt-in update check)
        new(NotificationEventTypes.UpdateAvailable, NotificationGroups.Updates, NotificationSeverity.Info, true, InAppEmail, ScopeSystem),
        // Plugin licenses
        new(NotificationEventTypes.PluginLicenseExpiring, NotificationGroups.Licenses, NotificationSeverity.Warning, true, InAppEmail, ScopeSystem),
        new(NotificationEventTypes.PluginLicenseProblem, NotificationGroups.Licenses, NotificationSeverity.Critical, true, InAppEmail, ScopeSystem),
        // New plugins in the ContextIndex Cloud store (GET /api/v1/catalog/new; only with the release switch on)
        new(NotificationEventTypes.PluginNew, NotificationGroups.Updates, NotificationSeverity.Info, true, InApp, ScopeSystem, Commerce: true),
        // Security
        new(NotificationEventTypes.SignInLockout, NotificationGroups.Security, NotificationSeverity.Warning, true, InAppEmail, ScopeUser),
        new(NotificationEventTypes.ApiKeyCreated, NotificationGroups.Security, NotificationSeverity.Info, true, InApp, ScopeUser),
        new(NotificationEventTypes.AdminChange, NotificationGroups.Security, NotificationSeverity.Info, true, InApp, ScopeSystem),
    ];

    private static readonly Dictionary<string, NotificationTypeDefinition> ById = All.ToDictionary(t => t.Id, StringComparer.Ordinal);

    public static NotificationTypeDefinition? Find(string? id) => id is not null && ById.TryGetValue(id, out var type) ? type : null;

    /// <summary>The types listed in the settings of this installation (all of them when <paramref name="availability"/> is null).</summary>
    public static IEnumerable<NotificationTypeDefinition> Offered(NotificationTypeAvailability? availability) =>
        availability is null ? All : All.Where(availability.Offers);
}
