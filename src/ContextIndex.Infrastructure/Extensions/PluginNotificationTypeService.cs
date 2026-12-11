// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The plugin notification types the host has seen (document <c>extension-points.notification-types</c>): type id → its last definition and
/// whether it was usable. Kept when the plugin stops being usable or is removed, so that the settings can still name the type, say why it is
/// unavailable and keep every stored choice for the day the plugin is usable again.
/// </summary>
public sealed class PluginNotificationTypesDocument
{
    public Dictionary<string, KnownPluginNotificationType> Types { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>A remembered plugin notification type.</summary>
public sealed class KnownPluginNotificationType
{
    public string PluginId { get; set; } = "";
    public string PluginName { get; set; } = "";
    public string TypeId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Group { get; set; } = NotificationGroups.Plugins;
    public string Severity { get; set; } = NotificationSeverities.Info;
    public bool AdministratorsOnly { get; set; } = true;
    public List<string> Channels { get; set; } = [];
    public Dictionary<string, NotificationText>? Translations { get; set; }
    public bool Usable { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset LastSeen { get; set; }
}

/// <summary>
/// The host side of the extension point <c>notification-types</c> (plugin API 1.6): the notification types of the selected, usable plugins
/// (checked: ids, groups, channels, severities, plain texts) and the remembered types of plugins that are not usable now, with the reason
/// (<see cref="IPluginNotificationTypeSource"/>, read by <see cref="NotificationTypeAvailability"/>). Hands every provider its sender
/// (<see cref="IPluginNotifications"/>) that refuses everything while the plugin is not usable, limits the rate, audits every notification a
/// plugin raises and every change of a type's availability, and counts them in the usage statistics.
/// </summary>
public sealed class PluginNotificationTypeService(IExtensionPointResolver resolver, ExtensionStateStore state, IServiceScopeFactory scopes,
    ILogger<PluginNotificationTypeService> logger, FeatureUsageCounters? usage = null, TimeProvider? time = null) : IPluginNotificationTypeSource
{
    public const string Document = "notification-types";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConditionalWeakTable<object, object> attached = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> rates = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private string? persistedSignature;
    private Task persisting = Task.CompletedTask;

    /// <summary>Why a plugin is not usable (tests replace it): the reason (<see cref="PluginNotificationUnavailable"/>) and the English detail.</summary>
    public Func<string, (string Reason, string Detail)>? Explain { get; set; }

    public IReadOnlyList<PluginNotificationTypeState> Types()
    {
        var now = clock.GetUtcNow();
        var result = new List<PluginNotificationTypeState>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (provider, types) in Active())
        {
            Attach(provider);
            foreach (var type in types)
                if (seen.Add(type.Id)) result.Add(new PluginNotificationTypeState(type, true));
        }
        var known = Known();
        var explained = new Dictionary<string, (string Reason, string Detail)>(StringComparer.Ordinal);
        foreach (var (id, type) in known.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (seen.Contains(id)) continue;
            if (!explained.TryGetValue(type.PluginId, out var why)) explained[type.PluginId] = why = Why(type.PluginId, type.PluginName);
            result.Add(new PluginNotificationTypeState(Definition(type), false, why.Reason, why.Detail));
        }
        Remember(result, now);
        return result.OrderBy(r => r.Type.PluginName, StringComparer.CurrentCulture).ThenBy(r => r.Type.Name, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>Waits until the remembered types are stored (tests).</summary>
    public Task FlushAsync()
    {
        lock (gate) return persisting;
    }

    // ------------------------------------------------------------------------------------------------------------------------------ the plugins

    private List<(ActiveExtension<INotificationTypeProvider> Provider, List<NotificationTypeDefinition> Types)> Active()
    {
        IReadOnlyList<ActiveExtension<INotificationTypeProvider>> providers;
        try { providers = resolver.ResolveAll<INotificationTypeProvider>(PluginExtensionPoints.NotificationTypes); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The notification-types contributions could not be resolved");
            return [];
        }
        var list = new List<(ActiveExtension<INotificationTypeProvider>, List<NotificationTypeDefinition>)>();
        foreach (var provider in providers)
        {
            IReadOnlyList<PluginNotificationType>? types;
            try { types = provider.Extension.GetNotificationTypes(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                resolver.ReportFallback(PluginExtensionPoints.NotificationTypes, provider.Key, "GetNotificationTypes: " + ex.GetType().Name);
                continue;
            }
            var definitions = (types ?? []).Select(t => Check(provider.PluginId, provider.PluginName ?? provider.PluginId, t)).OfType<NotificationTypeDefinition>()
                .DistinctBy(t => t.Id, StringComparer.Ordinal).Take(PluginNotificationLimits.MaxTypes).ToList();
            list.Add((provider, definitions));
        }
        return list;
    }

    /// <summary>A plugin's type as the host shows it: a valid id, a known group, valid channels and severity, plain and shortened texts; null: left out.</summary>
    internal static NotificationTypeDefinition? Check(string pluginId, string pluginName, PluginNotificationType? type)
    {
        if (type is null || !PluginNotificationLimits.IsValidTypeId(type.Id) || string.IsNullOrWhiteSpace(type.Name)) return null;
        var id = NotificationCatalog.PluginTypeId(pluginId, type.Id);
        if (!NotificationCatalog.IsPluginType(id)) return null;
        var group = NotificationGroups.All.Contains(type.Group ?? "") ? type.Group! : NotificationGroups.Plugins;
        var channels = (type.DefaultChannels ?? []).Where(NotificationChannels.IsValid).Distinct(StringComparer.Ordinal).ToList();
        var translations = type.Translations?.Where(t => t.Key is { Length: >= 2 and <= 16 } && t.Value is not null && !string.IsNullOrWhiteSpace(t.Value.Title)).Take(20)
            .ToDictionary(t => t.Key, t => new NotificationText(Short(t.Value.Title, 80), Short(t.Value.Body ?? "", 300)), StringComparer.OrdinalIgnoreCase);
        return new NotificationTypeDefinition(id, group, NotificationSeverities.Parse(type.Severity), type.AdministratorsOnly, channels, NotificationCatalog.ScopeSystem)
        {
            PluginId = pluginId, PluginName = Short(pluginName, 120), Name = Short(type.Name, 80),
            Description = string.IsNullOrWhiteSpace(type.Description) ? null : Short(type.Description, 300),
            Translations = translations is { Count: > 0 } ? translations : null,
        };
    }

    private static NotificationTypeDefinition Definition(KnownPluginNotificationType type) =>
        new(NotificationCatalog.PluginTypeId(type.PluginId, type.TypeId), NotificationGroups.All.Contains(type.Group) ? type.Group : NotificationGroups.Plugins,
            NotificationSeverities.Parse(type.Severity), type.AdministratorsOnly, type.Channels.Where(NotificationChannels.IsValid).ToList(), NotificationCatalog.ScopeSystem)
        {
            PluginId = type.PluginId, PluginName = type.PluginName, Name = type.Name, Description = type.Description, Translations = type.Translations,
        };

    private Dictionary<string, KnownPluginNotificationType> Known()
    {
        try { return state.GetCached<PluginNotificationTypesDocument>(Document).Types; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The remembered plugin notification types could not be read");
            return new Dictionary<string, KnownPluginNotificationType>(StringComparer.Ordinal);
        }
    }

    /// <summary>Why a remembered type's plugin is not usable now: its licence, its selection or its absence.</summary>
    private (string Reason, string Detail) Why(string pluginId, string pluginName)
    {
        if (Explain is { } explain) return explain(pluginId);
        try
        {
            using var scope = scopes.CreateScope();
            var runtime = scope.ServiceProvider.GetService<PluginRuntime>();
            var host = scope.ServiceProvider.GetService<ExtensionPointHost>();
            var contributions = runtime?.ExtensionContributions.Where(c => c.Point == PluginExtensionPoints.NotificationTypes && c.PluginId == pluginId).ToList() ?? [];
            if (contributions.Count == 0)
                return (PluginNotificationUnavailable.NotInstalled, $"The plugin {pluginName} is not installed, not approved or switched off.");
            if (host is not null && contributions.Select(host.LicenseProblem).FirstOrDefault(p => p is not null) is { } problem)
                return (PluginNotificationUnavailable.Licence, problem);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The state of plugin {Plugin} could not be read", pluginId);
        }
        return (PluginNotificationUnavailable.NotSelected,
            $"The notification types of the plugin {pluginName} are not switched on (Administration → Plugins → Extension points → notification-types).");
    }

    /// <summary>Stores the types and their availability when they changed; audits and counts every change.</summary>
    private void Remember(IReadOnlyList<PluginNotificationTypeState> types, DateTimeOffset now)
    {
        var signature = string.Join("\n", types.OrderBy(t => t.Type.Id, StringComparer.Ordinal)
            .Select(t => $"{t.Type.Id}|{t.Usable}|{t.Reason}|{t.Type.Name}|{t.Type.Description}|{t.Type.Group}|{t.Type.AdministratorsOnly}|{string.Join(",", t.Type.DefaultChannels)}|{t.Type.TypicalSeverity}|{t.Type.Translations?.Count}"));
        lock (gate)
        {
            if (signature == persistedSignature) return;
            persistedSignature = signature;
            var previous = persisting;
            persisting = Task.Run(async () =>
            {
                await previous;
                await PersistAsync(types, now);
            });
        }
    }

    private async Task PersistAsync(IReadOnlyList<PluginNotificationTypeState> types, DateTimeOffset now)
    {
        var changes = new List<(string Id, string Action, string Details, string Meter)>();
        try
        {
            await state.UpdateAsync<PluginNotificationTypesDocument>(Document, "system", document =>
            {
                foreach (var type in types)
                {
                    var known = document.Types.GetValueOrDefault(type.Type.Id);
                    if (known is null)
                    {
                        if (!type.Usable) continue;
                        changes.Add((type.Type.Id, "notification-type.registered", $"plugin: {type.Type.PluginId}; name: {type.Type.Name}; " +
                            $"group: {type.Type.Group}; administrators only: {(type.Type.AdministratorsOnly ? "yes" : "no")}; channels: {string.Join(", ", type.Type.DefaultChannels)}",
                            "notifications.plugin-type.registered"));
                        document.Types[type.Type.Id] = known = new KnownPluginNotificationType { Usable = true };
                    }
                    else if (known.Usable != type.Usable || (!type.Usable && known.Reason != type.Reason))
                    {
                        changes.Add((type.Type.Id, "notification-type.availability-changed",
                            AuditChanges.Change("available", known.Usable ? "yes" : "no (" + known.Reason + ")", type.Usable ? "yes" : "no (" + type.Reason + ")")
                            + (type.Detail is { } detail ? "; " + detail : ""),
                            type.Usable ? "notifications.plugin-type.available" : "notifications.plugin-type.unavailable." + type.Reason));
                    }
                    if (type.Usable)
                    {
                        var d = type.Type;
                        known.PluginId = d.PluginId!;
                        known.PluginName = d.PluginName ?? d.PluginId!;
                        known.TypeId = d.Id[(NotificationCatalog.PluginPrefix.Length + d.PluginId!.Length + 1)..];
                        known.Name = d.Name ?? d.Id;
                        known.Description = d.Description;
                        known.Group = d.Group;
                        known.Severity = d.TypicalSeverity.ToId();
                        known.AdministratorsOnly = d.AdministratorsOnly;
                        known.Channels = [.. d.DefaultChannels];
                        known.Translations = d.Translations?.ToDictionary(t => t.Key, t => t.Value, StringComparer.OrdinalIgnoreCase);
                        known.LastSeen = now;
                    }
                    known.Usable = type.Usable;
                    known.Reason = type.Usable ? null : type.Reason;
                }
                return document;
            }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The plugin notification types could not be stored");
            lock (gate) persistedSignature = null;
            return;
        }
        foreach (var (id, action, details, meter) in changes)
        {
            usage?.Count(FeatureUsageKeys.Feature, meter);
            await AuditAsync("system", null, action, id, true, details);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------ raising

    private void Attach(ActiveExtension<INotificationTypeProvider> provider)
    {
        if (attached.TryGetValue(provider.Extension, out _)) return;
        try
        {
            provider.Extension.AttachNotifications(new Sender(this, provider.PluginId, provider.Key));
            attached.AddOrUpdate(provider.Extension, provider.Key);
            usage?.Count(FeatureUsageKeys.Feature, "notifications.plugin-types." + ExtensionUsageMeter.Party(provider.PluginId));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.NotificationTypes, provider.Key, "Attaching the notifications failed: " + ex.GetType().Name);
        }
    }

    /// <summary>Raises a notification of a plugin: its own type, its plugin usable, within the rate; then published, audited and counted.</summary>
    internal async Task<PluginNotificationResult> RaiseAsync(string pluginId, PluginNotification? notification, CancellationToken cancellationToken)
    {
        if (notification is null || !PluginNotificationLimits.IsValidTypeId(notification.TypeId) || string.IsNullOrWhiteSpace(notification.Title))
            return Refuse(pluginId, null, PluginNotificationResult.Invalid);
        var id = NotificationCatalog.PluginTypeId(pluginId, notification.TypeId);
        var current = Types().FirstOrDefault(t => t.Type.Id == id);
        if (current is null) return await RefuseAudited(pluginId, id, PluginNotificationResult.UnknownType, "The plugin declares no notification type with this id.");
        if (!current.Usable) return await RefuseAudited(pluginId, id, PluginNotificationResult.NotUsable, current.Detail ?? "The plugin is not usable now.");
        var now = clock.GetUtcNow();
        var window = rates.GetOrAdd(pluginId, _ => new ConcurrentQueue<DateTimeOffset>());
        while (window.TryPeek(out var oldest) && now - oldest > TimeSpan.FromMinutes(1)) window.TryDequeue(out _);
        if (window.Count >= PluginNotificationLimits.MaxPerMinute) return Refuse(pluginId, id, PluginNotificationResult.RateLimited);
        window.Enqueue(now);

        var severity = NotificationSeverities.Parse(notification.Severity);
        var translations = notification.Translations?.Where(t => t.Key is { Length: >= 2 and <= 16 } && t.Value is not null && !string.IsNullOrWhiteSpace(t.Value.Title)).Take(20)
            .ToDictionary(t => t.Key, t => new NotificationText(Short(t.Value.Title, PluginNotificationLimits.MaxTitle), Multiline(t.Value.Body ?? "", PluginNotificationLimits.MaxBody)),
                StringComparer.OrdinalIgnoreCase);
        var link = notification.Link is { } l && UiContributionService.SafeHref(l) is { } safe && safe.StartsWith('/') ? safe : null;
        var notificationEvent = new NotificationEvent
        {
            Type = id, Severity = severity, Title = Short(notification.Title, PluginNotificationLimits.MaxTitle),
            Body = Multiline(notification.Body ?? "", PluginNotificationLimits.MaxBody), Link = link,
            ProjectId = string.IsNullOrWhiteSpace(notification.ProjectId) ? null : Short(notification.ProjectId, 64),
            UserId = string.IsNullOrWhiteSpace(notification.UserId) ? null : Short(notification.UserId, 64),
            DedupKey = string.IsNullOrWhiteSpace(notification.DedupKey) ? null : id + "|" + Short(notification.DedupKey, 200),
            Translations = translations is { Count: > 0 } ? translations : null,
            Data = new Dictionary<string, string>(StringComparer.Ordinal) { ["plugin"] = pluginId },
        };
        using (var scope = scopes.CreateScope())
        {
            if (scope.ServiceProvider.GetService<INotificationPublisher>() is { } publisher) await publisher.PublishAsync(notificationEvent, cancellationToken);
        }
        await AuditAsync("plugin:" + pluginId, null, "plugin.notification-raised", id, true,
            $"severity: {severity.ToId()}" + (notificationEvent.ProjectId is { } p ? "; project: " + p : "") + (notificationEvent.UserId is { } u ? "; user: " + u : "")
            + "; title: " + Short(notificationEvent.Title, 120));
        usage?.Count(FeatureUsageKeys.Feature, "notifications.plugin-type.raised");
        usage?.Count(FeatureUsageKeys.Feature, "notifications.plugin-type.raised." + severity.ToId());
        return PluginNotificationResult.Delivered;
    }

    private PluginNotificationResult Refuse(string pluginId, string? id, string reason)
    {
        usage?.Count(FeatureUsageKeys.Feature, "notifications.plugin-type.refused." + reason);
        logger.LogDebug("A notification {Type} of plugin {Plugin} was refused: {Reason}", id, pluginId, reason);
        return new PluginNotificationResult(false, reason);
    }

    private async Task<PluginNotificationResult> RefuseAudited(string pluginId, string id, string reason, string detail)
    {
        await AuditAsync("plugin:" + pluginId, null, "plugin.notification-raised", id, false, "refused: " + reason + "; " + detail);
        return Refuse(pluginId, id, reason);
    }

    private async Task AuditAsync(string actor, string? actorId, string action, string target, bool success, string details)
    {
        try
        {
            using var scope = scopes.CreateScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = action, Target = Clip(target, 512), Success = success, Details = Clip(details, 2000),
                    Channel = AuditChannels.System,
                }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Auditing {Action} failed", action);
        }
    }

    private static string Short(string text, int max) => TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(text), max);

    private static string Multiline(string text, int max)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(TopBarIndicatorService.Plain).Where(l => l.Length > 0);
        return TopBarIndicatorService.Ellipsis(string.Join("\n", lines), max);
    }

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;

    /// <summary>The sender a provider gets: bound to its plugin (it can raise only its own types).</summary>
    private sealed class Sender(PluginNotificationTypeService service, string pluginId, string key) : IPluginNotifications
    {
        public string Key => key;

        public Task<PluginNotificationResult> RaiseAsync(PluginNotification notification, CancellationToken cancellationToken) =>
            service.RaiseAsync(pluginId, notification, cancellationToken);
    }
}

/// <summary>
/// Reads the plugins' notification types every 30 seconds (web host): hands new providers their sender at once and notices a plugin that
/// stops or starts being usable (licence, trial, switched off, removed) even while nobody opens the settings, so that the change is audited.
/// </summary>
public sealed class PluginNotificationTypeWatcher(PluginNotificationTypeService service, ILogger<PluginNotificationTypeWatcher> logger)
    : Microsoft.Extensions.Hosting.BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { service.Types(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the plugin notification types failed"); }
            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
