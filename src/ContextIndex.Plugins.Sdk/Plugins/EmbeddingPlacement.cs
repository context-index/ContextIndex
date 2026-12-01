// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Version and limits of the <c>embedding-placement</c> extension point (plugin API 1.2; docs/PLUGINS.md, "Embedding placement"). A strategy
/// declares the contract version it was built for (<see cref="IEmbeddingPlacementStrategy.ContractVersion"/>); the host accepts versions from 1
/// up to <see cref="Version"/>. The contract only grows by new optional members within a version. It reuses the chat placement types
/// (<see cref="PlacementPlan"/>, <see cref="PlacementTarget"/>, <see cref="PlacementDevice"/>, <see cref="PlacementSettingField"/>,
/// <see cref="PlacementContext"/>, <see cref="IPlacementStatusProvider"/>), so one plugin can place chat and embedding models.
/// </summary>
public static class EmbeddingPlacementApi
{
    /// <summary>Version of the embedding placement contract this SDK defines.</summary>
    public const int Version = 1;
    /// <summary>Devices (replicas) one plan may use.</summary>
    public const int MaxReplicas = 8;
    /// <summary>Sessions per device a plan may ask for.</summary>
    public const int MaxSessionsPerDevice = 4;
    /// <summary>How long <see cref="IEmbeddingPlacementStrategy.PlanAsync"/> may take before the host falls back to its automatic placement.</summary>
    public static readonly TimeSpan PlanTimeout = ModelPlacementApi.PlanTimeout;
}

/// <summary>
/// Decides where a local (ONNX) embedding model runs: the CPU, one GPU, or several GPUs at once (replicas: each device gets its own sessions
/// and the host spreads the batches over all of them). Registered by a plugin with the <c>embedding-placement</c> capability
/// (<see cref="IPluginRegistration.AddEmbeddingPlacementStrategy"/>) and selected per embedding profile by an administrator. The host calls
/// <see cref="PlanAsync"/> before every load of the model with a time limit, validates the plan (<see cref="EmbeddingPlacementPlanValidator"/>)
/// and falls back to its own automatic placement (<c>core.automatic</c>) when the strategy is missing, unlicensed, slow, throws or returns an
/// invalid plan; every fallback is audited. Implementations must be thread-safe and side-effect free and must not keep the request objects.
/// <para>
/// The host keeps the runtime: sessions, batching, tokenization, GPU memory sharing with chat models, idle unload and the vector-space guard.
/// A device whose vectors differ from the profile's vector space (the consistency check) gets no work, whatever the plan says.
/// </para>
/// <para>
/// A plan's <see cref="PlacementTarget"/> kinds: <see cref="PlacementKinds.Automatic"/> (the host's choice), <see cref="PlacementKinds.Cpu"/>
/// and <see cref="PlacementKinds.Device"/>; layer splits do not exist for embedding models. <see cref="PlacementInstance.Weight"/> is reserved
/// (the host balances by pulling: a device takes the next batch when one of its sessions is free).
/// </para>
/// </summary>
public interface IEmbeddingPlacementStrategy
{
    /// <summary>Stable id (<see cref="ModelPlacementApi.IsValidStrategyId"/>), stored in the profile's settings.</summary>
    string Id { get; }

    /// <summary>Name shown in the profile's hardware settings (English or the publisher's language).</summary>
    string DisplayName { get; }

    /// <summary>The <see cref="EmbeddingPlacementApi.Version"/> of the SDK the strategy was built with (return the constant).</summary>
    int ContractVersion { get; }

    /// <summary>Extra per-profile settings the host renders (typed fields, no components); empty for none.</summary>
    IReadOnlyList<PlacementSettingField> SettingsSchema { get; }

    /// <summary>The plan for one load of the model. Throw <see cref="PluginWorkRefusedException"/> without a valid license.</summary>
    Task<PlacementPlan> PlanAsync(EmbeddingPlacementRequest request, PlacementContext context, CancellationToken cancellationToken);
}

/// <summary>The embedding model to place.</summary>
/// <param name="Model">Catalog model id (<c>embeddinggemma-300m-fp32</c>).</param>
/// <param name="Precision"><c>fp32</c>, <c>fp16</c>, <c>q4</c> or <c>int8</c>.</param>
/// <param name="WeightBytes">Size of the model files (one session's weights).</param>
/// <param name="ModelKey">The profile's vector space (<see cref="EmbeddingProfile.ModelKey"/>).</param>
public sealed record EmbeddingPlacementModel(string Model, string DisplayName, string Precision, long WeightBytes, int Dimensions, int MaxTokens, string ModelKey);

/// <summary>A measured or estimated indexing speed of the model on a device (<c>cpu</c> or a <see cref="PlacementDevice.Id"/>).</summary>
/// <param name="Measured">Measured on this machine (false: estimated).</param>
public sealed record EmbeddingPlacementSpeed(string DeviceId, double ChunksPerSecond, bool Measured);

