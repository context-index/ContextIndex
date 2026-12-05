// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Indexing.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// The device pool settings (<c>ci_settings</c> key <c>embedding-device-pool</c>): the administrators' device selection for embedding device
/// pools (empty: all suitable devices), what each device did in the last pool stage per model (texts, throughput, share, failures) and the
/// whole stage's throughput per model key and device set (P-26).
/// </summary>
public sealed record EmbeddingDevicePoolData
{
    /// <summary>The selected device ids (<c>cpu</c>, <c>gpu:&lt;stable id&gt;</c>); empty: all suitable devices.</summary>
    public List<string> Devices { get; init; } = [];
    public List<EmbeddingDevicePoolMeasurement> Measurements { get; init; } = [];
    /// <summary>The whole stage's throughput per model key and device set (newest first; one entry per set, a moving average).</summary>
    public List<EmbeddingDeviceSetMeasurement> SetRates { get; init; } = [];
}

/// <summary>The whole embedding stage's throughput of a device set for a model key, averaged over its recent stages.</summary>
public sealed record EmbeddingDeviceSetMeasurement
{
    public required string ModelKey { get; init; }
    /// <summary><c>single</c> (the provider's own placement) or the sorted device ids joined by <c>+</c>.</summary>
    public required string Set { get; init; }
    public List<string> Devices { get; init; } = [];
    public bool Single { get; init; }
    /// <summary>Moving average of the stages' texts per second (the newest stage weighs <see cref="EmbeddingDevicePoolStore.SetRateWeight"/>).</summary>
    public double TextsPerSecond { get; init; }
    /// <summary>Stages averaged (capped at <see cref="EmbeddingDevicePoolStore.MaxSetStages"/>).</summary>
    public int Stages { get; init; }
    /// <summary>The last stage: its texts, seconds and rate.</summary>
    public long LastTexts { get; init; }
    public double LastSeconds { get; init; }
    public double LastTextsPerSecond { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <summary>A device's outcome in the last pool stage of a model.</summary>
public sealed record EmbeddingDevicePoolMeasurement
{
    public required string Model { get; init; }
    public required string DeviceId { get; init; }
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string State { get; init; } = EmbeddingPoolDeviceStates.Active;
    public long Texts { get; init; }
    public double? TextsPerSecond { get; init; }
    public double Share { get; init; }
    public string? Reason { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <summary>The device pool settings in <c>ci_settings</c>, cached; one write at a time. The embedding stage reads them.</summary>
public sealed class EmbeddingDevicePoolStore(IServiceScopeFactory scopeFactory, ILogger<EmbeddingDevicePoolStore>? logger = null, TimeProvider? time = null)
    : IEmbeddingDevicePoolSettings
{
    public const string Key = "embedding-device-pool";
    /// <summary>Selected devices at most (more than any machine has).</summary>
    public const int MaxSelected = 16;
    /// <summary>Measurements kept (newest first; per model and device).</summary>
    public const int MaxMeasurements = 64;
    /// <summary>Device set rates kept (newest first; one per model key and set).</summary>
    public const int MaxSetRates = 64;
    /// <summary>Weight of a new stage in its set's moving average (one stage on a busy machine is noisy; the last few count).</summary>
    public const double SetRateWeight = 0.5;
    /// <summary>The count of averaged stages stops here (the average itself is exponential).</summary>
    public const int MaxSetStages = 100;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private EmbeddingDevicePoolData? cached;
    private long version;

    public long Version => Interlocked.Read(ref version);

    public async Task<EmbeddingDevicePoolData> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } current) return current;
        var before = Version;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var read = Read((await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken))?.Value);
        if (Version == before) cached = read;
        return read;
    }

