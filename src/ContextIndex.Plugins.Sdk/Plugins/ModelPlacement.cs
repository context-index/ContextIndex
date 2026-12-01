// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// Version and limits of the <c>model-placement</c> extension point (docs/PLUGINS.md, "Model placement"). A strategy declares the
/// contract version it was built for (<see cref="IModelPlacementStrategy.ContractVersion"/>); the host accepts versions from 1 up to
/// <see cref="Version"/>. The contract only grows by new optional members within a version.
/// </summary>
public static class ModelPlacementApi
{
    /// <summary>Version of the placement contract this SDK defines.</summary>
    public const int Version = 1;
    /// <summary>Instances (replicas) one plan may create.</summary>
    public const int MaxInstances = 8;
    /// <summary>Devices one split may use.</summary>
    public const int MaxSplitDevices = 8;
    /// <summary>Extra settings fields a strategy may contribute per model.</summary>
    public const int MaxSettingFields = 16;
    /// <summary>Extra status rows per model (including the rows of its instances).</summary>
    public const int MaxStatusRows = 24;
    /// <summary>How long <see cref="IModelPlacementStrategy.PlanAsync"/> may take before the host falls back to automatic placement.</summary>
    public static readonly TimeSpan PlanTimeout = TimeSpan.FromSeconds(5);
    /// <summary>How long a routing or status call may take before the host ignores it (counted from when the plugin code starts running).</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>A strategy id: 1-80 lower-case letters and digits separated by '.', '-' or '/', e.g. <c>acme.gpu/layer-split</c>.</summary>
    public static bool IsValidStrategyId(string? id) => id is { Length: >= 1 and <= 80 } && StrategyIdPattern.IsMatch(id);

    /// <summary>A settings key: 1-40 characters <c>[a-z0-9._-]</c>.</summary>
    public static bool IsValidSettingKey(string? key) => key is { Length: >= 1 and <= 40 } && SettingKeyPattern.IsMatch(key);

