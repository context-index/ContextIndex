// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;

namespace ContextIndex.Core.Notifications;

/// <summary>
/// Notifications of the AI model runtime (local chat models and their downloads). The model runtime calls these methods; they
/// build the events and hand them to <see cref="INotificationPublisher"/> (never throwing). Pass short, user-safe texts only: model
/// ids or display names, device names ("CPU", "Vulkan: NVIDIA RTX 4060") and reasons without file paths, prompts or secrets.
/// </summary>
public interface IAiModelNotifications
{
    /// <summary>A model was loaded into memory (info).</summary>
    Task ModelLoadedAsync(string model, string device, CancellationToken cancellationToken = default);

    /// <summary>A model was unloaded on request or because another model replaced it (info).</summary>
    Task ModelUnloadedAsync(string model, string? reason = null, CancellationToken cancellationToken = default);

    /// <summary>Loading a model failed (warning).</summary>
    Task ModelLoadFailedAsync(string model, string reason, CancellationToken cancellationToken = default);

    /// <summary>A model did not fit into the memory of its device (critical). Byte counts are optional.</summary>
    Task OutOfMemoryAsync(string model, string device, long? requiredBytes = null, long? availableBytes = null, CancellationToken cancellationToken = default);

    /// <summary>An idle model was unloaded to save energy and memory (info).</summary>
    Task EnergySaveUnloadAsync(string model, TimeSpan idle, CancellationToken cancellationToken = default);

    /// <summary>A model download finished and was verified (info). <paramref name="userId"/>: who started it (also notified when allowed).</summary>
    Task DownloadFinishedAsync(string model, long bytes, string? userId = null, CancellationToken cancellationToken = default);

    /// <summary>A model download failed (warning). <paramref name="userId"/>: who started it (also notified when allowed).</summary>
    Task DownloadFailedAsync(string model, string reason, string? userId = null, CancellationToken cancellationToken = default);

    // Embedding model downloads: the same events, linking to the embedding models page (/admin/models) instead of the chat models.

    /// <summary>An embedding model download finished and was verified (info); the event links to the embedding models.</summary>
    Task EmbeddingDownloadFinishedAsync(string model, long bytes, string? userId = null, CancellationToken cancellationToken = default) =>
        DownloadFinishedAsync(model, bytes, userId, cancellationToken);

    /// <summary>An embedding model download failed (warning); the event links to the embedding models.</summary>
    Task EmbeddingDownloadFailedAsync(string model, string reason, string? userId = null, CancellationToken cancellationToken = default) =>
        DownloadFailedAsync(model, reason, userId, cancellationToken);

    // Instance-aware variants: the model runtime notifies per instance of a model ("0" is the only instance in the core; placement plugins
    // may create replicas). The event carries the instance id (NotificationEvent.Data["instance"]). The defaults send the model-level event.

    /// <summary>An instance of a model was loaded (info).</summary>
    Task InstanceLoadedAsync(string model, string instanceId, string device, CancellationToken cancellationToken = default) =>
        ModelLoadedAsync(model, device, cancellationToken);

    /// <summary>An instance of a model was unloaded (info).</summary>
    Task InstanceUnloadedAsync(string model, string instanceId, string? reason, CancellationToken cancellationToken = default) =>
        ModelUnloadedAsync(model, reason, cancellationToken);

    /// <summary>Loading an instance of a model failed (warning).</summary>
    Task InstanceLoadFailedAsync(string model, string instanceId, string reason, CancellationToken cancellationToken = default) =>
        ModelLoadFailedAsync(model, reason, cancellationToken);

    /// <summary>Energy saving unloaded an instance of an idle model (info).</summary>
    Task InstanceEnergySaveUnloadAsync(string model, string instanceId, TimeSpan idle, CancellationToken cancellationToken = default) =>
        EnergySaveUnloadAsync(model, idle, cancellationToken);
}

/// <summary>Builds the AI model events (docs/NOTIFICATIONS.md#ai-models).</summary>
public sealed class AiModelNotifications(INotificationPublisher publisher) : IAiModelNotifications
{
    /// <summary>The chat models (local AI models) page.</summary>
    public const string Link = "/admin/ai-models";

    /// <summary>The embedding models page: where embedding model downloads are shown and retried.</summary>
    public const string EmbeddingLink = "/admin/models";

    public Task ModelLoadedAsync(string model, string device, CancellationToken cancellationToken = default) =>
        InstanceLoadedCoreAsync(model, null, device, cancellationToken);

    public Task ModelUnloadedAsync(string model, string? reason = null, CancellationToken cancellationToken = default) =>
        InstanceUnloadedCoreAsync(model, null, reason, cancellationToken);

    public Task ModelLoadFailedAsync(string model, string reason, CancellationToken cancellationToken = default) =>
        InstanceLoadFailedCoreAsync(model, null, reason, cancellationToken);

    public Task InstanceLoadedAsync(string model, string instanceId, string device, CancellationToken cancellationToken = default) =>
        InstanceLoadedCoreAsync(model, instanceId, device, cancellationToken);

    public Task InstanceUnloadedAsync(string model, string instanceId, string? reason, CancellationToken cancellationToken = default) =>
        InstanceUnloadedCoreAsync(model, instanceId, reason, cancellationToken);

    public Task InstanceLoadFailedAsync(string model, string instanceId, string reason, CancellationToken cancellationToken = default) =>
        InstanceLoadFailedCoreAsync(model, instanceId, reason, cancellationToken);

    public Task InstanceEnergySaveUnloadAsync(string model, string instanceId, TimeSpan idle, CancellationToken cancellationToken = default) =>
        EnergySaveCoreAsync(model, instanceId, idle, cancellationToken);