    public async Task<(EmbeddingDevicePoolData Previous, EmbeddingDevicePoolData Saved)> UpdateAsync(Func<EmbeddingDevicePoolData, EmbeddingDevicePoolData> change, string actor,
        CancellationToken cancellationToken = default)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            var previous = Read(row?.Value);
            var saved = change(previous);
            var json = JsonSerializer.Serialize(saved, Json);
            if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
            else
            {
                row.Value = json;
                row.UpdatedAt = DateTimeOffset.UtcNow;
                row.UpdatedBy = actor;
            }
            await db.SaveChangesAsync(cancellationToken);
            cached = saved;
            Interlocked.Increment(ref version);
            return (previous, saved);
        }
        finally
        {
            writeGate.Release();
        }
    }

    internal static EmbeddingDevicePoolData Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new EmbeddingDevicePoolData();
        try
        {
            var read = JsonSerializer.Deserialize<EmbeddingDevicePoolData>(json, Json) ?? new EmbeddingDevicePoolData();
            // Ids edited by hand that are not valid are dropped (all devices when none is left), never an exception at load time.
            return read with
            {
                Devices = [.. (read.Devices ?? []).Where(IsValidDeviceId).Distinct(StringComparer.Ordinal).Take(MaxSelected)],
                Measurements = [.. (read.Measurements ?? []).Where(m => m is { Model.Length: > 0, DeviceId.Length: > 0 }).Take(MaxMeasurements)],
                SetRates = [.. (read.SetRates ?? []).Where(m => m is { ModelKey.Length: > 0, Set.Length: > 0, TextsPerSecond: > 0 } && double.IsFinite(m.TextsPerSecond))
                    .Select(m => m with { Devices = m.Devices ?? [] }).Take(MaxSetRates)],
            };
        }
        catch (JsonException)
        {
            return new EmbeddingDevicePoolData();
        }
    }

    /// <summary><c>cpu</c> or <c>gpu:</c> followed by a stable device id (no spaces or control characters, at most 200 characters).</summary>
    public static bool IsValidDeviceId(string? id) =>
        id == EmbeddingDevices.Cpu || (id is { Length: > 4 and <= 204 } && id.StartsWith(EmbeddingDevices.GpuPrefix, StringComparison.Ordinal) && !id.Any(char.IsControl) && !id.Contains(' '));

    async ValueTask<EmbeddingDevicePoolPreferences> IEmbeddingDevicePoolSettings.GetAsync(CancellationToken cancellationToken)
    {
        var data = await GetAsync(cancellationToken);
        return new EmbeddingDevicePoolPreferences(data.Devices.Count == 0 ? null : data.Devices,
            data.Measurements.Where(m => m.TextsPerSecond is > 0).GroupBy(m => (m.Model.ToLowerInvariant(), m.DeviceId))
                .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.At).First().TextsPerSecond!.Value))
        {
            SetRates = [.. data.SetRates.Select(m => (m.ModelKey, new EmbeddingDeviceSetRate(m.Devices, Math.Round(m.TextsPerSecond, 1))
            {
                Single = m.Single, Stages = m.Stages, Texts = m.LastTexts, MeasuredAt = m.At,
            }))],
        };
    }

    /// <summary>Stores a stage's throughput in its set's moving average (in the background; a failing write only loses the measurement).</summary>
    void IEmbeddingDevicePoolSettings.RecordSetRate(string modelKey, EmbeddingDeviceSetStage stage)
    {
        if (!stage.Counts || string.IsNullOrWhiteSpace(modelKey)) return;
        var at = (time ?? TimeProvider.System).GetUtcNow();
        _ = Task.Run(async () =>
        {
            try { await UpdateAsync(data => WithSetRate(data, modelKey, stage, at), AuditActor.System.Actor); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger?.LogDebug(ex, "The device set's throughput could not be stored");
            }
        });
    }

    /// <summary>The data with a stage's throughput averaged into its set's entry (moved to the front; at most <see cref="MaxSetRates"/> entries).</summary>
    internal static EmbeddingDevicePoolData WithSetRate(EmbeddingDevicePoolData data, string modelKey, EmbeddingDeviceSetStage stage, DateTimeOffset at)
    {
        if (!stage.Counts) return data;
        var set = stage.SetKey;
        var rate = stage.TextsPerSecond;
        var old = data.SetRates.FirstOrDefault(m => string.Equals(m.ModelKey, modelKey, StringComparison.OrdinalIgnoreCase) && m.Set == set);
        var entry = new EmbeddingDeviceSetMeasurement
        {
            ModelKey = modelKey, Set = set, Single = stage.Single, Devices = [.. stage.DeviceIds.Order(StringComparer.Ordinal)],
            TextsPerSecond = old is null ? rate : (1 - SetRateWeight) * old.TextsPerSecond + SetRateWeight * rate,
            Stages = Math.Min(MaxSetStages, (old?.Stages ?? 0) + 1),
            LastTexts = stage.Texts, LastSeconds = Math.Round(stage.Seconds, 3), LastTextsPerSecond = Math.Round(rate, 1), At = at,
        };
        return data with { SetRates = [entry, .. data.SetRates.Where(m => !ReferenceEquals(m, old)).Take(MaxSetRates - 1)] };
    }

    /// <summary>Stores a pool stage's outcome (in the background; a failing write only loses the measurement).</summary>
    void IEmbeddingDevicePoolSettings.Record(string model, IReadOnlyList<EmbeddingPoolDeviceOutcome> outcomes)
    {
        var at = (time ?? TimeProvider.System).GetUtcNow();
        var fresh = outcomes.Select(o => new EmbeddingDevicePoolMeasurement
        {
            Model = model, DeviceId = o.DeviceId, Name = o.Name, Kind = o.Kind, State = o.State, Texts = o.Texts, TextsPerSecond = o.TextsPerSecond, Share = o.Share,
            Reason = o.Reason, At = at,
        }).ToList();
        _ = Task.Run(async () =>
        {
            try
            {
                await UpdateAsync(data => data with
                {
                    Measurements =
                    [
                        // A device that was only refused keeps its last measured throughput next to the new reason.
                        .. fresh.Select(f => f.TextsPerSecond is null && data.Measurements.FirstOrDefault(m => Same(m, f)) is { TextsPerSecond: { } last }
                            ? f with { TextsPerSecond = last } : f),
                        .. data.Measurements.Where(m => !fresh.Any(f => Same(m, f))),
                    ],
                } is var next ? next with { Measurements = [.. next.Measurements.Take(MaxMeasurements)] } : data, AuditActor.System.Actor);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger?.LogDebug(ex, "The device pool's measurements could not be stored");
            }
        });
    }

    private static bool Same(EmbeddingDevicePoolMeasurement a, EmbeddingDevicePoolMeasurement b) =>
        string.Equals(a.Model, b.Model, StringComparison.OrdinalIgnoreCase) && a.DeviceId == b.DeviceId;
}

