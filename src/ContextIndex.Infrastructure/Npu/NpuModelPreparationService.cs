// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.Infrastructure.Npu;

/// <summary>An embedding model with its NPU status (administration page, API).</summary>
public sealed record NpuModelStatus
{
    public required string Model { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>The precision of its weights (fp32, fp16, int8, 4-bit).</summary>
    public string? Precision { get; init; }
    /// <summary>The longest input its profiles embed (tokens).</summary>
    public int MaxTokens { get; init; }
    /// <summary>Whether it may be placed on the NPU, and why not.</summary>
    public required NpuSupportStatus Support { get; init; }
    /// <summary>The latest preparation on this computer's NPU (also an outdated one), null when never prepared.</summary>
    public NpuModelPreparation? Preparation { get; init; }
    /// <summary>An administrator can prepare it now (an NPU provider is ready, it is not being prepared, its inputs fit).</summary>
    public bool CanPrepare { get; init; }
    /// <summary>Why it cannot be prepared (English), when <see cref="CanPrepare"/> is false.</summary>
    public string? CannotPrepare { get; init; }
    /// <summary>The general or the model's own NPU option is on for it.</summary>
    public bool NpuEnabled { get; init; }
}

/// <summary>Everything about the NPUs of this computer for the administration page and the API.</summary>
public sealed record NpuOverview
{
    public required NpuEnvironment Environment { get; init; }
    /// <summary>The resource monitor (or the provider) found an NPU.</summary>
    public bool NpuDetected { get; init; }
    /// <summary>The general "Use the NPU" option (Administration › Settings › Resource limits).</summary>
    public bool UseNpu { get; init; }
    public IReadOnlyList<NpuModelStatus> Models { get; init; } = [];
}

/// <summary>An administrator's request to install an NPU execution provider (Windows ML catalog).</summary>
public sealed record InstallNpuProviderRequest(string Provider);

/// <summary>The outcome of forgetting a model's NPU preparation.</summary>
/// <param name="Removed">False when the model had no preparation.</param>
public sealed record NpuPreparationRemoval(bool Removed);

/// <summary>
/// The NPU support of local embedding models for administrators: installs NPU execution providers (only on an explicit request, audited
/// <c>npu.provider-installed</c>), prepares a model for the NPU (compiles every input shape in a worker process and checks it; audited
/// <c>npu.model-preparation-started</c> and <c>npu.model-prepared</c>), removes a preparation (<c>npu.model-preparation-removed</c>), and decides
/// for every model whether it may use the NPU (<see cref="Evaluate"/>, the <see cref="NpuSupport"/> evaluator) and with which shapes
/// (<see cref="SessionPlan"/>). Switching the NPU on or off is the resource-limit settings' (<c>settings.updated</c>).
/// </summary>
public sealed class NpuModelPreparationService : IDisposable
{
    /// <summary>Share of the kernel time that must run on the NPU for a model to count as running there.</summary>
    public const double MinNpuShare = 0.5;
    /// <summary>Smallest cosine between the NPU's and the CPU's probe vectors of a usable model (bf16/fp16 compute: 0.99+ measured).</summary>
    public const double MinCosine = 0.99;

    private static readonly ConcurrentDictionary<string, byte> Running = new(StringComparer.OrdinalIgnoreCase);
    private readonly NpuExecutionProviders providers;
    private readonly NpuModelStore store;
    private readonly INpuPreparationRunner runner;
    private readonly IDataPaths paths;
    private readonly NpuOptions options;
    private readonly bool engineTokenizer;
    private readonly IServiceScopeFactory? scopes;
    private readonly FeatureUsageCounters? usage;
    private readonly ILogger logger;
    private readonly TimeProvider clock;
    private long version;
    private readonly Action<ResourceLimitPolicy> onLimitsChanged;

