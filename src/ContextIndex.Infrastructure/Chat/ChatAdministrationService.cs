// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Web;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>A catalog model with its local state, as shown on the administration page.</summary>
public sealed record ChatCatalogEntryView
{
    public required ChatCatalogModel Model { get; init; }
    /// <summary>Estimated memory with the configured context length.</summary>
    public long EstimatedMemoryBytes { get; init; }
    /// <summary>Estimated memory with the model's full trained context length (for comparison).</summary>
    public long EstimatedMemoryFullContextBytes { get; init; }
    /// <summary>fits | tight | too-large (compared with the memory available to the process).</summary>
    public required string Compatibility { get; init; }
    public InstalledChatModel? Installed { get; init; }
    public ChatDownloadProgress? Download { get; init; }
    /// <summary>Where the model would run with the current settings and GPU (null: the GPU has not been probed or is off).</summary>
    public GpuPlan? Gpu { get; init; }
}

/// <summary>Everything the Local AI models page shows.</summary>
public sealed record ChatModelsOverview
{
    public required ChatSettings Settings { get; init; }
    public bool AllowedByConfiguration { get; init; } = true;
    /// <summary>Web search may be enabled (<c>ContextIndex:Chat:WebSearchAllowed</c>).</summary>
    public bool WebSearchAllowedByConfiguration { get; init; } = true;
    public bool MirrorConfigured { get; init; }
    public IReadOnlyList<string> AllowedDownloadHosts { get; init; } = [];
    public IReadOnlyList<ChatCatalogEntryView> Catalog { get; init; } = [];
    /// <summary>Installed models that are not catalog models (Hugging Face files, manual copies).</summary>
    public IReadOnlyList<InstalledChatModel> OtherInstalled { get; init; } = [];
    public IReadOnlyList<ChatDownloadProgress> Downloads { get; init; } = [];
    public required ChatRuntimeHealth Health { get; init; }
    public bool HasHuggingFaceToken { get; init; }
    public bool HasOpenAiApiKey { get; init; }
    /// <summary>Folder of the models (administrators only).</summary>
    public required string ModelsDirectory { get; init; }
    public long AvailableMemoryBytes { get; init; }
    public int ProcessorCount { get; init; }
    /// <summary>GPU acceleration of the local runtime: effective (a model is loaded) or planned for the default model.</summary>
    public AccelerationStatus? Acceleration { get; init; }
    /// <summary>The live state of every model the runtime knows (the model lists show it; others are not loaded).</summary>
    public IReadOnlyDictionary<string, ModelLoadState> ModelStates { get; init; } = new Dictionary<string, ModelLoadState>();
    /// <summary>The placement strategies of the active model-placement plugins (the per-model settings offer them).</summary>
    public IReadOnlyList<PlacementStrategyView> PlacementStrategies { get; init; } = [];
}

/// <summary>A plugin's placement strategy as the per-model settings show it: its typed settings fields and the plugin's license state.</summary>
public sealed record PlacementStrategyView
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string PluginId { get; init; }
    public required string PluginName { get; init; }
    public IReadOnlyList<ContextIndex.Core.Plugins.PlacementSettingField> Settings { get; init; } = [];
    /// <summary>The plugin checks a license.</summary>
    public bool Licensed { get; init; }
    /// <summary>The latest license state it reported (<see cref="ContextIndex.Core.Plugins.PluginLicenseStates"/>), null when none.</summary>
    public string? LicenseState { get; init; }
}

/// <summary>An administrator's eject (<c>POST /api/v1/admin/chat/runtime/eject</c>).</summary>
/// <param name="Model">The model reference.</param>
/// <param name="Force">Stop its running answers at once (otherwise it unloads when they are done).</param>
public sealed record EjectModelRequest(string Model, bool Force = false);

/// <summary>One model's own device (<c>PUT /api/v1/admin/chat/models/{ref}/device</c>).</summary>
/// <param name="Device">Null or empty: automatic (the default GPU for all models); <c>cpu</c>; or <c>gpu:&lt;stable id&gt;</c> of a detected GPU.</param>
public sealed record SetModelDeviceRequest(string? Device);

/// <summary>When a model's new device takes effect (<see cref="ModelDeviceResult.Applies"/>).</summary>
public static class ModelDeviceApplies
{
    /// <summary>The model is not loaded with another device: the setting is used at its next load.</summary>
    public const string NextLoad = "next-load";
    /// <summary>The model is loaded and idle with its previous device: Reload applies it now (else it reloads when it is next idle and used).</summary>
    public const string Reload = "reload";
    /// <summary>The model is answering: the running answers finish on the previous device; it applies at the next reload after them.</summary>
    public const string AfterAnswers = "after-answers";
}