/// <summary>Why device pools are not used although a device-pool scheduler is installed.</summary>
public static class EmbeddingPoolInactiveReasons
{
    /// <summary>The configured embedding scheduler plans no device pools.</summary>
    public const string OtherScheduler = "other-scheduler";
    /// <summary>The trial of the scheduler's plugin has ended.</summary>
    public const string TrialEnded = "trial-ended";
    /// <summary>The scheduler's plugin has no usable licence.</summary>
    public const string NoLicence = "no-licence";
}

/// <summary>Why no devices are listed for the device pool.</summary>
public static class EmbeddingPoolDevicesUnavailable
{
    /// <summary>No local embedding model.</summary>
    public const string NoLocalModel = "no-local-model";
    /// <summary>The model's provider cannot open device pools.</summary>
    public const string ModelNotSupported = "model-not-supported";

    /// <summary>The English text of a code.</summary>
    public static string Describe(string code) => code switch
    {
        NoLocalModel => "Device pools need a local embedding model (ONNX).",
        ModelNotSupported => "This embedding model cannot run on several devices at once.",
        _ => code,
    };
}

/// <summary>A device-pool scheduler of an active plugin, with its licence.</summary>
public sealed record EmbeddingDevicePoolScheduler
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string PluginId { get; init; }
    public required string PluginName { get; init; }
    /// <summary>The plugin's licence state (null: no licence check registered).</summary>
    public string? LicenseState { get; init; }
    public bool Usable { get; init; }
    public bool Trial { get; init; }
    public int? TrialDaysLeft { get; init; }
}