    public NpuModelPreparationService(NpuExecutionProviders providers, NpuModelStore store, INpuPreparationRunner runner, IDataPaths paths, ContextIndexOptions options,
        IServiceScopeFactory? scopes = null, FeatureUsageCounters? usage = null, ILogger<NpuModelPreparationService>? logger = null, TimeProvider? clock = null)
    {
        this.providers = providers;
        this.store = store;
        this.runner = runner;
        this.paths = paths;
        this.options = options.Embeddings.Npu;
        engineTokenizer = options.Embeddings.EngineInference;
        this.scopes = scopes;
        this.usage = usage;
        this.logger = (ILogger?)logger ?? NullLogger.Instance;
        this.clock = clock ?? TimeProvider.System;
        // Switching the NPU on or off (general or per model) plans the loaded models again.
        onLimitsChanged = _ => Interlocked.Increment(ref version);
        ResourceLimits.Changed += onLimitsChanged;
    }

    /// <summary>Unsubscribes from the process-wide resource-limit changes (the event would otherwise keep a disposed host's instance and its services).</summary>
    public void Dispose() => ResourceLimits.Changed -= onLimitsChanged;

    /// <summary>The instance of this process (set by the host): the embedding provider and the NPU evaluator use it.</summary>
    public static NpuModelPreparationService? Shared { get; set; }

    /// <summary>Changes when a preparation finishes or a provider is installed: loaded models are planned again.</summary>
    public long Version => Interlocked.Read(ref version) + providers.Version;

    public NpuExecutionProviders Providers => providers;

    internal static bool IsRunning(string model) => Running.ContainsKey(model);

    /// <summary>The overview; <paramref name="refresh"/> registers the installed providers to list their NPUs (loads their libraries, local).</summary>
    public async Task<NpuOverview> GetOverviewAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = refresh ? await Task.Run(() => providers.Detect(register: true), cancellationToken) : providers.Current;
        var profiles = await ProfilesAsync(cancellationToken);
        var detected = NpuDetected(environment);
        var models = InstalledModels().Select(m => Describe(m, profiles, environment, detected)).ToList();
        return new NpuOverview { Environment = environment, NpuDetected = detected, UseNpu = ResourceLimits.Policy.UseNpu, Models = models };
    }