/// <summary>The stored device of a model after <c>PUT …/device</c> and when it takes effect.</summary>
public sealed record ModelDeviceResult
{
    public required string Model { get; init; }
    /// <summary>Null (automatic), <c>cpu</c> or <c>gpu:&lt;stable id&gt;</c>.</summary>
    public string? Device { get; init; }
    /// <summary>The pinned GPU's name.</summary>
    public string? DeviceName { get; init; }
    /// <summary>The stored value changed (false: it was already set so).</summary>
    public bool Changed { get; init; }
    /// <summary><see cref="ModelDeviceApplies"/>.</summary>
    public required string Applies { get; init; }
}

/// <summary>Health of the shared runtime and its backends.</summary>
public sealed record ChatRuntimeHealth
{
    public bool Enabled { get; init; }
    public required RuntimeLoad Load { get; init; }
    public IReadOnlyList<BackendStatus> Backends { get; init; } = [];
    public int RunningConversations { get; init; }
}

/// <summary>Saving the settings; enabling remote endpoints needs <see cref="RemoteEndpointsConsent"/>.</summary>
public sealed record SaveChatSettingsRequest
{
    public required ChatSettings Settings { get; init; }
    /// <summary>The administrator confirms that questions and retrieved source excerpts will be sent to endpoints on other machines.</summary>
    public bool RemoteEndpointsConsent { get; init; }
    /// <summary>
    /// The administrator confirms that questions, retrieved source excerpts and the API key travel unencrypted (plain HTTP) to endpoints in the
    /// private network (needed when <see cref="ChatSettings.AllowPrivateNetworkHttp"/> is switched on).
    /// </summary>
    public bool PrivateNetworkHttpConsent { get; init; }
    /// <summary>The administrator confirms that the questions of users who switch on web search are sent to the search provider.</summary>
    public bool WebSearchConsent { get; init; }
    /// <summary>
    /// The second confirmation for turning on or shortening the automatic deletion of conversations (<see cref="ChatSettings.RetentionDays"/>,
    /// <see cref="ChatSettings.NeedsCleanupConfirmation"/>): conversations without activity for that long are deleted permanently every day.
    /// </summary>
    public bool ConfirmConversationCleanup { get; init; }
}

