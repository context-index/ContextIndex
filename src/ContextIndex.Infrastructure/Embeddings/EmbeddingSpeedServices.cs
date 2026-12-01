// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>One passage call of the local provider: the model, where it ran, how many texts and how long it took.</summary>
/// <param name="Model">The profile's model id.</param>
/// <param name="Gpu">The GPU the call ran on; null: the CPU.</param>
/// <param name="Threads">CPU threads of the call (0 on a GPU).</param>
public sealed record EmbeddingSpeedSample(string Model, EmbeddingGpu? Gpu, int Threads, int Chunks, long Tokens, double Seconds);

/// <summary>A measurement as stored (<c>ci_settings</c> key <c>embedding-speed</c>): per machine (a hash of its name), model and device.</summary>
public sealed record StoredEmbeddingSpeed
{
    /// <summary>A hash of the machine's name: several servers that share one management database keep their own measurements.</summary>
    public string Host { get; init; } = "";
    public string Model { get; init; } = "";
    public string Device { get; init; } = "";
    public int Threads { get; init; }
    public double Chunks { get; init; }
    public double Seconds { get; init; }
    public double Tokens { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>
/// One hour of measured throughput as classes for the usage statistics: the model as a catalog id or <c>custom</c>, the device class
/// (<c>cpu</c>, <c>gpu-&lt;vendor&gt;-&lt;kind&gt;</c>) and the precision. Stored only while the usage statistics are on.
/// </summary>
public sealed record EmbeddingSpeedHour
{
    public DateTimeOffset Hour { get; init; }
    public string Model { get; init; } = "";
    public string Device { get; init; } = "";
    public string Precision { get; init; } = "";
    public double Chunks { get; init; }
    public double Seconds { get; init; }
}

/// <summary>The stored measurements and hourly classes.</summary>
public sealed record EmbeddingSpeedData
{
    public IReadOnlyList<StoredEmbeddingSpeed> Measurements { get; init; } = [];
    public IReadOnlyList<EmbeddingSpeedHour> Hours { get; init; } = [];
}

/// <summary>
/// Records the throughput of real indexing: the local provider reports every passage call of at least a few texts (one timestamp per call, no
/// work per text); the sums are kept in memory and stored every few minutes (<see cref="EmbeddingSpeedFlushService"/>) in the management
/// database. Recent calls weigh more: beyond <see cref="Window"/> chunks older sums are scaled down. While the usage statistics are on, the
/// stored hours also get throughput classes (no model or device names).
/// </summary>
public sealed class EmbeddingSpeedRecorder(IServiceScopeFactory scopes, TimeProvider time, ILogger<EmbeddingSpeedRecorder> logger)
{
    public const string Key = "embedding-speed";
    /// <summary>Chunks a stored measurement keeps (older sums are scaled down so that newer calls count).</summary>
    public const double Window = 20_000;
    /// <summary>Hours kept for the usage statistics (they are sealed hourly while the statistics are on).</summary>
    public static readonly TimeSpan HourRetention = TimeSpan.FromDays(8);
    public const int MaxHours = 2_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Lock gate = new();
    private readonly SemaphoreSlim flushGate = new(1, 1);
    private Dictionary<(string Model, string Device), Pending> pending = new();
    private Dictionary<(DateTimeOffset Hour, string Model, string Device), (double Chunks, double Seconds)> pendingHours = new();
    private (EmbeddingTypicalProject Value, DateTimeOffset At)? typical;

    /// <summary>This machine (a hash of its name; the name itself is never stored).</summary>
    public static string Host { get; } = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.MachineName.ToUpperInvariant())))[..16];

    private sealed class Pending
    {
        public string DeviceClass = "";
        public int Threads;
        public double Chunks, Seconds, Tokens;
        public DateTimeOffset At;
    }

    /// <summary>Adds one call (cheap: a lock and a few additions per call of 8 to 256 texts).</summary>
    public void Record(EmbeddingSpeedSample sample)
    {
        if (sample.Chunks <= 0 || !(sample.Seconds > 0) || !double.IsFinite(sample.Seconds) || string.IsNullOrEmpty(sample.Model)) return;
        var device = EmbeddingSpeedEstimator.DeviceKey(sample.Gpu);
        var now = time.GetUtcNow();
        var hour = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero);
        var deviceClass = EmbeddingHardwareUsage.Device(sample.Gpu);
        lock (gate)
        {
            if (!pending.TryGetValue((sample.Model, device), out var entry)) pending[(sample.Model, device)] = entry = new Pending { DeviceClass = deviceClass };
            entry.Chunks += sample.Chunks;
            entry.Seconds += sample.Seconds;
            entry.Tokens += sample.Tokens;
            entry.Threads = sample.Threads;
            entry.At = now;
            var key = (hour, sample.Model, deviceClass);
            var sums = pendingHours.GetValueOrDefault(key);
            pendingHours[key] = (sums.Chunks + sample.Chunks, sums.Seconds + sample.Seconds);
        }
    }

    /// <summary>The measurements of this machine (stored and not yet stored).</summary>
    public async Task<IReadOnlyList<EmbeddingSpeedMeasurement>> MeasurementsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await FlushAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Storing the embedding speed measurements failed; they are kept in memory");
        }
        var stored = await ReadAsync(cancellationToken);
        var result = stored.Measurements.Where(m => m.Host == Host)
            .Select(m => new EmbeddingSpeedMeasurement
            {
                Model = m.Model, Device = m.Device, Threads = m.Threads, Chunks = m.Chunks, Seconds = m.Seconds, Tokens = m.Tokens, UpdatedAt = m.UpdatedAt,
            }).ToList();
        lock (gate)
        {
            // Calls of a failed store are still in memory: shown as well.
            foreach (var ((model, device), p) in pending)
            {
                var index = result.FindIndex(m => m.Model == model && m.Device == device);
                var merged = Merge(index < 0 ? null : result[index], model, device, p.Threads, p.Chunks, p.Seconds, p.Tokens, p.At);
                if (index < 0) result.Add(merged);
                else result[index] = merged;
            }
        }
        return result;
    }

    /// <summary>Stores what was recorded since the last call (one write; nothing when nothing was recorded).</summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        await flushGate.WaitAsync(cancellationToken);
        Dictionary<(string Model, string Device), Pending> taken;
        Dictionary<(DateTimeOffset Hour, string Model, string Device), (double Chunks, double Seconds)> hours;
        lock (gate)
        {
            if (pending.Count == 0 && pendingHours.Count == 0)
            {
                flushGate.Release();
                return;
            }
            taken = pending;
            hours = pendingHours;
            pending = new();
            pendingHours = new();
        }
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var statistics = await StatisticsEnabledAsync(scope.ServiceProvider, cancellationToken);
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            var data = Read(row?.Value);
            var measurements = data.Measurements.ToList();
            foreach (var ((model, device), p) in taken)
            {
                var index = measurements.FindIndex(m => m.Host == Host && m.Model == model && m.Device == device);
                var old = index < 0 ? null : measurements[index];
                var merged = Merge(old is null ? null : new EmbeddingSpeedMeasurement
                {
                    Model = old.Model, Device = old.Device, Threads = old.Threads, Chunks = old.Chunks, Seconds = old.Seconds, Tokens = old.Tokens, UpdatedAt = old.UpdatedAt,
                }, model, device, p.Threads, p.Chunks, p.Seconds, p.Tokens, p.At);
                var stored = new StoredEmbeddingSpeed
                {
                    Host = Host, Model = model, Device = device, Threads = merged.Threads, Chunks = Math.Round(merged.Chunks, 1), Seconds = Math.Round(merged.Seconds, 3),
                    Tokens = Math.Round(merged.Tokens), UpdatedAt = merged.UpdatedAt,
                };
                if (index < 0) measurements.Add(stored);
                else measurements[index] = stored;
            }
            var stats = data.Hours.ToList();
            // Throughput classes for the usage statistics only while they are on: nothing is kept for them otherwise.
            if (statistics)
            {
                foreach (var ((hour, model, deviceClass), sums) in hours)
                {
                    var modelClass = EmbeddingThroughputUsage.Model(UsageClasses.EmbeddingModel("onnx", model));
                    var precision = EmbeddingSpeedModel.Find(model)?.Precision ?? EmbeddingPrecisions.Normalize(model);
                    var index = stats.FindIndex(h => h.Hour == hour && h.Model == modelClass && h.Device == deviceClass && h.Precision == precision);
                    var entry = index < 0 ? new EmbeddingSpeedHour { Hour = hour, Model = modelClass, Device = deviceClass, Precision = precision } : stats[index];
                    entry = entry with { Chunks = entry.Chunks + sums.Chunks, Seconds = Math.Round(entry.Seconds + sums.Seconds, 3) };
                    if (index < 0) stats.Add(entry);
                    else stats[index] = entry;
                }
            }
            var oldest = time.GetUtcNow() - HourRetention;
            stats = stats.Where(h => h.Hour >= oldest).OrderBy(h => h.Hour).TakeLast(MaxHours).ToList();
            var json = JsonSerializer.Serialize(new EmbeddingSpeedData { Measurements = measurements, Hours = stats }, Json);
            if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = "system" });
            else
            {
                row.Value = json;
                row.UpdatedAt = time.GetUtcNow();
                row.UpdatedBy = "system";
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Kept for the next attempt.
            lock (gate)
            {
                foreach (var (key, p) in taken)
                {
                    if (!pending.TryGetValue(key, out var current)) pending[key] = p;
                    else
                    {
                        current.Chunks += p.Chunks;
                        current.Seconds += p.Seconds;
                        current.Tokens += p.Tokens;
                    }
                }
                foreach (var (key, sums) in hours)
                {
                    var current = pendingHours.GetValueOrDefault(key);
                    pendingHours[key] = (current.Chunks + sums.Chunks, current.Seconds + sums.Seconds);
                }
            }
            throw;
        }
        finally
        {
            flushGate.Release();
        }
    }

    /// <summary>The typical project of the last <paramref name="maxAge"/>, or null.</summary>
    internal EmbeddingTypicalProject? CachedTypical(TimeSpan maxAge)
    {
        lock (gate) return typical is { } cached && time.GetUtcNow() - cached.At < maxAge ? cached.Value : null;
    }

    internal void CacheTypical(EmbeddingTypicalProject value)
    {
        lock (gate) typical = (value, time.GetUtcNow());
    }

    /// <summary>
    /// Adds new sums to a measurement. Beyond <see cref="Window"/> chunks the old sums are scaled down so that the new calls keep their full
    /// weight (a driver update or another load shows after a few thousand chunks).
    /// </summary>
    internal static EmbeddingSpeedMeasurement Merge(EmbeddingSpeedMeasurement? old, string model, string device, int threads, double chunks, double seconds,
        double tokens, DateTimeOffset at)
    {
        if (old is null) return new EmbeddingSpeedMeasurement { Model = model, Device = device, Threads = threads, Chunks = chunks, Seconds = seconds, Tokens = tokens, UpdatedAt = at };
        // Another thread count (the indexing CPU budget changed): the old CPU sums no longer describe this configuration.
        var keep = device == EmbeddingDeviceChoices.Cpu && old.Threads != threads ? 0
            : old.Chunks + chunks <= Window ? 1 : Math.Max(0, Window - chunks) / old.Chunks;
        return new EmbeddingSpeedMeasurement
        {
            Model = model, Device = device, Threads = threads, Chunks = old.Chunks * keep + chunks, Seconds = old.Seconds * keep + seconds,
            Tokens = old.Tokens * keep + tokens, UpdatedAt = at > old.UpdatedAt ? at : old.UpdatedAt,
        };
    }

    private async Task<EmbeddingSpeedData> ReadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        return Read((await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken))?.Value);
    }

    /// <summary>The stored data; an unreadable value counts as empty (it is replaced at the next store).</summary>
    public static EmbeddingSpeedData Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new EmbeddingSpeedData();
        try
        {
            var data = JsonSerializer.Deserialize<EmbeddingSpeedData>(json, Json) ?? new EmbeddingSpeedData();
            return data with
            {
                Measurements = (data.Measurements ?? []).Where(m => m is { Chunks: >= 0, Seconds: >= 0 } && !string.IsNullOrEmpty(m.Model) && EmbeddingDeviceChoices.IsValid(m.Device)).ToList(),
                Hours = (data.Hours ?? []).Where(h => h is { Chunks: >= 0, Seconds: >= 0 }).ToList(),
            };
        }
        catch (JsonException)
        {
            return new EmbeddingSpeedData();
        }
    }

    private static async Task<bool> StatisticsEnabledAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (services.GetService<UsageStatisticsService>() is not { } statistics) return false;
        try
        {
            return (await statistics.GetSettingsAsync(cancellationToken)).Enabled;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return false;
        }
    }
}