    /// <summary>Installs an NPU execution provider of the Windows ML catalog (a download through the Microsoft Store) and registers it (audited).</summary>
    public async Task<NpuOverview> InstallProviderAsync(AccessScope scope, string provider, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var before = providers.Current.Providers.FirstOrDefault(p => p.Name == provider);
        if (before is null || !before.CanInstall && before.State != NpuProviderStates.Ready) throw Invalid("provider", ServiceMessages.Format(ServiceMessages.NpuProviderUnknown, provider));
        if (before.State == NpuProviderStates.Ready) return await GetOverviewAsync(scope, false, cancellationToken);
        var vendor = (before.Vendor, before.DisplayName);
        try
        {
            var environment = await Task.Run(() => providers.Install(provider, cancellationToken), cancellationToken);
            var after = environment.Providers.FirstOrDefault(p => p.Name == provider);
            var ok = after?.State == NpuProviderStates.Ready;
            await AuditAsync(scope, "npu.provider-installed", provider,
                $"{vendor.DisplayName}: {before.State} -> {after?.State ?? "missing"}; version {before.Version ?? "-"} -> {after?.Version ?? "-"} (Windows ML catalog, Microsoft Store)" +
                (ok ? $"; NPUs: {string.Join(", ", environment.Devices.Where(d => d.Provider == provider).Select(d => d.Name))}" : "; " + after?.Detail), ok, cancellationToken);
            Count(ok ? "npu.provider.installed." + VendorKey(vendor.Vendor) : "npu.provider.install-failed");
            Interlocked.Increment(ref version);
            if (!ok) throw Invalid("provider", ServiceMessages.Format(ServiceMessages.NpuProviderInstallFailed, vendor.DisplayName, after?.Detail ?? "unknown"));
            return await GetOverviewAsync(scope, false, cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not ValidationException and not OperationCanceledException)
        {
            await AuditAsync(scope, "npu.provider-installed", provider, $"{vendor.DisplayName}: {before.State}, not installed: {ex.Message}", false, cancellationToken);
            Count("npu.provider.install-failed");
            throw Invalid("provider", ServiceMessages.Format(ServiceMessages.NpuProviderInstallFailed, vendor.DisplayName, ex.Message));
        }
    }

    /// <summary>
    /// Starts preparing a model for the NPU (audited when it starts and when it ends): every input shape is compiled and checked in a worker
    /// process; takes minutes. Returns the preparation in its <see cref="NpuPreparationStates.Preparing"/> state.
    /// </summary>
    public async Task<NpuModelPreparation> PrepareAsync(AccessScope scope, string model, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = await Task.Run(() => providers.Detect(register: true), cancellationToken);
        var profiles = await ProfilesAsync(cancellationToken);
        var catalog = InstalledModels().FirstOrDefault(m => string.Equals(m.Id, model, StringComparison.OrdinalIgnoreCase))
                      ?? throw Invalid("model", ServiceMessages.Format(ServiceMessages.NpuModelNotInstalled, model));
        var status = Describe(catalog, profiles, environment, NpuDetected(environment));
        if (!status.CanPrepare) throw Invalid("model", ServiceMessages.Format(ServiceMessages.NpuCannotPrepare, catalog.Id, status.CannotPrepare ?? "-"));
        var device = environment.Devices[0];
        if (!Running.TryAdd(catalog.Id, 0)) throw Invalid("model", ServiceMessages.Format(ServiceMessages.NpuCannotPrepare, catalog.Id, "it is being prepared already"));
        var preparation = new NpuModelPreparation
        {
            Model = catalog.Id, MaxTokens = status.MaxTokens, FileIdentity = FileIdentity(catalog), Provider = device.Provider, ProviderVersion = device.ProviderVersion,
            Device = device.Id, DeviceName = device.Name, State = NpuPreparationStates.Preparing, StartedAt = clock.GetUtcNow(), PreparedBy = scope.DisplayName,
        };
        try
        {
            store.Save(preparation);
        }
        catch
        {
            Running.TryRemove(catalog.Id, out _);
            throw;
        }
        var shapes = NpuShapes.For(status.MaxTokens);
        await AuditAsync(scope, "npu.model-preparation-started", catalog.Id,
            $"{catalog.Id} on {device.Name} ({device.ProviderName} {device.ProviderVersion}): shapes {string.Join(", ", shapes)}", true, cancellationToken);
        Interlocked.Increment(ref version);
        _ = Task.Run(() => RunAsync(scope, catalog, preparation, device, shapes), CancellationToken.None);
        return preparation;
    }

    /// <summary>Forgets a model's preparations and deletes its compiled shapes (audited); the model runs on the GPU or the CPU again.</summary>
    public async Task<bool> RemovePreparationAsync(AccessScope scope, string model, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (Running.ContainsKey(model)) throw Invalid("model", ServiceMessages.Format(ServiceMessages.NpuCannotPrepare, model, "it is being prepared now"));
        var removed = store.Remove(model);
        if (removed.Count == 0) return false;
        foreach (var preparation in removed)
            foreach (var shape in preparation.Shapes)
                DeleteCache(preparation.Provider, NpuCache.CacheKey(preparation.Model, preparation.FileIdentity, preparation.ProviderVersion, new NpuShape(shape.Batch, shape.Sequence)));
        await AuditAsync(scope, "npu.model-preparation-removed", model,
            string.Join("; ", removed.Select(p => $"{p.Model} on {p.DeviceName ?? p.Device}: {p.State} -> removed")), true, cancellationToken);
        Count("npu.model.removed");
        Interlocked.Increment(ref version);
        return true;
    }

    /// <summary>The <see cref="NpuSupport"/> evaluator of embedding models (fast: no registration, no database).</summary>
    public NpuSupportStatus Evaluate(string? model)
    {
        var environment = providers.Current;
        // A model that cannot run on an NPU in principle says so whatever the plugin's state (its option stays disabled).
        if (model is not null && Incompatible(ModelCatalog.Find(model)) is { } incompatible)
            return new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.ModelIncompatible, incompatible, model);
        if (environment.Unavailable is { } reason)
            return new NpuSupportStatus(ModelKinds.Embedding, false, reason, environment.Detail, model);
        if (model is null)
            return new NpuSupportStatus(ModelKinds.Embedding, true, NpuSupportReasons.Supported,
                $"{string.Join(", ", environment.Providers.Where(p => p.State is NpuProviderStates.Ready or NpuProviderStates.Installed).Select(p => p.DisplayName))}; " +
                "each model is prepared for the NPU once (Administration › Embedding models › Hardware).");
        var catalog = ModelCatalog.Find(model);
        return Support(model, catalog, catalog is null ? null : FileIdentity(catalog), environment);
    }