    private Task InstanceLoadedCoreAsync(string model, string? instance, string device, CancellationToken cancellationToken) =>
        PublishAsync(NotificationEventTypes.AiModelLoaded, NotificationSeverity.Info, $"AI model {Short(model)} loaded",
            $"The model runs on {Short(device)}{Of(instance)}.", [Short(model), Short(device)], model, null, cancellationToken, instance);

    private Task InstanceUnloadedCoreAsync(string model, string? instance, string? reason, CancellationToken cancellationToken) =>
        PublishAsync(NotificationEventTypes.AiModelUnloaded, NotificationSeverity.Info, $"AI model {Short(model)} unloaded",
            (string.IsNullOrWhiteSpace(reason) ? "The model was removed from memory." : Short(reason)) + Suffix(instance), [Short(model), Short(reason ?? "")], model, null,
            cancellationToken, instance);

    private Task InstanceLoadFailedCoreAsync(string model, string? instance, string reason, CancellationToken cancellationToken) =>
        PublishAsync(NotificationEventTypes.AiModelLoadFailed, NotificationSeverity.Warning, $"AI model {Short(model)} could not be loaded",
            Short(reason) + Suffix(instance), [Short(model), Short(reason)], model, null, cancellationToken, instance);

    public Task OutOfMemoryAsync(string model, string device, long? requiredBytes = null, long? availableBytes = null, CancellationToken cancellationToken = default)
    {
        var detail = requiredBytes is { } required && availableBytes is { } available
            ? string.Create(CultureInfo.InvariantCulture, $"{required / 1_073_741_824.0:0.#} GB needed, {available / 1_073_741_824.0:0.#} GB free")
            : "";
        return PublishAsync(NotificationEventTypes.AiModelOutOfMemory, NotificationSeverity.Critical, $"Not enough memory for AI model {Short(model)}",
            $"{Short(device)} has not enough free memory for the model. {detail}".Trim(), [Short(model), Short(device), detail], model, null, cancellationToken);
    }

    public Task EnergySaveUnloadAsync(string model, TimeSpan idle, CancellationToken cancellationToken = default) => EnergySaveCoreAsync(model, null, idle, cancellationToken);

    private Task EnergySaveCoreAsync(string model, string? instance, TimeSpan idle, CancellationToken cancellationToken)
    {
        var minutes = ((int)Math.Round(idle.TotalMinutes)).ToString(CultureInfo.InvariantCulture);
        return PublishAsync(NotificationEventTypes.AiModelEnergySaveUnload, NotificationSeverity.Info, $"AI model {Short(model)} unloaded to save energy",
            $"The model was idle for {minutes} minutes; it is loaded again for the next answer.{Suffix(instance)}", [Short(model), minutes], model, null, cancellationToken, instance);
    }

    public Task DownloadFinishedAsync(string model, long bytes, string? userId = null, CancellationToken cancellationToken = default) =>
        DownloadFinishedCoreAsync(model, bytes, userId, Link, cancellationToken);

    public Task DownloadFailedAsync(string model, string reason, string? userId = null, CancellationToken cancellationToken = default) =>
        DownloadFailedCoreAsync(model, reason, userId, Link, cancellationToken);

    public Task EmbeddingDownloadFinishedAsync(string model, long bytes, string? userId = null, CancellationToken cancellationToken = default) =>
        DownloadFinishedCoreAsync(model, bytes, userId, EmbeddingLink, cancellationToken);

    public Task EmbeddingDownloadFailedAsync(string model, string reason, string? userId = null, CancellationToken cancellationToken = default) =>
        DownloadFailedCoreAsync(model, reason, userId, EmbeddingLink, cancellationToken);

    private Task DownloadFinishedCoreAsync(string model, long bytes, string? userId, string link, CancellationToken cancellationToken)
    {
        var size = string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_073_741_824.0:0.##} GB");
        return PublishAsync(NotificationEventTypes.AiModelDownloadFinished, NotificationSeverity.Info, $"Download of {Short(model)} finished",
            $"{size} downloaded and verified.", [Short(model), size], model, userId, cancellationToken, link: link);
    }

    private Task DownloadFailedCoreAsync(string model, string reason, string? userId, string link, CancellationToken cancellationToken) =>
        PublishAsync(NotificationEventTypes.AiModelDownloadFailed, NotificationSeverity.Warning, $"Download of {Short(model)} failed",
            Short(reason), [Short(model), Short(reason)], model, userId, cancellationToken, link: link);

    private Task PublishAsync(string type, NotificationSeverity severity, string title, string body, string[] arguments, string model, string? userId,
        CancellationToken cancellationToken, string? instance = null, string link = Link) =>
        publisher.PublishAsync(new NotificationEvent
        {
            Type = type, Severity = severity, Title = title, Body = body, Arguments = arguments, Link = link, UserId = userId,
            // The default instance keeps the model's key: one model, one event; replicas of a model are notified each.
            DedupKey = instance is null or "0" ? $"{type}|{model}" : $"{type}|{model}#{instance}",
            Data = instance is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { ["model"] = Short(model), ["instance"] = Short(instance) },
        }, cancellationToken);

    /// <summary>" (instance 1)" for replicas; nothing for the only (default) instance, so the core's texts stay as they are.</summary>
    private static string Of(string? instance) => instance is null or "0" ? "" : $" (instance {Short(instance)})";

    private static string Suffix(string? instance) => instance is null or "0" ? "" : $" Instance {Short(instance)}.";

    /// <summary>Single line, at most 120 characters.</summary>
    private static string Short(string value)
    {
        var line = value.ReplaceLineEndings(" ").Trim();
        return line.Length <= 120 ? line : line[..119] + "…";
    }
}