/// <summary>Stores the recorded embedding speeds every few minutes and when the host stops.</summary>
public sealed class EmbeddingSpeedFlushService(EmbeddingSpeedRecorder recorder, TimeProvider time, ILogger<EmbeddingSpeedFlushService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Interval, time);
            while (await timer.WaitForNextTickAsync(stoppingToken)) await FlushQuietlyAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushQuietlyAsync(cancellationToken);
    }

    private async Task FlushQuietlyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await recorder.FlushAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Storing the embedding speed measurements failed; they are kept in memory");
        }
    }
}

/// <summary>One local embedding profile on the hardware tab: where its model is to run, the expected and the measured speed there.</summary>
public sealed record EmbeddingProfileSpeed
{
    public required string ProfileId { get; init; }
    public required string DisplayName { get; init; }
    public string Model { get; init; } = "";
    public bool Enabled { get; init; }
    public bool IsDefault { get; init; }
    /// <summary>The device the model is to run on ("cpu" or "gpu:&lt;id&gt;").</summary>
    public string Device { get; init; } = EmbeddingDeviceChoices.Cpu;
    public EmbeddingDevicePlan? Plan { get; init; }
    /// <summary>The speed on <see cref="Device"/> (expected, measured).</summary>
    public EmbeddingDeviceSpeed? Planned { get; init; }
    /// <summary>The speed on every device.</summary>
    public required EmbeddingModelSpeed Speed { get; init; }
}