/// <summary>A device for the device pool selection, with the last pool stage's outcome on it.</summary>
public sealed record EmbeddingDevicePoolDeviceInfo
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public string? Vendor { get; init; }
    public bool Integrated { get; init; }
    public bool Usable { get; init; }
    /// <summary>Why the device cannot be used (English).</summary>
    public string? UnusableReason { get; init; }
    /// <summary><see cref="EmbeddingPoolReasons"/>: the stable code of <see cref="UnusableReason"/> (null: none, or a text without a code).</summary>
    public string? UnusableReasonCode { get; init; }
    /// <summary>A risk of using the device (English); the device stays usable.</summary>
    public string? Warning { get; init; }
    /// <summary><see cref="EmbeddingPoolWarnings"/>: the stable code of <see cref="Warning"/> (null: no warning, or one without a code).</summary>
    public string? WarningCode { get; init; }
    public bool Reference { get; init; }
    public double? MinCosine { get; init; }
    public bool? Consistent { get; init; }
    /// <summary>Part of the selection (all devices: every usable one).</summary>
    public bool Selected { get; init; }
    public int DefaultSessions { get; init; }
    /// <summary>The last pool stage of the model on this device.</summary>
    public double? TextsPerSecond { get; init; }
    public double? Share { get; init; }
    public long? Texts { get; init; }
    public string? LastState { get; init; }
    /// <summary>Why the device was left out or taken out of that stage (English).</summary>
    public string? LastReason { get; init; }
    /// <summary><see cref="EmbeddingPoolReasons"/>: the stable code of <see cref="LastReason"/> (null: none, or a plugin's, runtime's or driver's text).</summary>
    public string? LastReasonCode { get; init; }
    public DateTimeOffset? MeasuredAt { get; init; }
}

/// <summary>Administration → Plugins → Parallel embedding: the device-pool schedulers, the configured one, the devices and the selection.</summary>
public sealed record EmbeddingDevicePoolOverview
{
    /// <summary>The configured embedding scheduler (setting EmbeddingScheduler).</summary>
    public required string ConfiguredScheduler { get; init; }
    /// <summary>The device-pool schedulers of the active plugins.</summary>
    public IReadOnlyList<EmbeddingDevicePoolScheduler> Schedulers { get; init; } = [];
    /// <summary>The configured scheduler is a device-pool scheduler whose plugin may work: embedding stages run on the selected devices.</summary>
    public bool Active { get; init; }
    /// <summary>Why device pools are not used although a device-pool scheduler is installed (English; null when active or none is installed).</summary>
    public string? Inactive { get; init; }
    /// <summary><see cref="EmbeddingPoolInactiveReasons"/>: the stable code of <see cref="Inactive"/>.</summary>
    public string? InactiveCode { get; init; }
    /// <summary>The profile whose model the devices are listed for (the default local profile, or the requested one).</summary>
    public string? ProfileId { get; init; }
    public string? Model { get; init; }
    /// <summary>Why no devices are listed (no local embedding model).</summary>
    public string? DevicesUnavailable { get; init; }
    /// <summary><see cref="EmbeddingPoolDevicesUnavailable"/>: the stable code of <see cref="DevicesUnavailable"/>.</summary>
    public string? DevicesUnavailableCode { get; init; }
    /// <summary>No selection: every suitable device is used.</summary>
    public bool AllDevices { get; init; } = true;
    public IReadOnlyList<string> Selected { get; init; } = [];
    public IReadOnlyList<EmbeddingDevicePoolDeviceInfo> Devices { get; init; } = [];
}

/// <summary>The device selection: null or empty for all suitable devices.</summary>
public sealed record SetEmbeddingDevicePoolRequest(IReadOnlyList<string>? Devices);

