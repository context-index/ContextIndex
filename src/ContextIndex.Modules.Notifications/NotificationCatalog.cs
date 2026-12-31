// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
    /// <summary>The notification types of plugins (extension point notification-types) that name no other group.</summary>
    public const string Plugins = "plugins";

    public static readonly IReadOnlyList<string> All = [System, Resources, Usage, AiModels, Updates, Licenses, Security, Plugins];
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
    IReadOnlyList<string> DefaultChannels, string Scope, bool Commerce = false)
{
    /// <summary>A type of a plugin (extension point notification-types, plugin API 1.6): its plugin id; null for the built-in types.</summary>
    public string? PluginId { get; init; }

    /// <summary>The plugin's name (plugin types).</summary>
    public string? PluginName { get; init; }

    /// <summary>The plugin's English name and description of the type (plugin types; the built-in types have resources).</summary>
    public string? Name { get; init; }

    public string? Description { get; init; }

    /// <summary>The plugin's names and descriptions in other languages: culture → (name, description).</summary>
    public IReadOnlyDictionary<string, NotificationText>? Translations { get; init; }

    /// <summary>The name and description in a UI culture ("pt-PT" falls back to "pt", then English).</summary>
    public (string Name, string? Description) TextFor(string? culture)
    {
        if (Translations is { Count: > 0 } texts && culture is { Length: > 0 })
        {
            if (texts.TryGetValue(culture, out var exact)) return (exact.Title, exact.Body);
            var language = culture.Split('-')[0];
            if (texts.TryGetValue(language, out var neutral)) return (neutral.Title, neutral.Body);
        }
        return (Name ?? Id, Description);
    }
}

/// <summary>Why a plugin's notification type is not offered now (<see cref="PluginNotificationTypeState.Reason"/>).</summary>
public static class PluginNotificationUnavailable
{
    /// <summary>The plugin's licence or trial does not allow it now (expired, missing, ...): renew the licence or start a trial.</summary>
    public const string Licence = "licence";

    /// <summary>The plugin is installed but its notification types are not switched on (Administration → Plugins → Extension points).</summary>
    public const string NotSelected = "not-selected";

    /// <summary>The plugin is not installed, not approved or switched off.</summary>
    public const string NotInstalled = "not-installed";
}

/// <summary>A plugin's notification type and whether it is usable now.</summary>
/// <param name="Usable">The plugin is usable (free, in trial, or licensed): the type is listed, can be subscribed and is delivered.</param>
/// <param name="Reason">Why not (<see cref="PluginNotificationUnavailable"/>), else null.</param>
/// <param name="Detail">The English explanation (e.g. "The plugin's licence is expired."), else null.</param>
public sealed record PluginNotificationTypeState(NotificationTypeDefinition Type, bool Usable, string? Reason = null, string? Detail = null);

/// <summary>The notification types of plugins the host knows (the usable ones and the remembered ones of plugins that are not usable now).</summary>
public interface IPluginNotificationTypeSource
{
    IReadOnlyList<PluginNotificationTypeState> Types();
}

/// <summary>
/// Which optional event types this installation offers in the settings (the ContextIndex Cloud types only with the release switch on).
/// Hidden types keep their stored settings; they are just not listed.
/// </summary>
public sealed record NotificationTypeAvailability(bool Commerce)
{
    /// <summary>The notification types of plugins (plugin API 1.6), or null without plugin support (tests, other hosts).</summary>
    public IPluginNotificationTypeSource? Plugins { get; init; }

    public bool Offers(NotificationTypeDefinition type) => !type.Commerce || Commerce;