/// <summary>The expected indexing speed of the catalog models and of every local profile on this machine.</summary>
public sealed record EmbeddingSpeedOverview
{
    /// <summary>Chunks of the typical project the times refer to.</summary>
    public long TypicalChunks { get; init; }
    /// <summary>Projects the typical size is the average of; 0: an example size.</summary>
    public int TypicalProjects { get; init; }
    /// <summary>CPU threads while indexing (workers within the indexing CPU budget).</summary>
    public int CpuThreads { get; init; }
    public int LogicalProcessors { get; init; }
    /// <summary><see cref="CpuIsaClasses"/>.</summary>
    public string CpuIsa { get; init; } = "";
    /// <summary>Every built-in catalog model, installed or not.</summary>
    public IReadOnlyList<EmbeddingModelSpeed> Models { get; init; } = [];
    /// <summary>Every local (ONNX) profile.</summary>
    public IReadOnlyList<EmbeddingProfileSpeed> Profiles { get; init; } = [];
}

/// <summary>
/// The expected indexing speed of local embedding models on this machine (the cards and the Hardware tab of Administration › Embedding models,
/// <c>/api/v1/admin/embedding-speed</c>): <see cref="EmbeddingSpeedEstimator"/> with the detected hardware, the measurements of this machine
/// and the installation's typical project. <see cref="EstimateAsync(AccessScope, EmbeddingSpeedModel, CancellationToken)"/> estimates a model
/// that is not in the catalog (a Hugging Face search result). Read-only.
/// </summary>
public sealed class EmbeddingSpeedService(
    EmbeddingSpeedRecorder recorder, EmbeddingHardwareProbe probe, EmbeddingHardwareStore store, IEmbeddingProfileStore profiles, ContextIndexDbContext db,
    IServiceProvider services, ModelDownloadService downloads, ILogger<EmbeddingSpeedService> logger)
{
    /// <summary>How long the typical project size is reused (it needs the chunk counts of every project).</summary>
    public static readonly TimeSpan TypicalCacheTime = TimeSpan.FromMinutes(10);
    public const int MaxModelIdLength = 200;

    public async Task<EmbeddingSpeedOverview> GetOverviewAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = await probe.GetAsync(false, cancellationToken);
        var settings = await store.GetAsync(cancellationToken);
        var measurements = await recorder.MeasurementsAsync(cancellationToken);
        var typical = await TypicalAsync(cancellationToken);
        var machine = EmbeddingSpeedMachine.Current();
        var models = ModelCatalog.Models.Select(m => EmbeddingSpeedEstimator.Estimate(EmbeddingSpeedModel.FromCatalog(m), environment, machine, measurements, typical)).ToList();
        var rows = new List<EmbeddingProfileSpeed>();
        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            if (!string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase)) continue;
            var speed = models.FirstOrDefault(m => string.Equals(m.ModelId, profile.Model, StringComparison.OrdinalIgnoreCase))
                        ?? EmbeddingSpeedEstimator.Estimate(EmbeddingSpeedModel.Find(profile.Model) ?? Describe(profile), environment, machine, measurements, typical);
            var plan = EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
            var device = EmbeddingSpeedEstimator.DeviceKey(plan.Gpu);
            rows.Add(new EmbeddingProfileSpeed
            {
                ProfileId = profile.Id, DisplayName = profile.DisplayName, Model = profile.Model, Enabled = profile.Enabled, IsDefault = profile.IsDefault,
                Device = device, Plan = plan, Planned = speed.Devices.FirstOrDefault(d => d.Device == device), Speed = speed,
            });
        }
        return new EmbeddingSpeedOverview
        {
            TypicalChunks = typical.Chunks, TypicalProjects = typical.Projects, CpuThreads = machine.IndexingThreads, LogicalProcessors = machine.LogicalProcessors,
            CpuIsa = machine.Isa, Models = models, Profiles = rows,
        };
    }

    /// <summary>
    /// The expected speed of a model on every device here: a catalog model (built-in or installed) by its id, else what is known about it (a
    /// Hugging Face search result: weights, file size, precision, dimensions), clearly a rough estimate.
    /// </summary>
    public async Task<EmbeddingModelSpeed> EstimateAsync(AccessScope scope, EmbeddingSpeedModel model, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        Validate(model);
        var environment = await probe.GetAsync(false, cancellationToken);
        var measurements = await recorder.MeasurementsAsync(cancellationToken);
        var typical = await TypicalAsync(cancellationToken);
        return EmbeddingSpeedEstimator.Estimate(model, environment, EmbeddingSpeedMachine.Current(), measurements, typical);
    }

    /// <summary>
    /// <see cref="EstimateAsync(AccessScope, EmbeddingSpeedModel, CancellationToken)"/> from request values: a known model id alone uses the
    /// catalog; any described value describes the model instead.
    /// </summary>
    public Task<EmbeddingModelSpeed> EstimateAsync(AccessScope scope, string? model, long? parameters, long? bytes, string? precision, int? dimensions,
        CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (string.IsNullOrWhiteSpace(model) || model.Length > MaxModelIdLength || model.Any(char.IsControl)) throw Invalid("model");
        var described = parameters is not null || bytes is not null || precision is not null || dimensions is not null;
        var speedModel = !described && EmbeddingSpeedModel.Find(model.Trim()) is { } catalog ? catalog
            : EmbeddingSpeedModel.Describe(model.Trim(), parameters, bytes, precision ?? model, dimensions);
        return EstimateAsync(scope, speedModel, cancellationToken);
    }

    private static void Validate(EmbeddingSpeedModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Id) || model.Id.Length > MaxModelIdLength || model.Id.Any(char.IsControl)) throw Invalid("model");
        if (model.Parameters is { } p && p is <= 0 or > 1_000_000_000_000) throw Invalid("parameters");
        if (model.WeightBytes is < 0 or > 4_000_000_000_000) throw Invalid("bytes");
        if (model.Dimensions is < 0 or > 65_536) throw Invalid("dimensions");
    }

    /// <summary>A local profile whose model is not in the catalog: its installed size and its name (which often names the precision).</summary>
    private EmbeddingSpeedModel Describe(EmbeddingProfile profile)
    {
        long bytes = 0;
        try { bytes = downloads.GetState(profile.Model).InstalledBytes; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return EmbeddingSpeedModel.Describe(profile.Model, null, bytes, profile.Model, profile.Dimensions);
    }

    /// <summary>The average chunk count of the indexed projects (cached), else the example size.</summary>
    private async Task<EmbeddingTypicalProject> TypicalAsync(CancellationToken cancellationToken)
    {
        if (recorder.CachedTypical(TypicalCacheTime) is { } cached) return cached;
        var typical = EmbeddingTypicalProject.Example;
        try
        {
            var projects = await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
            if (projects.Count > 0 && services.GetService<IKnowledgeIndexReader>() is { } reader)
                typical = EmbeddingTypicalProject.Of((await reader.GetStatisticsAsync(projects, cancellationToken)).Select(s => s.Chunks));
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The chunk counts of the projects are unavailable; the speed estimate uses the example size");
        }
        recorder.CacheTypical(typical);
        return typical;
    }

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.EmbeddingSpeedAdminOnly);
    }

    private static ValidationException Invalid(string field) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [ServiceMessages.EmbeddingSpeedModelInvalid] });
}