    /// <summary>
    /// The NPU a profile's model is placed on and its compiled shapes, when the model may and can use the NPU now (the NPU option is on for
    /// it, its preparation is current and supported, the profile's inputs fit the shapes); else null with the reason. Registers the providers
    /// when needed (local).
    /// </summary>
    public NpuSessionPlan? SessionPlan(string model, int maxInputTokens, out string? reason)
    {
        reason = null;
        if (!ResourceLimits.Policy.ResolveNpu(ModelKinds.Embedding, model).Enabled) return null;
        var catalog = ModelCatalog.Find(model);
        if (catalog is null)
        {
            reason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.ModelNotInCatalog);
            return null;
        }
        var environment = providers.Current;
        if (environment.Unavailable is not null) return null;
        var identity = FileIdentity(catalog);
        var prepared = store.All().LastOrDefault(p => string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase) && p.State == NpuPreparationStates.Supported);
        if (prepared is null)
        {
            reason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuNotPrepared);
            return null;
        }
        var device = providers.FindDevice(prepared.Device);
        if (device is null)
        {
            reason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuUnavailable);
            return null;
        }
        var tokens = Math.Min(maxInputTokens, catalog.MaxTokens);
        if (!prepared.Matches(identity, device.ProviderVersion, device.Id, tokens))
        {
            reason = prepared.MaxTokens < tokens
                ? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuShapesTooShort, tokens, prepared.MaxTokens)
                : EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuChanged);
            return null;
        }
        var shapes = prepared.Shapes.Select(s => new NpuShape(s.Batch, s.Sequence)).ToList();
        return new NpuSessionPlan(device, shapes, shapes.Select(s => NpuCache.CacheKey(model, identity, device.ProviderVersion, s)).ToList(), prepared);
    }

    /// <summary>The embedding device of an NPU (backend <see cref="EmbeddingGpuBackend.Npu"/>; its LUID matches the monitor's figures and the limits).</summary>
    public static EmbeddingGpu GpuOf(NpuDeviceStatus device) => new()
    {
        StableId = device.Id, Name = $"{device.Name} ({device.ProviderName})", Backend = EmbeddingGpuBackend.Npu, AdapterIndex = -1,
        Kind = GpuDeviceKind.Other, VendorId = device.VendorId, Luid = device.Luid,
        // The execution provider's version is part of the vectors' identity on an NPU (the compiler decides the arithmetic).
        DriverVersion = $"{device.Provider} {device.ProviderVersion}",
    };

    /// <summary>Counts a usage key (the embedding provider reports loads and fallbacks).</summary>
    public void Count(string key) => usage?.Count(FeatureUsageKeys.Feature, key);

    private async Task RunAsync(AccessScope scope, CatalogModel catalog, NpuModelPreparation preparation, NpuDeviceStatus device, IReadOnlyList<NpuShape> shapes)
    {
        NpuModelPreparation finished;
        try
        {
            var directory = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(catalog.Id));
            var library = providers.LibraryOf(device.Provider);
            var keys = shapes.Select(s => NpuCache.CacheKey(catalog.Id, preparation.FileIdentity, device.ProviderVersion, s)).ToList();
            var sessions = shapes.Select((s, i) => providers.Describe(device, catalog.Id, s, keys[i])).ToList();
            var request = new NpuPrepareRequest
            {
                ModelPath = Path.Combine(directory, ModelCatalog.ModelFileName), TokenizerPath = Path.Combine(directory, ModelCatalog.TokenizerFileName),
                Provider = device.Provider, Library = library, VendorId = device.VendorId, DeviceId = device.DeviceId, CacheDirectory = providers.CacheDirectory(device.Provider),
                Shapes = shapes, CacheKeys = keys, Sessions = sessions,
                Pooling = catalog.Pooling, Prefix = catalog.PassagePrefix, EngineTokenizer = engineTokenizer,
                WorkDirectory = Path.Combine(paths.DataDirectory, "npu", "prepare", ModelCatalog.SafeDirectoryName(catalog.Id)),
            };
            var result = await runner.RunAsync(request, TimeSpan.FromMinutes(Math.Clamp(options.PrepareTimeoutMinutes, 5, 24 * 60)), CancellationToken.None);
            finished = Decide(preparation, result);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Preparing {Model} for the NPU failed", catalog.Id);
            finished = preparation with { State = NpuPreparationStates.Failed, Reason = ex.Message };
        }
        finished = finished with { FinishedAt = clock.GetUtcNow() };
        try
        {
            store.Save(finished);
        }
        finally
        {
            Running.TryRemove(catalog.Id, out _);
            Interlocked.Increment(ref version);
        }
        logger.LogInformation("Embedding model {Model} on the NPU {Device}: {State}{Reason}.", catalog.Id, device.Name, finished.State, finished.Reason is { } r ? " (" + r + ")" : "");
        Count("npu.model." + finished.State);
        try
        {
            await AuditAsync(scope, "npu.model-prepared", catalog.Id, Describe(finished), finished.State == NpuPreparationStates.Supported, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The NPU preparation of {Model} could not be audited", catalog.Id);
        }
    }

    /// <summary>
    /// Why a model cannot run on an NPU in principle (null: it can): a model outside the catalog, a decoder with a key/value cache (Qwen3:
    /// its past length is dynamic), or profiles longer than NPUs are compiled for (<see cref="NpuShapes.MaxTokens"/>).
    /// </summary>
    internal static string? Incompatible(CatalogModel? catalog) =>
        catalog is null ? "only catalog models can run on the NPU"
        : catalog.Pooling == EmbeddingPooling.LastToken ? "a decoder model with a key/value cache cannot be compiled for the fixed shapes of an NPU"
        : catalog.ProfileInputTokens > NpuShapes.MaxTokens ? $"its profiles embed up to {catalog.ProfileInputTokens} tokens per text; NPUs are compiled for at most {NpuShapes.MaxTokens} (a profile with at most {NpuShapes.MaxTokens} input tokens can be prepared)"
        : null;

    /// <summary>Supported only when every shape compiled, most of the time ran on the NPU and the vectors match the CPU's (pure; unit-tested).</summary>
    internal static NpuModelPreparation Decide(NpuModelPreparation preparation, NpuPrepareResult result)
    {
        if (result.Error is { } error) return preparation with { State = NpuPreparationStates.Failed, Reason = error, Shapes = result.Shapes };
        if (result.Shapes.Count == 0) return preparation with { State = NpuPreparationStates.Failed, Reason = "no shape was compiled" };
        var share = result.Shapes.Min(s => s.NpuTimeShare ?? 0);
        var cosine = result.Shapes.Min(s => s.MinCosine ?? 0);
        var decided = preparation with
        {
            Shapes = result.Shapes, NpuTimeShare = share, MinCosine = cosine, BatchDimension = result.BatchDimension, SequenceDimension = result.SequenceDimension,
        };
        if (share < MinNpuShare)
            return decided with
            {
                State = NpuPreparationStates.Unsupported,
                Reason = $"only {share:P0} of the model's computing time ran on the NPU (the provider left the rest of its operators or precision to the CPU)",
            };
        if (cosine < MinCosine)
            return decided with
            {
                State = NpuPreparationStates.Unsupported,
                Reason = $"the NPU's vectors differ too much from the CPU's (smallest cosine {cosine:0.0000}, at least {MinCosine:0.00} needed)",
            };
        return decided with { State = NpuPreparationStates.Supported, Reason = null };
    }

    private static string Describe(NpuModelPreparation p) =>
        $"{p.Model} on {p.DeviceName ?? p.Device} ({p.Provider.Replace("ExecutionProvider", "", StringComparison.Ordinal)} {p.ProviderVersion}): preparing -> {p.State}" +
        (p.Reason is { } reason ? $" ({reason})" : "") +
        (p.Shapes.Count > 0 ? "; " + string.Join(", ", p.Shapes.Select(s =>
            FormattableString.Invariant($"{s.Batch}x{s.Sequence} compiled in {s.CompileSeconds:0} s, {s.TextsPerSecond:0} texts/s, NPU {s.NpuTimeShare:P0}, cosine {s.MinCosine:0.0000}"))) : "");

    private NpuModelStatus Describe(CatalogModel catalog, IReadOnlyList<EmbeddingProfile> profiles, NpuEnvironment environment, bool detected)
    {
        var maxTokens = profiles.Where(p => string.Equals(p.Model, catalog.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(p.Provider, "onnx", StringComparison.OrdinalIgnoreCase))
            .Select(p => Math.Min(p.MaxInputTokens, catalog.MaxTokens)).DefaultIfEmpty(catalog.ProfileInputTokens).Max();
        var identity = FileIdentity(catalog);
        var support = detected ? Support(catalog.Id, catalog, identity, environment) : new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.NoNpu, null, catalog.Id);
        var latest = store.All().LastOrDefault(p => string.Equals(p.Model, catalog.Id, StringComparison.OrdinalIgnoreCase));
        string? cannot = environment.Unavailable is { } reason ? EnvironmentText(reason, environment.Detail)
            : !environment.Registered ? null
            : environment.Devices.Count == 0 ? "no NPU device was registered by the installed execution providers"
            : Running.ContainsKey(catalog.Id) ? "it is being prepared now"
            : maxTokens > NpuShapes.MaxTokens ? $"its profiles embed up to {maxTokens} tokens per text; NPUs are compiled for at most {NpuShapes.MaxTokens}"
            : null;
        return new NpuModelStatus
        {
            Model = catalog.Id, DisplayName = catalog.DisplayName, Precision = catalog.Precision, MaxTokens = maxTokens, Support = support, Preparation = latest,
            CanPrepare = cannot is null && detected && environment.Unavailable is null, CannotPrepare = cannot ?? (detected ? null : "this computer has no NPU"),
            NpuEnabled = ResourceLimits.Policy.ResolveNpu(ModelKinds.Embedding, catalog.Id).Enabled,
        };
    }

    private NpuSupportStatus Support(string model, CatalogModel? catalog, string? identity, NpuEnvironment environment)
    {
        if (environment.Unavailable is { } reason) return new NpuSupportStatus(ModelKinds.Embedding, false, reason, environment.Detail, model);
        if (Running.ContainsKey(model)) return new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.ModelPreparing, null, model);
        var latest = store.All().LastOrDefault(p => string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase));
        if (latest is null || catalog is null)
            return new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.ModelNotPrepared,
                catalog is null ? "Only catalog models can be prepared for the NPU." : "Prepare it under Administration › Embedding models › Hardware (compiles it for the NPU once; takes minutes).", model);
        if (latest.State is NpuPreparationStates.Unsupported or NpuPreparationStates.Failed)
            return new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.ModelUnsupported, latest.Reason, model);
        var device = environment.Devices.FirstOrDefault(d => d.Id == latest.Device);
        if (latest.FileIdentity != identity || (device is not null && device.ProviderVersion != latest.ProviderVersion))
            return new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.ModelNotPrepared,
                "The model file or the NPU's execution provider changed since it was prepared: prepare it again.", model);
        return new NpuSupportStatus(ModelKinds.Embedding, true, NpuSupportReasons.Supported,
            FormattableString.Invariant($"Prepared for {latest.DeviceName ?? latest.Device}: {latest.NpuTimeShare:P0} of its computing time on the NPU, ") +
            string.Join(", ", latest.Shapes.Select(s => FormattableString.Invariant($"{s.TextsPerSecond:0} texts/s at {s.Sequence} tokens"))) + ".", model);
    }

    private static string EnvironmentText(string reason, string? detail) => reason switch
    {
        NpuSupportReasons.ProviderNotInstalled => "install the NPU execution provider first",
        NpuSupportReasons.Disabled => "NPU support is switched off by the configuration",
        _ => detail ?? reason,
    };

    /// <summary>An NPU is present: a provider registered one, the resource monitor saw one, or the (hardware-aware) catalog offers an NPU provider.</summary>
    private static bool NpuDetected(NpuEnvironment environment) =>
        environment.Devices.Count > 0 || ResourceLimitStatusDevices.NpuDetected?.Invoke() == true || environment.Providers.Count > 0;

    /// <summary>Installed local catalog models (catalog and Hugging Face) whose files are in the models directory.</summary>
    private IReadOnlyList<CatalogModel> InstalledModels() => ModelCatalog.Available
        .Where(m => File.Exists(Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(m.Id), ModelCatalog.ModelFileName)))
        .DistinctBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();

    private string FileIdentity(CatalogModel catalog)
    {
        var file = catalog.Files.FirstOrDefault(f => f.LocalName == ModelCatalog.ModelFileName);
        if (file is { Sha256.Length: > 0 }) return "sha256:" + file.Sha256;
        var info = new FileInfo(Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(catalog.Id), ModelCatalog.ModelFileName));
        return info.Exists ? FormattableString.Invariant($"file:{info.Length}:{info.LastWriteTimeUtc.Ticks}") : "missing";
    }

    private void DeleteCache(string provider, string key)
    {
        try
        {
            var directory = providers.CacheDirectory(provider);
            foreach (var path in new[] { Path.Combine(directory, key), Path.Combine(directory, key + "_ctx.onnx") })
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                else if (File.Exists(path)) File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "The compiled NPU shape {Key} could not be deleted", key);
        }
    }

    private async Task<IReadOnlyList<EmbeddingProfile>> ProfilesAsync(CancellationToken cancellationToken)
    {
        if (scopes is null) return [];
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return scope.ServiceProvider.GetService<IEmbeddingProfileStore>() is { } profiles ? await profiles.ListAsync(cancellationToken) : [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The embedding profiles could not be read for the NPU overview");
            return [];
        }
    }

    private async Task AuditAsync(AccessScope scope, string action, string target, string details, bool success, CancellationToken cancellationToken)
    {
        if (scopes is null) return;
        await using var services = scopes.CreateAsyncScope();
        if (services.ServiceProvider.GetService<IAuditLog>() is not { } audit) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Success = success,
            Details = details.Length > 1000 ? details[..1000] : details,
        }, cancellationToken);
    }

    private static string VendorKey(string vendor) => vendor.ToLowerInvariant() is var v && v is "amd" or "intel" or "qualcomm" or "apple" ? v : "other";

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.NpuAdminOnly);
    }

    private static ValidationException Invalid(string field, string message) => new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}

/// <summary>Where and how a prepared model runs on an NPU: the device, its compiled shapes and their cache keys.</summary>
public sealed record NpuSessionPlan(NpuDeviceStatus Device, IReadOnlyList<NpuShape> Shapes, IReadOnlyList<string> CacheKeys, NpuModelPreparation Preparation);

/// <summary>Whether the resource monitor saw an NPU (set by the monitoring module's host; null: unknown).</summary>
public static class ResourceLimitStatusDevices
{
    public static Func<bool>? NpuDetected { get; set; }
}