/// <summary>
/// The device pool administration (Administration → Plugins → Parallel embedding; API <c>/api/v1/admin/embedding-device-pool</c>; CLI
/// <c>embedding device-pool</c>): which devices an embedding device pool may use. The pools themselves come from an <c>indexing-engine</c>
/// plugin's device-pool scheduler; without one the selection is kept and has no effect.
/// </summary>
public sealed class EmbeddingDevicePoolService(EmbeddingDevicePoolStore store, IEmbeddingProfileStore profiles, IEmbeddingService embeddings, ISettingsStore settings,
    IIndexingEngineSource engine, IAuditLog audit, FeatureUsageCounters? usage = null, TimeProvider? time = null)
{
    public async Task<EmbeddingDevicePoolOverview> GetOverviewAsync(AccessScope scope, string? profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var data = await store.GetAsync(cancellationToken);
        var configured = (await settings.GetAsync(cancellationToken)).EmbeddingScheduler;
        var now = (time ?? TimeProvider.System).GetUtcNow();
        var schedulers = engine.Schedulers.Where(s => s.Scheduler is IEmbeddingDevicePoolScheduler && SafeVersion(s.Scheduler) >= IndexingEngineApi.DevicePoolsVersion)
            .Select(s =>
            {
                var license = s.Licensed ? s.License() : null;
                return new EmbeddingDevicePoolScheduler
                {
                    Id = s.Scheduler.Id, DisplayName = s.Scheduler.DisplayName, PluginId = s.PluginId, PluginName = s.PluginName,
                    LicenseState = s.Licensed ? license?.State ?? "unknown" : null, Usable = !s.Licensed || license is { IsUsable: true },
                    Trial = license?.Trial == true, TrialDaysLeft = license?.TrialDaysLeft(now),
                };
            }).ToList();
        var selectedScheduler = schedulers.FirstOrDefault(s => s.Id == configured);
        var (inactiveCode, inactive) = schedulers.Count == 0 ? ((string?)null, (string?)null)
            : selectedScheduler is null ? (EmbeddingPoolInactiveReasons.OtherScheduler,
                $"The embedding scheduler is '{configured}'; choose a device-pool scheduler ({string.Join(", ", schedulers.Select(s => s.Id))}) under Settings › Indexing performance.")
            : selectedScheduler.Usable ? (null, null)
            : selectedScheduler.LicenseState == PluginLicenseStates.TrialEnded
                ? (EmbeddingPoolInactiveReasons.TrialEnded, $"The trial of {selectedScheduler.PluginName} has ended: embeddings run on one device; the selection is kept.")
                : (EmbeddingPoolInactiveReasons.NoLicence, $"{selectedScheduler.PluginName} has no usable licence ({selectedScheduler.LicenseState}): embeddings run on one device; the selection is kept.");
        var overview = new EmbeddingDevicePoolOverview
        {
            ConfiguredScheduler = configured, Schedulers = schedulers, Active = selectedScheduler is { Usable: true }, Inactive = inactive, InactiveCode = inactiveCode,
            AllDevices = data.Devices.Count == 0, Selected = data.Devices,
        };
        var all = await profiles.ListAsync(cancellationToken);
        var profile = profileId is { Length: > 0 } ? all.FirstOrDefault(p => p.Id == profileId) : all.FirstOrDefault(p => p.IsDefault && IsLocal(p)) ?? all.FirstOrDefault(IsLocal);
        if (profileId is { Length: > 0 } && profile is null) throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (profile is null || !IsLocal(profile)) return WithoutDevices(overview, profile, EmbeddingPoolDevicesUnavailable.NoLocalModel);
        if (await embeddings.GetProviderAsync(profile.Id, cancellationToken) is not IEmbeddingDevicePoolSource { SupportsDevicePools: true } source)
            return WithoutDevices(overview, profile, EmbeddingPoolDevicesUnavailable.ModelNotSupported);
        var candidates = await source.ListPoolDevicesAsync(cancellationToken);
        var devices = candidates.Devices.Select(d =>
        {
            var last = data.Measurements.Where(m => string.Equals(m.Model, candidates.Model, StringComparison.OrdinalIgnoreCase) && m.DeviceId == d.Id).MaxBy(m => m.At);
            return new EmbeddingDevicePoolDeviceInfo
            {
                Id = d.Id, Kind = d.Kind, Name = d.Name, Vendor = d.Vendor, Integrated = d.Integrated, Usable = d.Usable, UnusableReason = d.UnusableReason, UnusableReasonCode = EmbeddingPoolReasons.CodeOf(d.UnusableReason), Warning = d.Warning, WarningCode = EmbeddingPoolWarnings.CodeOf(d.Warning),
                Reference = d.Reference, MinCosine = d.MinCosine, Consistent = d.Consistent, DefaultSessions = d.DefaultSessions,
                Selected = data.Devices.Count == 0 ? d.Usable : data.Devices.Contains(d.Id),
                TextsPerSecond = last?.TextsPerSecond, Share = last?.Share, Texts = last?.Texts, LastState = last?.State, LastReason = last?.Reason,
                LastReasonCode = EmbeddingPoolReasons.CodeOf(last?.Reason, d.Name), MeasuredAt = last?.At,
            };
        }).ToList();
        // Selected devices this machine does not have now (a removed GPU) stay listed so they can be cleared.
        foreach (var missing in data.Devices.Where(id => devices.All(d => d.Id != id)))
            devices.Add(new EmbeddingDevicePoolDeviceInfo { Id = missing, Kind = EmbeddingDevices.IsCpu(missing) ? EmbeddingPoolDeviceKinds.Cpu : EmbeddingPoolDeviceKinds.Gpu,
                Name = missing, Usable = false, UnusableReason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NotFound), UnusableReasonCode = EmbeddingPoolReasons.NotFound,
                Selected = true });
        return overview with { ProfileId = profile.Id, Model = candidates.Model, Devices = devices };
    }

    /// <summary>
    /// Sets the devices embedding device pools may use (null or empty: all suitable devices). Audited <c>indexing.embedding-device-pool-changed</c>
    /// with the selection before and after; the next embedding stage uses it.
    /// </summary>
    public async Task<EmbeddingDevicePoolOverview> SetDevicesAsync(AccessScope scope, SetEmbeddingDevicePoolRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var ids = (request.Devices ?? []).Select(d => d?.Trim() ?? "").Where(d => d.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (ids.FirstOrDefault(id => !EmbeddingDevicePoolStore.IsValidDeviceId(id)) is { } invalid)
            throw Invalid("devices", $"'{(invalid.Length > 60 ? invalid[..60] : invalid)}' is not a device id (cpu or gpu:<id>).");
        if (ids.Count > EmbeddingDevicePoolStore.MaxSelected) throw Invalid("devices", $"At most {EmbeddingDevicePoolStore.MaxSelected} devices can be selected.");
        var (previous, saved) = await store.UpdateAsync(current => current with { Devices = ids }, scope.DisplayName, cancellationToken);
        if (!previous.Devices.SequenceEqual(saved.Devices, StringComparer.Ordinal))
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "indexing.embedding-device-pool-changed", Target = "embeddings",
                Details = $"devices: {Describe(previous.Devices)} → {Describe(saved.Devices)}",
            }, cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, saved.Devices.Count == 0 ? "indexing.device-pool.selection.all" : "indexing.device-pool.selection.subset");
        }
        return await GetOverviewAsync(scope, null, cancellationToken);
    }

    private static EmbeddingDevicePoolOverview WithoutDevices(EmbeddingDevicePoolOverview overview, EmbeddingProfile? profile, string code) =>
        overview with { ProfileId = profile?.Id, Model = profile?.Model, DevicesUnavailableCode = code, DevicesUnavailable = EmbeddingPoolDevicesUnavailable.Describe(code) };

    private static string Describe(IReadOnlyList<string> devices) => devices.Count == 0 ? "all suitable devices" : string.Join(", ", devices);

    private static int SafeVersion(IEmbeddingWorkScheduler scheduler)
    {
        try { return scheduler.ContractVersion; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return 0; }
    }

    private static bool IsLocal(EmbeddingProfile profile) => string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase);

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.EmbeddingHardwareAdminOnly);
    }

    private static ValidationException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