/// <summary>Administration of the chat models and settings (administrators only; callers check the permission, this service re-checks it).</summary>
public sealed class ChatAdministrationService(
    IChatSettingsStore settings,
    IChatSecretStore secrets,
    ChatModelStore store,
    ChatModelDownloadService downloads,
    ChatModelRuntime runtime,
    ChatGenerationRegistry registry,
    HuggingFaceClient huggingFace,
    ContextIndexOptions options,
    IServiceScopeFactory scopes)
{
    public async Task<ChatModelsOverview> GetOverviewAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var current = await settings.GetAsync(cancellationToken);
        var installed = store.List();
        var progress = downloads.List();
        var available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        // The GPU is probed only for an enabled chat with an installed model (else nothing native is touched: the chat is on by default).
        var accelerated = runtime.Backends.OfType<IAcceleratedBackend>().FirstOrDefault();
        AccelerationStatus? acceleration = null;
        if (accelerated is not null)
        {
            try { acceleration = await accelerated.DescribeAccelerationAsync(current, null, options.Chat.Allowed && current.Enabled && installed.Count > 0, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { acceleration = null; }
        }
        var catalog = ChatModelCatalog.Models.Concat(options.Chat.AdditionalCatalog).Select(model =>
        {
            var estimate = ChatModelResources.EstimateBytes(model, Math.Min(current.ContextLength, model.ContextLength));
            return new ChatCatalogEntryView
            {
                Model = model, EstimatedMemoryBytes = estimate, EstimatedMemoryFullContextBytes = ChatModelResources.EstimateBytes(model, model.ContextLength),
                Compatibility = estimate > available ? "too-large" : estimate > available * 0.75 ? "tight" : "fits",
                Installed = installed.FirstOrDefault(i => string.Equals(i.CatalogId, model.Id, StringComparison.OrdinalIgnoreCase))
                            ?? installed.FirstOrDefault(i => i.Id == ChatModelCatalog.SafeId(model.Id)),
                Download = progress.FirstOrDefault(p => p.ModelId == ChatModelCatalog.SafeId(model.Id)),
                Gpu = model.Layers > 0 ? accelerated?.PlanFor(current, ModelShape.Of(model, model.SizeBytes, current.ContextLength)) : null,
            };
        }).ToList();
        var catalogInstalled = catalog.Select(c => c.Installed?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new ChatModelsOverview
        {
            Settings = current, AllowedByConfiguration = options.Chat.Allowed, WebSearchAllowedByConfiguration = options.Chat.WebSearchAllowed, MirrorConfigured = !string.IsNullOrWhiteSpace(options.Chat.DownloadBaseUrl),
            AllowedDownloadHosts = options.Chat.EffectiveDownloadHosts, Catalog = catalog,
            OtherInstalled = installed.Where(i => !catalogInstalled.Contains(i.Id)).ToList(), Downloads = progress, Health = Health(current),
            HasHuggingFaceToken = await secrets.HasAsync(ChatSecrets.HuggingFaceToken, cancellationToken),
            HasOpenAiApiKey = await secrets.HasAsync(ChatSecrets.OpenAiApiKey, cancellationToken),
            ModelsDirectory = store.ModelsDirectory, AvailableMemoryBytes = available, ProcessorCount = Environment.ProcessorCount,
            Acceleration = acceleration, ModelStates = runtime.ModelStates(), PlacementStrategies = Strategies(),
        };
    }

    /// <summary>The strategies of the active placement plugins (plugin code is guarded: a faulty one is left out).</summary>
    private IReadOnlyList<PlacementStrategyView> Strategies()
    {
        var views = new List<PlacementStrategyView>();
        foreach (var registration in runtime.PlacementStrategies)
        {
            try
            {
                views.Add(new PlacementStrategyView
                {
                    Id = registration.Strategy.Id, Name = registration.Strategy.DisplayName, PluginId = registration.PluginId, PluginName = registration.PluginName,
                    Settings = registration.Strategy.SettingsSchema ?? [], Licensed = registration.Licensed, LicenseState = registration.License()?.State,
                });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A strategy whose metadata throws is not offered; the models using it fall back to automatic placement.
            }
        }
        return views;
    }

    /// <summary>
    /// The per-model device and placement settings against what is installed: a placement strategy must be offered by an active plugin (an
    /// existing setting for a missing plugin is kept - the runtime falls back and says why), and its values must match its settings schema.
    /// </summary>
    private async Task ValidatePlacementAsync(ChatSettings next, ChatSettings previous, CancellationToken cancellationToken)
    {
        var strategies = Strategies();
        var devices = (runtime.Backends.OfType<IAcceleratedBackend>().FirstOrDefault() is { } accelerated
            ? await DevicesOfAsync(accelerated, next, cancellationToken) : []).Select(d => d.StableId).ToHashSet(StringComparer.Ordinal);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (reference, own) in next.Runtime.Models)
        {
            if (own.PlacementStrategy is not { } id || id == ResolvedPlacement.CoreStrategyId) continue;
            var strategy = strategies.FirstOrDefault(s => s.Id == id);
            if (strategy is null)
            {
                if (previous.Runtime.For(reference).PlacementStrategy != id)
                    errors[$"Runtime.Models[{reference}].PlacementStrategy"] = [ServiceMessages.ChatPlacementStrategyInvalid];
                continue;
            }
            foreach (var (key, problem) in ContextIndex.Core.Plugins.PlacementPlanValidator.ValidateSettings(strategy.Settings, own.PlacementSettings, devices))
                errors[$"Runtime.Models[{reference}].PlacementSettings.{key}"] = [ServiceMessages.Format(ServiceMessages.ChatPlacementSettingInvalid, problem)];
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    /// <summary>The probed GPUs (no new probe: the settings page probed them when it was opened).</summary>
    private static async Task<IReadOnlyList<GpuDevice>> DevicesOfAsync(IAcceleratedBackend accelerated, ChatSettings settings, CancellationToken cancellationToken)
    {
        try { return (await accelerated.DescribeAccelerationAsync(settings, null, false, cancellationToken)).Devices; }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { return []; }
    }

    /// <summary>Audits every change of a model's device pin or placement strategy on its own (besides the settings change).</summary>
    private async Task AuditPlacementAsync(AccessScope scope, ChatSettings previous, ChatSettings next)
    {
        foreach (var reference in previous.Runtime.Models.Keys.Concat(next.Runtime.Models.Keys).Distinct(StringComparer.Ordinal))
        {
            var before = previous.Runtime.For(reference);
            var after = next.Runtime.For(reference);
            if (before.Device != after.Device)
                await AuditAsync(scope, "chat.model-device-pinned", reference,
                    $"{PinText(before)} -> {PinText(after)}; takes effect at the next load (Reload applies it now)");
            if (before.PlacementStrategy != after.PlacementStrategy)
                await AuditAsync(scope, "chat.model-placement-strategy-changed", reference, $"{before.PlacementStrategy ?? "automatic"} -> {after.PlacementStrategy ?? "automatic"}");
        }

        static string PinText(ModelRuntimeOverride own) => own.Device switch
        {
            null => "automatic",
            ModelDevicePins.Cpu => "CPU only",
            var pin => $"{own.DeviceName ?? ModelDevicePins.DeviceIdOf(pin)} ({ModelDevicePins.DeviceIdOf(pin)})",
        };
    }

    /// <summary>
    /// The live state of the shared runtime (the "Loaded models" panel and <c>GET /api/v1/admin/chat/runtime</c>): totals, memory budget,
    /// energy saving with the next schedule, the machine's CPU and GPU load (not attributable to one model), and every loaded or recently used
    /// model with its state, device, memory, slots, queue, speed, idle time and event log.
    /// </summary>
    public async Task<ChatRuntimeStatus> GetRuntimeStatusAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var current = await settings.GetAsync(cancellationToken);
        var status = runtime.GetStatus(current);
        RuntimeSystemLoad? system = null;
        try
        {
            await using var services = scopes.CreateAsyncScope();
            if (services.ServiceProvider.GetService<ContextIndex.Modules.Monitoring.OperationsService>() is { } operations)
            {
                var indicator = await operations.GetIndicatorAsync(cancellationToken);
                system = new RuntimeSystemLoad
                {
                    ProcessCpuPercent = indicator.ProcessCpuPercent, SystemCpuPercent = indicator.CpuPercent, GpuPercent = indicator.GpuAvailable ? indicator.GpuPercent : null,
                    MemoryUsedBytes = indicator.MemoryUsedBytes, MemoryTotalBytes = indicator.MemoryTotalBytes,
                };
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            system = null;
        }
        return status with { System = system, Models = status.Models.Select(m => m with { DisplayName = DisplayName(m.Ref) }).ToList() };
    }

    /// <summary>The model's display name (installed local models), else the reference's name.</summary>
    private string DisplayName(string modelRef) =>
        ChatModelRef.TryParse(modelRef, out var model) && model.Provider == "local" && store.Find(model.Name) is { } installed ? installed.DisplayName
            : ChatModelRef.TryParse(modelRef, out var other) ? other.Name : modelRef;

    /// <summary>
    /// The stored events of the model runtime (all models, kept until the retention deletes them; newest first), filtered by model, kind and
    /// time and paged. The events still waiting in memory are written first.
    /// </summary>
    public async Task<ModelEventPage> ListModelEventsAsync(AccessScope scope, ModelEventQuery query, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await using var services = scopes.CreateAsyncScope();
        if (services.ServiceProvider.GetService<ModelEventFlushService>() is { } flush)
        {
            try { await flush.FlushAsync(cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                // The page shows what is stored; the waiting events follow with the next batch.
            }
        }
        return await services.ServiceProvider.GetRequiredService<ModelEventService>().ListAsync(query, cancellationToken);
    }

    /// <summary>Ejects a loaded model: waits for its running answers (or stops them with <see cref="EjectModelRequest.Force"/>). Audited by the runtime.</summary>
    public async Task<EjectResult> EjectAsync(AccessScope scope, EjectModelRequest request)
    {
        RequireAdministrator(scope);
        return await runtime.EjectAsync(ChatModelRef.Parse(request.Model), request.Force, scope.DisplayName, scope.UserId);
    }

    /// <summary>
    /// Cancels a model's load in progress (also one that waits for room): it stops within a moment, its memory is released and the model is
    /// left not loaded. Questions that waited for it are told that an administrator cancelled the load. Audited by the runtime
    /// (<c>chat.model-load-cancelled</c>). Refused when the model is not loading.
    /// </summary>
    public async Task<CancelLoadResult> CancelLoadAsync(AccessScope scope, string modelRef)
    {
        RequireAdministrator(scope);
        return await runtime.CancelLoadAsync(ChatModelRef.Parse(modelRef), scope.DisplayName, scope.UserId);
    }

    /// <summary>Loads a model again (fresh GPU plan, new settings); refused while it generates. Audited by the runtime.</summary>
    public async Task ReloadAsync(AccessScope scope, string modelRef, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        var current = await settings.GetAsync(cancellationToken);
        await runtime.ReloadAsync(ChatModelRef.Parse(modelRef), current, scope.DisplayName, scope.UserId, cancellationToken);
    }

    /// <summary>
    /// Sets one model's own device (<c>PUT /api/v1/admin/chat/models/{ref}/device</c>, the model cards): automatic (null or empty: the default
    /// GPU for all models), <see cref="ModelDevicePins.Cpu"/>, or <c>gpu:&lt;stable id&gt;</c> of a detected, usable GPU (a pinned GPU that is
    /// not detected now may be kept, not chosen anew). Only that model's <see cref="ModelRuntimeOverride.Device"/> and
    /// <see cref="ModelRuntimeOverride.DeviceName"/> change; its other values and every other setting stay as stored. The change runs through
    /// <see cref="IChatSettingsStore.UpdateAsync"/>, so a concurrent save of the whole settings is never lost, and it is validated like the settings
    /// form and audited (<c>chat.settings-changed</c> and <c>chat.model-device-pinned</c>). A loaded model keeps running with its current device
    /// until it is reloaded (Reload, or automatically when it is next idle and used); running answers are never interrupted.
    /// </summary>
    public async Task<ModelDeviceResult> SetModelDeviceAsync(AccessScope scope, string modelRef, SetModelDeviceRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!ChatModelRef.TryParse(modelRef, out var model))
            throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["model"] = [ServiceMessages.ChatModelRefInvalid] });
        var key = model.ToString();
        var field = $"Runtime.Models[{key}].Device";
        var pin = string.IsNullOrWhiteSpace(request.Device) ? null : request.Device.Trim();
        if (!ModelDevicePins.IsValid(pin)) throw Invalid(ServiceMessages.ChatDevicePinInvalid);
        string? name = null;
        if (ModelDevicePins.DeviceIdOf(pin) is { } id)
        {
            var devices = runtime.Backends.OfType<IAcceleratedBackend>().FirstOrDefault() is { } accelerated
                ? await DevicesOfAsync(accelerated, await settings.GetAsync(cancellationToken), cancellationToken) : [];
            var stored = (await settings.GetAsync(cancellationToken)).Runtime.For(key);
            if (DeviceIdentity.Find(devices, id) is not { } device)
            {
                // A pinned GPU that is missing now (unplugged, not probed yet) may stay pinned; it cannot be chosen anew.
                if (stored.Device != pin) throw Invalid(ServiceMessages.Format(ServiceMessages.ChatDeviceNotDetected, id));
                name = stored.DeviceName;
            }
            else if (!device.Supported)
            {
                throw Invalid(ServiceMessages.Format(ServiceMessages.ChatDeviceUnusable, device.Name,
                    device.Kind == GpuDeviceKind.Cpu ? "software renderer" : $"Vulkan {device.ApiVersion ?? "?"}; 1.2 or later is needed"));
            }
            else
            {
                pin = ModelDevicePins.Gpu(device);
                name = device.Name;
            }
        }
        var (previous, saved) = await settings.UpdateAsync(current =>
        {
            var own = current.Runtime.For(key) with { Device = pin, DeviceName = pin is null || pin == ModelDevicePins.Cpu ? null : name };
            var models = new Dictionary<string, ModelRuntimeOverride>(current.Runtime.Models, StringComparer.Ordinal);
            if (own.IsEmpty) models.Remove(key);
            else models[key] = own;
            var next = current with { Runtime = current.Runtime with { Models = models } };
            next.Validate();
            ValidateMemory(next);
            return next;
        }, scope.DisplayName, scope.UserId, cancellationToken);
        await AuditPlacementAsync(scope, previous, saved);
        runtime.Apply(saved);
        var status = runtime.GetStatus(saved).Models.FirstOrDefault(m => m.Ref == key);
        var after = saved.Runtime.For(key);
        return new ModelDeviceResult
        {
            Model = key, Device = after.Device, DeviceName = after.DeviceName, Changed = previous.Runtime.For(key).Device != after.Device,
            Applies = status is not { DevicePending: true } ? ModelDeviceApplies.NextLoad
                : status.Running > 0 || status.State is ModelRuntimeStates.Generating or ModelRuntimeStates.Loading ? ModelDeviceApplies.AfterAnswers
                : ModelDeviceApplies.Reload,
        };

        ValidationException Invalid(string message) => new(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["device"] = [message], [field] = [message] });
    }

    /// <summary>
    /// "Retry GPU": forgets a remembered GPU failure (an initialization that ended the process, a failed or slower self-test, a device lost
    /// during an answer) and probes the GPU again; the next model load plans again. Audited.
    /// </summary>
    public async Task<AccelerationStatus?> RetryGpuAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        var current = await settings.GetAsync(cancellationToken);
        if (runtime.Backends.OfType<IAcceleratedBackend>().FirstOrDefault() is not { } accelerated) return null;
        var status = await accelerated.RetryGpuAsync(current, cancellationToken);
        await AuditAsync(scope, "chat.gpu-retried", "runtime", $"{status.Backend}{(status.DeviceName is { } device ? " " + device : "")}{(status.Reason is { } reason ? "; " + reason : "")}");
        return status;
    }

    public async Task<ChatRuntimeHealth> GetHealthAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        return Health(await settings.GetAsync(cancellationToken));
    }

    private ChatRuntimeHealth Health(ChatSettings current) => new()
    {
        Enabled = options.Chat.Allowed && current.Enabled, Load = runtime.Load, Backends = runtime.Backends.Select(b => b.GetStatus()).ToList(),
        RunningConversations = registry.Count,
    };

    public async Task<ChatSettings> SaveSettingsAsync(AccessScope scope, SaveChatSettingsRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var previous = await settings.GetAsync(cancellationToken);
        // Switching on is refused; the default (on) that travels with every other change is not (the configuration keeps the chat off).
        if (!options.Chat.Allowed && request.Settings.Enabled && !previous.Enabled) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
        if (request.Settings.AllowRemoteEndpoints && !previous.AllowRemoteEndpoints && !request.RemoteEndpointsConsent)
            throw new InvalidOperationException(ServiceMessages.ChatRemoteConsentRequired);
        if (request.Settings.AllowPrivateNetworkHttp && !previous.AllowPrivateNetworkHttp && !request.PrivateNetworkHttpConsent)
            throw new InvalidOperationException(ServiceMessages.ChatPrivateHttpConsentRequired);
        if (request.Settings.WebSearch.Enabled && !options.Chat.WebSearchAllowed) throw new InvalidOperationException(ServiceMessages.ChatWebSearchDisabled);
        if (request.Settings.WebSearch.Enabled && !previous.WebSearch.Enabled && !request.WebSearchConsent)
            throw new InvalidOperationException(ServiceMessages.ChatWebConsentRequired);
        var next = request.Settings with
        {
            Ollama = request.Settings.Ollama with { HasApiKey = false },
            OpenAiCompatible = request.Settings.OpenAiCompatible with { HasApiKey = false },
        };
        next.Validate();
        await ValidatePrivateNetworkHttpAsync(next, cancellationToken);
        // The second confirmation of the dialog: turning on the automatic deletion of conversations, or shortening it.
        if (!request.ConfirmConversationCleanup && ChatSettings.NeedsCleanupConfirmation(previous, request.Settings))
            throw new ValidationException(new Dictionary<string, string[]> { [nameof(ChatSettings.RetentionDays)] = [ServiceMessages.ChatConversationCleanupConfirmation] });
        ValidateMemory(next);
        await ValidatePlacementAsync(next, previous, cancellationToken);
        await settings.SaveAsync(next, scope.DisplayName, scope.UserId, cancellationToken);
        // The stored API key belongs to the server it was entered for: when the endpoint moves to another server it is removed and must be
        // entered again (it is never sent to the new server).
        if (OriginChanged(previous.OpenAiCompatible.Endpoint, next.OpenAiCompatible.Endpoint) && await secrets.HasAsync(ChatSecrets.OpenAiApiKey, cancellationToken))
            await secrets.SetAsync(ChatSecrets.OpenAiApiKey, null, scope.DisplayName, scope.UserId, cancellationToken);
        var saved = await settings.GetAsync(cancellationToken);
        await AuditPlacementAsync(scope, previous, saved);
        // New limits apply at once (waiting questions may start); models loaded with other settings are loaded again when next idle.
        runtime.Apply(saved);
        // The models are released when the chat is switched off.
        if (!next.Enabled && previous.Enabled) await runtime.UnloadAllAsync(scope.DisplayName, scope.UserId);
        return saved;
    }

    /// <summary>
    /// The parallel chats of every local model the chat may use (the default, activated, per-project and models with their own setting) must fit
    /// into the memory budget for models at the configured context length: each parallel chat needs its own key/value cache.
    /// </summary>
    private void ValidateMemory(ChatSettings next)
    {
        if (runtime.FindBackend("local") is not IResidentModelBackend local) return;
        var budget = ChatModelRuntime.Budget(local.Memory(), next);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var models = new[] { next.DefaultModel }.Concat(next.ActiveModels).Concat(next.ProjectModels.Values).Concat(next.Runtime.Models.Keys)
            .OfType<string>().Distinct(StringComparer.Ordinal);
        foreach (var reference in models)
        {
            if (!ChatModelRef.TryParse(reference, out var model) || model.Provider != "local") continue;
            var slots = next.Runtime.ParallelChats(reference);
            if (local.EstimateMemory(model, next, slots) is not { } estimate || estimate.RamBytes <= budget) continue;
            var key = next.Runtime.Models.TryGetValue(reference, out var own) && own.MaxParallelChats is not null
                ? $"Runtime.Models[{reference}].MaxParallelChats" : "Runtime.DefaultParallelChats";
            errors[key] = [ServiceMessages.Format(ServiceMessages.ChatParallelTooMuchMemory, reference, Gb(estimate.RamBytes), slots,
                next.ContextLength.ToString(System.Globalization.CultureInfo.InvariantCulture), Gb(budget))];
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static string Gb(long bytes) => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";

    public async Task<ResolvedChatDownload> ResolveAsync(AccessScope scope, ChatModelDownloadRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await downloads.ResolveAsync(request, cancellationToken);
    }

    public async Task<ChatDownloadProgress> StartDownloadAsync(AccessScope scope, ChatModelDownloadRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await downloads.StartAsync(request, scope.DisplayName, scope.UserId, cancellationToken);
    }

    public async Task CancelDownloadAsync(AccessScope scope, string modelId, bool discard)
    {
        RequireAdministrator(scope);
        if (!await downloads.CancelAsync(modelId, discard, scope.DisplayName, scope.UserId))
            throw new NotFoundException(ServiceMessages.ChatDownloadNotFound);
    }

    public async Task DeleteModelAsync(AccessScope scope, string modelId)
    {
        RequireAdministrator(scope);
        if (!await downloads.DeleteModelAsync(modelId, scope.DisplayName, scope.UserId))
            throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ChatModelUnknown, modelId));
    }

    public async Task<(bool Valid, string Message)> VerifyModelAsync(AccessScope scope, string modelId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        return await downloads.VerifyAsync(modelId, scope.DisplayName, scope.UserId, cancellationToken);
    }

    /// <summary>Loads a model into memory ahead of the first question (or reports why it cannot be used).</summary>
    public async Task<BackendStatus> LoadAsync(AccessScope scope, string modelRef, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        var model = ChatModelRef.Parse(modelRef);
        var backend = runtime.FindBackend(model.Provider)
                      ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, modelRef));
        var current = await settings.GetAsync(cancellationToken);
        var availability = await backend.CheckAsync(model, current, cancellationToken);
        if (!availability.Available) throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, modelRef, availability.Message ?? ""));
        // The runtime loads it next to the other models (room permitting) and audits the load with its placement.
        await runtime.LoadAsync(model, current, scope.DisplayName, scope.UserId, cancellationToken);
        return backend.GetStatus();
    }

    /// <summary>Ejects every loaded model (each waits for its running answers). Audited per model by the runtime.</summary>
    public async Task UnloadAsync(AccessScope scope)
    {
        RequireAdministrator(scope);
        await runtime.UnloadAllAsync(scope.DisplayName, scope.UserId);
    }

    private async Task AuditAsync(AccessScope scope, string action, string target, string? details)
    {
        await using var services = scopes.CreateAsyncScope();
        if (services.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = "chat-model:" + target, Details = details },
                CancellationToken.None);
    }

    public async Task<IReadOnlyList<HfRepositoryHit>> SearchAsync(AccessScope scope, string query, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await huggingFace.SearchAsync(query, cancellationToken);
    }

    /// <summary>The Hugging Face search with filters (parameters, quantization, size, memory of this machine, license, language, task, sort).</summary>
    public async Task<HfSearchResult> SearchAsync(AccessScope scope, HfSearchRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await huggingFace.SearchAsync(request, cancellationToken);
    }

    /// <summary>
    /// Bytes of model weights this machine streams per second while generating (measured: the last tokens per second of the loaded local model
    /// times its file size; null before the first measured answer). Tokens per second of another model ≈ this value / its file size.
    /// </summary>
    public double? MeasuredBytesPerSecond()
    {
        foreach (var backend in runtime.Backends)
        {
            var status = backend.GetStatus();
            if (status is { LoadedModel: { } loaded } && store.Find(loaded) is { SizeBytes: > 0 } model)
            {
                // The loaded model's last answer, else its GPU self-test (both on the backend actually in use: GPU or CPU).
                if (status.LastTokensPerSecond is > 0) return status.LastTokensPerSecond.Value * model.SizeBytes;
                if (status.Acceleration is { UsesGpu: true, SelfTest: { Passed: true, GpuTokensPerSecond: > 0 } test }) return test.GpuTokensPerSecond * model.SizeBytes;
            }
        }
        return null;
    }

    /// <summary>Tests the web search provider with a fixed query (the endpoint may be unsaved); audited without results.</summary>
    public async Task<WebSearchTestResult> TestWebSearchAsync(AccessScope scope, WebSearchSettings settings, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        await using var services = scopes.CreateAsyncScope();
        var web = services.ServiceProvider.GetService<WebSearchService>() ?? throw new InvalidOperationException(ServiceMessages.ChatWebSearchDisabled);
        var result = await web.TestAsync(settings, cancellationToken);
        await AuditAsync(scope, "chat.web-search-tested", "web-search", result.Status);
        return result;
    }

    public async Task<HfRepository> GetRepositoryAsync(AccessScope scope, string repository, string? revision, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await huggingFace.GetRepositoryAsync(repository, revision, cancellationToken);
    }

    /// <summary>
    /// An enabled plain-HTTP endpoint on another machine named by a host name must resolve to private-network addresses only: a field error
    /// when it resolves to a public (or link-local, ...) address now. When the name does not resolve (the server is down, a VPN is off) it is
    /// saved; every connection checks again (<see cref="NetworkAddresses.CreatePrivateNetworkHandler"/>), so this is only an early warning.
    /// </summary>
    private static async Task ValidatePrivateNetworkHttpAsync(ChatSettings next, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (name, endpoint) in new[] { ("Ollama", next.Ollama), ("OpenAiCompatible", next.OpenAiCompatible) })
        {
            if (!endpoint.Enabled || !Uri.TryCreate(endpoint.Endpoint?.Trim(), UriKind.Absolute, out var uri) || !EndpointPolicy.IsPrivateNetworkHttp(uri)) continue;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                await NetworkAddresses.ResolvePrivateNetworkAsync(uri.DnsSafeHost, (host, ct) => System.Net.Dns.GetHostAddressesAsync(host, ct), timeout.Token);
            }
            catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested)
            {
                errors[name + ".Endpoint"] = [ServiceMessages.Format(ServiceMessages.ChatEndpointHttpNotPrivate, uri.Host)];
            }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                // Not resolvable now: checked again on every connection.
            }
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    /// <summary>True when a configured endpoint now points to another scheme, host or port (an empty previous endpoint is no change).</summary>
    internal static bool OriginChanged(string? previous, string? next)
    {
        if (string.IsNullOrWhiteSpace(previous)) return false;
        if (string.IsNullOrWhiteSpace(next)) return true;
        if (!Uri.TryCreate(previous.Trim(), UriKind.Absolute, out var before) || !Uri.TryCreate(next.Trim(), UriKind.Absolute, out var after))
            return !string.Equals(previous.Trim(), next.Trim(), StringComparison.OrdinalIgnoreCase);
        return !string.Equals(before.Scheme, after.Scheme, StringComparison.OrdinalIgnoreCase)
               || !string.Equals(before.IdnHost, after.IdnHost, StringComparison.OrdinalIgnoreCase) || before.Port != after.Port;
    }

    public async Task SetSecretAsync(AccessScope scope, string name, string? value, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await secrets.SetAsync(name, value, scope.DisplayName, scope.UserId, cancellationToken);
    }

    private void RequireAllowed()
    {
        if (!options.Chat.Allowed) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
    }

    /// <summary>Model administration is for interactive administrators only (never API keys or delegated OAuth tokens).</summary>
    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator || scope.IsReadOnlyApiKey)
            throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }
}
