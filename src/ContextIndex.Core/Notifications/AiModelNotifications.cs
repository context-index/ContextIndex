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
}

/// <summary>Builds the AI model events (docs/NOTIFICATIONS.md#ai-models).</summary>
public sealed class AiModelNotifications(INotificationPublisher publisher) : IAiModelNotifications
{
    private const string Link = "/admin/ai-models";

    public Task ModelLoadedAsync(string model, string device, CancellationToken cancellationToken = default) =>
        PublishAsync(NotificationEventTypes.AiModelLoaded, NotificationSeverity.Info, $"AI model {Short(model)} loaded",
            $"The model runs on {Short(device)}.", [Short(model), Short(device)], model, null, cancellationToken);

    public Task ModelUnloadedAsync(string model, string? reason = null, CancellationToken cancellationToken = default) =>
        PublishAsync(NotificationEventTypes.AiModelUnloaded, NotificationSeverity.Info, $"AI model {Short(model)} unloaded",
            string.IsNullOrWhiteSpace(reason) ? "The model was removed from memory." : Short(reason), [Short(model), Short(reason ?? "")], model, null, cancellationToken);

    public Task ModelLoadFailedAsync(string model, string reason, CancellationToken cancellationToken = default) =>
        PublishAsync(NotificationEventTypes.AiModelLoadFailed, NotificationSeverity.Warning, $"AI model {Short(model)} could not be loaded",
            Short(reason), [Short(model), Short(reason)], model, null, cancellationToken);

    public Task OutOfMemoryAsync(string model, string device, long? requiredBytes = null, long? availableBytes = null, CancellationToken cancellationToken = default)
    {
        var detail = requiredBytes is { } required && availableBytes is { } available
            ? string.Create(CultureInfo.InvariantCulture, $"{required / 1_073_741_824.0:0.#} GB needed, {available / 1_073_741_824.0:0.#} GB free")
            : "";
        return PublishAsync(NotificationEventTypes.AiModelOutOfMemory, NotificationSeverity.Critical, $"Not enough memory for AI model {Short(model)}",
            $"{Short(device)} has not enough free memory for the model. {detail}".Trim(), [Short(model), Short(device), detail], model, null, cancellationToken);
    }

    public Task EnergySaveUnloadAsync(string model, TimeSpan idle, CancellationToken cancellationToken = default)
    {
        var minutes = ((int)Math.Round(idle.TotalMinutes)).ToString(CultureInfo.InvariantCulture);
        return PublishAsync(NotificationEventTypes.AiModelEnergySaveUnload, NotificationSeverity.Info, $"AI model {Short(model)} unloaded to save energy",
            $"The model was idle for {minutes} minutes; it is loaded again for the next answer.", [Short(model), minutes], model, null, cancellationToken);
    }

    public Task DownloadFinishedAsync(string model, long bytes, string? userId = null, CancellationToken cancellationToken = default)
    {
        var size = string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_073_741_824.0:0.##} GB");
        return PublishAsync(NotificationEventTypes.AiModelDownloadFinished, NotificationSeverity.Info, $"Download of {Short(model)} finished",
            $"{size} downloaded and verified.", [Short(model), size], model, userId, cancellationToken);
    }

    public Task DownloadFailedAsync(string model, string reason, string? userId = null, CancellationToken cancellationToken = default) =>
        PublishAsync(NotificationEventTypes.AiModelDownloadFailed, NotificationSeverity.Warning, $"Download of {Short(model)} failed",
            Short(reason), [Short(model), Short(reason)], model, userId, cancellationToken);

    private Task PublishAsync(string type, NotificationSeverity severity, string title, string body, string[] arguments, string model, string? userId,
        CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationEvent
        {
            Type = type, Severity = severity, Title = title, Body = body, Arguments = arguments, Link = Link, UserId = userId,
            DedupKey = $"{type}|{model}",
        }, cancellationToken);

    /// <summary>Single line, at most 120 characters.</summary>
    private static string Short(string value)
    {
        var line = value.ReplaceLineEndings(" ").Trim();
        return line.Length <= 120 ? line : line[..119] + "…";
    }
}