    /// <summary>The plugin types with their state (empty without plugins).</summary>
    public IReadOnlyList<PluginNotificationTypeState> PluginTypes()
    {
        try { return Plugins?.Types() ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    /// <summary>A built-in or plugin type by id (plugin types also while their plugin is not usable), or null.</summary>
    public NotificationTypeDefinition? Find(string? id) => NotificationCatalog.Find(id) ?? StateOf(id)?.Type;

    /// <summary>The state of a plugin type, or null (a built-in or unknown type).</summary>
    public PluginNotificationTypeState? StateOf(string? id) =>
        id is null || !NotificationCatalog.IsPluginType(id) ? null : PluginTypes().FirstOrDefault(t => t.Type.Id == id);

    /// <summary>A type that is delivered now: a built-in type, or a plugin type of a usable plugin.</summary>
    public NotificationTypeDefinition? FindDeliverable(string? id) =>
        NotificationCatalog.Find(id) ?? (StateOf(id) is { Usable: true } state ? state.Type : null);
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
        // An announced licensing change of an installed free plugin (catalog licensingChangesAt of the ContextIndex Cloud; in-app only: the cloud
        // e-mails the linked accounts itself)
        new(NotificationEventTypes.PluginLicensingChange, NotificationGroups.Licenses, NotificationSeverity.Info, true, InApp, ScopeSystem, Commerce: true),
        // New plugins in the ContextIndex Cloud store (GET /api/v1/catalog/new; only with the release switch on)
        new(NotificationEventTypes.PluginNew, NotificationGroups.Updates, NotificationSeverity.Info, true, InApp, ScopeSystem, Commerce: true),
        // Free licences without the free-licence statement (after an update from 0.9.0-beta.5; once per licence-terms version)
        new(NotificationEventTypes.FreeLicenseStatementMissing, NotificationGroups.Licenses, NotificationSeverity.Warning, true, InApp, ScopeSystem, Commerce: true),
        // Security
        new(NotificationEventTypes.SignInLockout, NotificationGroups.Security, NotificationSeverity.Warning, true, InAppEmail, ScopeUser),
        new(NotificationEventTypes.ApiKeyCreated, NotificationGroups.Security, NotificationSeverity.Info, true, InApp, ScopeUser),
        new(NotificationEventTypes.ApiKeyRotated, NotificationGroups.Security, NotificationSeverity.Info, true, InApp, ScopeUser),
        new(NotificationEventTypes.AdminChange, NotificationGroups.Security, NotificationSeverity.Info, true, InApp, ScopeSystem),
        // Client agent (once per installation: the feature exists and is off)
        new(NotificationEventTypes.ClientAgentAvailable, NotificationGroups.System, NotificationSeverity.Info, true, InApp, ScopeSystem),
        // Client agent: a new device of the user (its owner)
        new(NotificationEventTypes.ClientAgentDeviceEnrolled, NotificationGroups.Security, NotificationSeverity.Info, true, InApp, ScopeUser),
        // Client agent: owner notifications and diagnostics (the owner, and the administrators unless the event names a personal project)
        new(NotificationEventTypes.ClientAgentDeviceStale, NotificationGroups.System, NotificationSeverity.Warning, false, InApp, ScopeUser),
        new(NotificationEventTypes.ClientAgentQuotaWarning, NotificationGroups.Usage, NotificationSeverity.Warning, false, InApp, ScopeUser),
        new(NotificationEventTypes.ClientAgentQuotaExceeded, NotificationGroups.Usage, NotificationSeverity.Warning, false, InAppEmail, ScopeUser),
        new(NotificationEventTypes.ClientAgentSyncFailed, NotificationGroups.System, NotificationSeverity.Warning, false, InApp, ScopeUser),
        new(NotificationEventTypes.ClientAgentRevokedDeviceCalling, NotificationGroups.System, NotificationSeverity.Warning, false, InApp, ScopeUser),
        new(NotificationEventTypes.ClientAgentTokenReuse, NotificationGroups.Security, NotificationSeverity.Critical, true, InAppEmail, ScopeUser),
    ];

    private static readonly Dictionary<string, NotificationTypeDefinition> ById = All.ToDictionary(t => t.Id, StringComparer.Ordinal);

    public static NotificationTypeDefinition? Find(string? id) => id is not null && ById.TryGetValue(id, out var type) ? type : null;

    /// <summary>The prefix of the plugins' type ids: <c>plugins.&lt;plugin id&gt;.&lt;type id&gt;</c>.</summary>
    public const string PluginPrefix = "plugins.";

    /// <summary>The id of a plugin's type.</summary>
    public static string PluginTypeId(string pluginId, string typeId) => PluginPrefix + pluginId + "." + typeId;

    /// <summary>Whether an id has the form of a plugin type (its settings are kept while the plugin is missing).</summary>
    public static bool IsPluginType(string? id) =>
        id is { Length: > 9 and <= 200 } && id.StartsWith(PluginPrefix, StringComparison.Ordinal)
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '_') && !id.Contains("..", StringComparison.Ordinal) && !id.EndsWith('.');

    /// <summary>
    /// The types listed in the settings of this installation (all built-in ones when <paramref name="availability"/> is null), then the plugin
    /// types the host knows - the usable ones and those of plugins that are not usable now (shown as unavailable, never delivered).
    /// </summary>
    public static IEnumerable<NotificationTypeDefinition> Offered(NotificationTypeAvailability? availability) =>
        availability is null ? All : All.Where(availability.Offers).Concat(availability.PluginTypes().Select(t => t.Type));
}