    private static readonly Regex StrategyIdPattern = new("^[a-z0-9]+([./-][a-z0-9]+)*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex SettingKeyPattern = new("^[a-z0-9._-]+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

/// <summary>
/// Decides where a local chat model runs: one device, a layer split across several GPUs, or several replicas. Registered by a plugin with
/// the <c>model-placement</c> capability (<see cref="IPluginRegistration.AddModelPlacementStrategy"/>) and selected per model by an
/// administrator. The host calls <see cref="PlanAsync"/> before every load of the model, with a time limit
/// (<see cref="ModelPlacementApi.PlanTimeout"/>), validates the plan (<see cref="PlacementPlanValidator"/>) and falls back to its own
/// automatic placement when the strategy is missing, unlicensed, slow, throws or returns an invalid plan. Implementations must be
/// thread-safe, side-effect free and must not keep the request objects.
/// <para>
/// A strategy may also implement <see cref="IInstanceRouter"/> (which replica answers a question) and <see cref="IPlacementStatusProvider"/>
/// (extra rows on the model card).
/// </para>
/// </summary>
public interface IModelPlacementStrategy
{
    /// <summary>Stable id (<see cref="ModelPlacementApi.IsValidStrategyId"/>), stored in the model's settings.</summary>
    string Id { get; }

    /// <summary>Name shown in the per-model settings (English or the publisher's language).</summary>
    string DisplayName { get; }

    /// <summary>The <see cref="ModelPlacementApi.Version"/> of the SDK the strategy was built with (return the constant).</summary>
    int ContractVersion { get; }

    /// <summary>Extra per-model settings the host renders (typed fields, no components); empty for none.</summary>
    IReadOnlyList<PlacementSettingField> SettingsSchema { get; }

    /// <summary>The plan for one load of the model. Throw <see cref="PluginWorkRefusedException"/> without a valid license.</summary>
    Task<PlacementPlan> PlanAsync(PlacementRequest request, PlacementContext context, CancellationToken cancellationToken);
}

/// <summary>Chooses the instance (replica) of a model that answers the next question. Called with <see cref="ModelPlacementApi.CallTimeout"/>.</summary>
public interface IInstanceRouter
{
    /// <summary>The <see cref="InstanceLoad.InstanceId"/> to use, or null for the host's choice (the least loaded instance).</summary>
    string? Route(InstanceRoutingRequest request);
}

/// <summary>Extra status rows for the live panel's model card and instance list. Called with <see cref="ModelPlacementApi.CallTimeout"/>.</summary>
public interface IPlacementStatusProvider
{
    IReadOnlyList<PlacementStatusRow> DescribeStatus(PlacementStatusRequest request);
}

/// <summary>Kinds of <see cref="PlacementTarget"/>.</summary>
public static class PlacementKinds
{
    /// <summary>The host's automatic choice (the GPU with the most free memory, partial offload or the CPU).</summary>
    public const string Automatic = "automatic";
    /// <summary>CPU only.</summary>
    public const string Cpu = "cpu";
    /// <summary>One GPU (<see cref="PlacementTarget.DeviceId"/>).</summary>
    public const string Device = "device";
    /// <summary>A layer split across GPUs (<see cref="PlacementTarget.Shares"/>); llama.cpp's Vulkan backend supports the layer split only.</summary>
    public const string Split = "split";

    public static IReadOnlyList<string> All { get; } = [Automatic, Cpu, Device, Split];
}

/// <summary>A device's share of a layer split (ratios are relative: [3, 2] puts 60 % of the layers on the first device).</summary>
public sealed record DeviceShare(string DeviceId, double Ratio);

/// <summary>Where one instance runs.</summary>
public sealed record PlacementTarget
{
    /// <summary><see cref="PlacementKinds"/>.</summary>
    public required string Kind { get; init; }
    /// <summary>The GPU of a <see cref="PlacementKinds.Device"/> target (<see cref="PlacementDevice.Id"/>).</summary>
    public string? DeviceId { get; init; }
    /// <summary>The split's main device (small tensors and intermediate results); one of <see cref="Shares"/>.</summary>
    public string? MainDeviceId { get; init; }
    /// <summary>The devices of a split with their ratios, in priority order.</summary>
    public IReadOnlyList<DeviceShare> Shares { get; init; } = [];

    public static PlacementTarget Automatic() => new() { Kind = PlacementKinds.Automatic };
    public static PlacementTarget Cpu() => new() { Kind = PlacementKinds.Cpu };
    public static PlacementTarget Device(string deviceId) => new() { Kind = PlacementKinds.Device, DeviceId = deviceId };

    public static PlacementTarget LayerSplit(string mainDeviceId, params DeviceShare[] shares) =>
        new() { Kind = PlacementKinds.Split, MainDeviceId = mainDeviceId, Shares = shares };
}

/// <summary>One instance of a plan.</summary>
/// <param name="Weight">Relative share of the questions the default router sends to this instance (1 for all: by free slots).</param>
public sealed record PlacementInstance(PlacementTarget Target, double Weight = 1.0);

/// <summary>
/// A strategy's decision: one instance (a single device, the CPU, automatic, or a split) or several replicas, each with its own target.
/// </summary>
public sealed record PlacementPlan
{
    public required IReadOnlyList<PlacementInstance> Instances { get; init; }
    /// <summary>A short note for the model card and the log (English, at most 300 characters).</summary>
    public string? Note { get; init; }

    public static PlacementPlan Single(PlacementTarget target, string? note = null) => new() { Instances = [new PlacementInstance(target)], Note = note };

    public static PlacementPlan Replicas(IEnumerable<PlacementTarget> targets, string? note = null) =>
        new() { Instances = targets.Select(t => new PlacementInstance(t)).ToList(), Note = note };
}

/// <summary>The model to place.</summary>
/// <param name="Ref">Model reference (<c>local:qwen3-4b-q4km</c>).</param>
/// <param name="WeightBytes">Size of the weights (the GGUF file).</param>
/// <param name="Layers">Repeating layers (0: unknown).</param>
/// <param name="KeyValueCacheBytesPerSlot">Key/value cache of one parallel chat at <paramref name="ContextLength"/>.</param>
/// <param name="ParallelSlots">Parallel chats per instance (each needs its own cache).</param>
public sealed record PlacementModel(string Ref, string DisplayName, long WeightBytes, int Layers, long KeyValueCacheBytesPerSlot, int ParallelSlots, int ContextLength)
{
    /// <summary>Estimated video memory of the whole model with all its caches on GPUs.</summary>
    public long FullOffloadBytes => WeightBytes + KeyValueCacheBytesPerSlot * Math.Max(1, ParallelSlots);
}

/// <summary>A detected device (GPUs from the Vulkan probe; the CPU is always available as <see cref="PlacementTarget.Cpu"/>).</summary>
/// <param name="Id">Stable identity: <c>uuid:…</c> (Vulkan device UUID), <c>pci:…</c> or <c>name:…</c> - never the loader index.</param>
/// <param name="Kind"><c>discrete</c>, <c>integrated</c>, <c>virtual</c> or <c>other</c>.</param>
/// <param name="FreeMemoryBytes">Free memory for further models: the device's free memory minus what ContextIndex's loaded models reserve on it.</param>
/// <param name="ReservedBytes">Video memory the models ContextIndex loaded reserve on the device.</param>
/// <param name="Usable">llama.cpp can use the device (false: unsupported, or it failed before; see <paramref name="Note"/>).</param>
public sealed record PlacementDevice(string Id, string Name, string Kind, string? Vendor, long TotalMemoryBytes, long FreeMemoryBytes, long ReservedBytes, bool Usable,
    string? Note = null);

/// <summary>Where an instance of a loaded model runs now and what it reserves (for strategies that balance across devices).</summary>
public sealed record PlacementCurrentInstance(string ModelRef, string InstanceId, PlacementTarget Target, long RamBytes, IReadOnlyList<DeviceBytes> VramByDevice);

/// <summary>Bytes of video memory on one device.</summary>
public sealed record DeviceBytes(string DeviceId, long Bytes);

/// <summary>The input of <see cref="IModelPlacementStrategy.PlanAsync"/>.</summary>
public sealed record PlacementRequest
{
    /// <summary>The host's <see cref="ModelPlacementApi.Version"/>.</summary>
    public int ApiVersion { get; init; } = ModelPlacementApi.Version;
    public required PlacementModel Model { get; init; }
    public IReadOnlyList<PlacementDevice> Devices { get; init; } = [];
    /// <summary>The GPU acceleration is switched on (off: only <see cref="PlacementKinds.Cpu"/> and <see cref="PlacementKinds.Automatic"/> are valid).</summary>
    public bool GpuEnabled { get; init; } = true;
    /// <summary>The model's own device pin: a <see cref="PlacementDevice.Id"/>, <c>cpu</c>, or null (automatic).</summary>
    public string? PinnedDeviceId { get; init; }
    /// <summary>The values of the strategy's settings fields for this model (validated against <see cref="IModelPlacementStrategy.SettingsSchema"/>).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>The instances of all loaded models (this model's old instances excluded).</summary>
    public IReadOnlyList<PlacementCurrentInstance> Current { get; init; } = [];
}

/// <summary>What the host passes along with a request.</summary>
/// <param name="License">The latest license status the plugin reported to the host (null: none reported yet).</param>
/// <param name="Host">The plugin's host services (for its own license check), null on hosts without them.</param>
public sealed record PlacementContext(PluginLicenseStatus? License, IPluginHost? Host, TimeProvider Time);

/// <summary>An instance as the router sees it.</summary>
/// <param name="Running">Answers it generates now.</param>
/// <param name="Slots">Its parallel chats.</param>
public sealed record InstanceLoad(string InstanceId, PlacementTarget Target, int Running, int Slots, double Weight, double? TokensPerSecond);

/// <summary>The input of <see cref="IInstanceRouter.Route"/>: the instances with a free slot.</summary>
public sealed record InstanceRoutingRequest(string ModelRef, IReadOnlyList<InstanceLoad> Instances, int Waiting);

/// <summary>The input of <see cref="IPlacementStatusProvider.DescribeStatus"/>.</summary>
public sealed record PlacementStatusRequest(string ModelRef, IReadOnlyList<InstanceLoad> Instances, IReadOnlyDictionary<string, string> Settings);

/// <summary>A status row (label and value, plain text). With <paramref name="InstanceId"/> it belongs to that instance's line.</summary>
public sealed record PlacementStatusRow(string Label, string Value, string? InstanceId = null);

/// <summary>Types of <see cref="PlacementSettingField"/>.</summary>
public static class PlacementSettingTypes
{
    public const string Text = "text";
    /// <summary>A number within <see cref="PlacementSettingField.Min"/> and <see cref="PlacementSettingField.Max"/> (invariant culture).</summary>
    public const string Number = "number";
    /// <summary><c>true</c> or <c>false</c>.</summary>
    public const string Boolean = "boolean";
    /// <summary>One of <see cref="PlacementSettingField.Choices"/>.</summary>
    public const string Choice = "choice";
    /// <summary>A detected GPU (its <see cref="PlacementDevice.Id"/>).</summary>
    public const string Device = "device";
    /// <summary>Several GPUs, comma-separated ids.</summary>
    public const string Devices = "devices";

    public static IReadOnlyList<string> All { get; } = [Text, Number, Boolean, Choice, Device, Devices];
}

public sealed record PlacementSettingChoice(string Value, string Label);

/// <summary>A typed settings field a strategy contributes to the model's runtime settings; the host renders and validates it.</summary>
public sealed record PlacementSettingField
{
    /// <summary><see cref="ModelPlacementApi.IsValidSettingKey"/>.</summary>
    public required string Key { get; init; }
    public required string Label { get; init; }
    /// <summary><see cref="PlacementSettingTypes"/>.</summary>
    public required string Type { get; init; }
    public string? Description { get; init; }
    public string? DefaultValue { get; init; }
    public IReadOnlyList<PlacementSettingChoice> Choices { get; init; } = [];
    public double? Min { get; init; }
    public double? Max { get; init; }
    public bool Required { get; init; }
}

/// <summary>Checks plans, settings schemas and settings values (the host applies the same rules; plugins may use them in tests).</summary>
public static class PlacementPlanValidator
{
    /// <summary>Problems of a plan for a request (empty: valid).</summary>
    public static IReadOnlyList<string> Validate(PlacementPlan? plan, PlacementRequest request)
    {
        var errors = new List<string>();
        if (plan is null)
        {
            errors.Add("The plan is null.");
            return errors;
        }
        if (plan.Instances is null || plan.Instances.Count == 0) errors.Add("The plan has no instance.");
        else if (plan.Instances.Count > ModelPlacementApi.MaxInstances) errors.Add($"The plan has {plan.Instances.Count} instances (at most {ModelPlacementApi.MaxInstances}).");
        if (plan.Note is { Length: > 300 }) errors.Add("The note is longer than 300 characters.");
        var devices = request.Devices.ToDictionary(d => d.Id, StringComparer.Ordinal);
        for (var i = 0; i < (plan.Instances?.Count ?? 0) && i < ModelPlacementApi.MaxInstances; i++)
        {
            var instance = plan.Instances![i];
            var at = $"instances[{i}]";
            if (instance?.Target is not { } target)
            {
                errors.Add($"{at}: no target.");
                continue;
            }
            if (!double.IsFinite(instance.Weight) || instance.Weight <= 0 || instance.Weight > 1000) errors.Add($"{at}: the weight must be above 0 and at most 1000.");
            switch (target.Kind)
            {
                case PlacementKinds.Automatic or PlacementKinds.Cpu:
                    if (target.DeviceId is not null || target.MainDeviceId is not null || target.Shares.Count > 0) errors.Add($"{at}: a {target.Kind} target names no device.");
                    break;
                case PlacementKinds.Device:
                    if (!request.GpuEnabled) errors.Add($"{at}: GPU acceleration is off.");
                    CheckDevice(target.DeviceId, at);
                    if (target.Shares.Count > 0 || target.MainDeviceId is not null) errors.Add($"{at}: a device target has no shares.");
                    break;
                case PlacementKinds.Split:
                    if (!request.GpuEnabled) errors.Add($"{at}: GPU acceleration is off.");
                    if (target.Shares.Count is < 2 or > ModelPlacementApi.MaxSplitDevices)
                        errors.Add($"{at}: a split needs 2 to {ModelPlacementApi.MaxSplitDevices} devices.");
                    if (target.Shares.Select(s => s.DeviceId).Distinct(StringComparer.Ordinal).Count() != target.Shares.Count) errors.Add($"{at}: a device appears twice in the split.");
                    foreach (var share in target.Shares)
                    {
                        CheckDevice(share.DeviceId, at);
                        if (!double.IsFinite(share.Ratio) || share.Ratio <= 0) errors.Add($"{at}: every ratio must be a positive number.");
                    }
                    if (target.MainDeviceId is null || target.Shares.All(s => s.DeviceId != target.MainDeviceId)) errors.Add($"{at}: the main device must be one of the split's devices.");
                    if (target.DeviceId is not null) errors.Add($"{at}: a split names its devices in the shares.");
                    break;
                default:
                    errors.Add($"{at}: unknown kind '{Clip(target.Kind)}' (known: {string.Join(", ", PlacementKinds.All)}).");
                    break;
            }
        }
        return errors;

        void CheckDevice(string? id, string at)
        {
            if (id is null || !devices.TryGetValue(id, out var device)) errors.Add($"{at}: unknown device '{Clip(id)}'.");
            else if (!device.Usable) errors.Add($"{at}: the device {device.Name} cannot be used{(device.Note is null ? "" : " (" + device.Note + ")")}.");
        }
    }

    /// <summary>Problems of a strategy's settings schema (empty: valid).</summary>
    public static IReadOnlyList<string> ValidateSchema(IReadOnlyList<PlacementSettingField>? schema)
    {
        var errors = new List<string>();
        if (schema is null) return errors;
        if (schema.Count > ModelPlacementApi.MaxSettingFields) errors.Add($"At most {ModelPlacementApi.MaxSettingFields} settings fields.");
        if (schema.Select(f => f?.Key).Distinct(StringComparer.Ordinal).Count() != schema.Count) errors.Add("Settings keys must be unique.");
        foreach (var field in schema)
        {
            if (field is null) { errors.Add("A settings field is null."); continue; }
            if (!ModelPlacementApi.IsValidSettingKey(field.Key)) errors.Add($"Invalid settings key '{Clip(field.Key)}'.");
            if (string.IsNullOrWhiteSpace(field.Label) || field.Label.Length > 80) errors.Add($"{field.Key}: the label must have 1-80 characters.");
            if (field.Description is { Length: > 300 }) errors.Add($"{field.Key}: the description is longer than 300 characters.");
            if (!PlacementSettingTypes.All.Contains(field.Type)) errors.Add($"{field.Key}: unknown type '{Clip(field.Type)}'.");
            if (field.Type == PlacementSettingTypes.Choice && field.Choices.Count is 0 or > 50) errors.Add($"{field.Key}: a choice needs 1-50 choices.");
            if (field.Min is { } min && field.Max is { } max && min > max) errors.Add($"{field.Key}: min is greater than max.");
        }
        return errors;
    }

    /// <summary>Problems of the settings values against the schema: key → message (empty: valid). Unknown keys are refused.</summary>
    public static IReadOnlyDictionary<string, string> ValidateSettings(IReadOnlyList<PlacementSettingField> schema, IReadOnlyDictionary<string, string>? values,
        IReadOnlyCollection<string> deviceIds)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        values ??= new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in values.Keys.Where(k => schema.All(f => f.Key != k))) errors[key] = "Unknown setting.";
        foreach (var field in schema)
        {
            if (!values.TryGetValue(field.Key, out var value) || string.IsNullOrWhiteSpace(value))
            {
                if (field.Required && field.DefaultValue is null) errors[field.Key] = "Required.";
                continue;
            }
            if (value.Length > 500) { errors[field.Key] = "At most 500 characters."; continue; }
            var problem = field.Type switch
            {
                PlacementSettingTypes.Number => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                    ? (field.Min is { } min && number < min) || (field.Max is { } max && number > max) ? $"Between {field.Min} and {field.Max}." : null
                    : "A number.",
                PlacementSettingTypes.Boolean => value is "true" or "false" ? null : "true or false.",
                PlacementSettingTypes.Choice => field.Choices.Any(c => c.Value == value) ? null : "One of the choices.",
                PlacementSettingTypes.Device => deviceIds.Contains(value) ? null : "A detected GPU.",
                PlacementSettingTypes.Devices => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).All(deviceIds.Contains) ? null : "Detected GPUs.",
                _ => value.Any(char.IsControl) ? "No control characters." : null,
            };
            if (problem is not null) errors[field.Key] = problem;
        }
        return errors;
    }

    private static string Clip(string? value) => value is null ? "" : value.Length > 60 ? value[..60] : value;
}