/// <summary>
/// The vector-space consistency of a device: whether its vectors match the profile's vector space (minimum cosine of the probe texts against
/// the device that made the vectors). Devices with <paramref name="Consistent"/> false get no work.
/// </summary>
/// <param name="DeviceId"><c>cpu</c> or a <see cref="PlacementDevice.Id"/>.</param>
/// <param name="MinCosine">Null: not measured yet (measured when the device loads the model).</param>
/// <param name="Consistent">Null: not measured yet.</param>
public sealed record EmbeddingDeviceConsistency(string DeviceId, double? MinCosine, bool? Consistent);

/// <summary>The input of <see cref="IEmbeddingPlacementStrategy.PlanAsync"/>.</summary>
public sealed record EmbeddingPlacementRequest
{
    /// <summary>The host's <see cref="EmbeddingPlacementApi.Version"/>.</summary>
    public int ApiVersion { get; init; } = EmbeddingPlacementApi.Version;
    public required EmbeddingPlacementModel Model { get; init; }
    /// <summary>
    /// The GPUs the host can run the model on (DirectML adapters or the CoreML device) with their free memory after the chat models' reservations.
    /// The CPU is always available as <see cref="PlacementTarget.Cpu"/>.
    /// </summary>
    public IReadOnlyList<PlacementDevice> Devices { get; init; } = [];
    /// <summary>GPU embeddings are possible here (false: only CPU and automatic targets are valid).</summary>
    public bool GpuEnabled { get; init; } = true;
    /// <summary>The profile's own device choice: a <see cref="PlacementDevice.Id"/>, <c>cpu</c>, or null (automatic or the default).</summary>
    public string? PinnedDeviceId { get; init; }
    /// <summary>The sessions per GPU the host would use (the administrators' setting or automatic).</summary>
    public int SessionsPerDevice { get; init; } = 2;
    /// <summary>The values of the strategy's settings fields for this profile.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>Indexing speeds of the model per device (measured here where possible).</summary>
    public IReadOnlyList<EmbeddingPlacementSpeed> Speeds { get; init; } = [];
    /// <summary>The vector-space consistency of every device (the CPU and each GPU).</summary>
    public IReadOnlyList<EmbeddingDeviceConsistency> Consistency { get; init; } = [];
}

/// <summary>Checks embedding placement plans (the host applies the same rules; plugins may use them in tests).</summary>
public static class EmbeddingPlacementPlanValidator
{
    /// <summary>Problems of a plan for a request (empty: valid).</summary>
    public static IReadOnlyList<string> Validate(PlacementPlan? plan, EmbeddingPlacementRequest request)
    {
        var errors = new List<string>();
        if (plan is null)
        {
            errors.Add("The plan is null.");
            return errors;
        }
        if (plan.Instances is null || plan.Instances.Count == 0) errors.Add("The plan has no instance.");
        else if (plan.Instances.Count > EmbeddingPlacementApi.MaxReplicas) errors.Add($"The plan has {plan.Instances.Count} instances (at most {EmbeddingPlacementApi.MaxReplicas}).");
        if (plan.Note is { Length: > 300 }) errors.Add("The note is longer than 300 characters.");
        var devices = request.Devices.ToDictionary(d => d.Id, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var instances = plan.Instances ?? [];
        for (var i = 0; i < instances.Count && i < EmbeddingPlacementApi.MaxReplicas; i++)
        {
            var at = $"instances[{i}]";
            if (instances[i]?.Target is not { } target)
            {
                errors.Add($"{at}: no target.");
                continue;
            }
            switch (target.Kind)
            {
                case PlacementKinds.Automatic or PlacementKinds.Cpu:
                    if (target.DeviceId is not null || target.MainDeviceId is not null || target.Shares.Count > 0) errors.Add($"{at}: a {target.Kind} target names no device.");
                    if (instances.Count > 1) errors.Add($"{at}: {target.Kind} cannot be combined with other instances.");
                    break;
                case PlacementKinds.Device:
                    if (!request.GpuEnabled) errors.Add($"{at}: GPU embeddings are not possible here.");
                    if (target.DeviceId is null || !devices.TryGetValue(target.DeviceId, out var device)) errors.Add($"{at}: unknown device '{Clip(target.DeviceId)}'.");
                    else if (!device.Usable) errors.Add($"{at}: the device {device.Name} cannot be used.");
                    else if (!seen.Add(target.DeviceId)) errors.Add($"{at}: the device {device.Name} appears twice (raise its sessions instead).");
                    if (target.Shares.Count > 0 || target.MainDeviceId is not null) errors.Add($"{at}: a device target has no shares.");
                    break;
                case PlacementKinds.Split:
                    errors.Add($"{at}: embedding models cannot be split across devices; use one instance per device (replicas).");
                    break;
                default:
                    errors.Add($"{at}: unknown kind '{Clip(target.Kind)}' (known: {PlacementKinds.Automatic}, {PlacementKinds.Cpu}, {PlacementKinds.Device}).");
                    break;
            }
        }
        return errors;
    }

    private static string Clip(string? value) => value is null ? "" : value.Length > 60 ? value[..60] : value;
}
