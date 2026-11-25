using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Where the local embedding models run: the provider asks for a profile's placement before it loads the model.</summary>
public interface IEmbeddingDevicePlanner
{
    /// <summary>Changes whenever a choice or the detected hardware changes: a loaded model whose placement differs is then reloaded.</summary>
    long Version { get; }

    ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken);

    /// <summary>The provider loaded the profile's model (where it runs and, for a fallback, why): audit and usage statistics.</summary>
    void Loaded(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution)
    {
    }

    /// <summary>A passage call of the profile's model finished (throughput measured here: the expected indexing speed).</summary>
    void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample)
    {
    }

    /// <summary>
    /// The placement a GPU plan loads with right now (called by the provider under its load lock, so it must be quick and must not call back):
    /// the plan, or the CPU with <see cref="EmbeddingHardwareReasons.GpuChatMemory"/> when the chat models on that GPU need its memory.
    /// </summary>
    EmbeddingDevicePlan Admit(EmbeddingProfile profile, EmbeddingDevicePlan plan) => plan;
}

/// <summary>The hardware choices in <c>ci_settings</c> (key <c>embedding-hardware</c>), cached; one write at a time.</summary>
public sealed class EmbeddingHardwareStore(IServiceScopeFactory scopeFactory)
{
    public const string Key = "embedding-hardware";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private EmbeddingHardwareSettings? cached;
    private long version;

    /// <summary>Incremented by every save.</summary>
    public long Version => Interlocked.Read(ref version);

    public async Task<EmbeddingHardwareSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } current) return current;
        var before = Version;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var read = Read((await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken))?.Value);
        // A read that raced with a save does not cache the older value.
        if (Version == before) cached = read;
        return read;
    }

    /// <summary>Changes the stored choices atomically (<paramref name="change"/> receives the stored value and may throw to refuse).</summary>
    public async Task<(EmbeddingHardwareSettings Previous, EmbeddingHardwareSettings Saved)> UpdateAsync(
        Func<EmbeddingHardwareSettings, EmbeddingHardwareSettings> change, string actor, CancellationToken cancellationToken = default)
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

    internal static EmbeddingHardwareSettings Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new EmbeddingHardwareSettings();
        try
        {
            var read = JsonSerializer.Deserialize<EmbeddingHardwareSettings>(json, Json) ?? new EmbeddingHardwareSettings();
            // Values edited by hand that are not valid fall back to the default (automatic), never to an exception at load time.
            return read with
            {
                Default = EmbeddingDeviceChoices.IsValid(read.Default) ? read.Default : EmbeddingDeviceChoices.Auto,
                IdleUnloadMinutes = read.IdleUnloadMinutes is { } minutes && !EmbeddingIdlePolicy.IsValid(minutes) ? null : read.IdleUnloadMinutes,
                Profiles = (read.Profiles ?? new Dictionary<string, EmbeddingDeviceSetting>())
                    .Where(p => EmbeddingDeviceChoices.IsValid(p.Value?.Device))
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
            };
        }
        catch (JsonException)
        {
            return new EmbeddingHardwareSettings();
        }
    }
}

/// <summary>
/// The native side of the GPU detection (replaced in tests): whether this build and system can embed on a GPU, with which execution provider,
/// the DXGI adapters (DirectML) and the DirectML library.
/// </summary>
public interface IEmbeddingGpuDetector
{
    /// <summary>Null when this process can embed on a GPU; otherwise why not (<see cref="EmbeddingHardwareReasons.IsPlatform"/>).</summary>
    string? GpuUnsupported();

    /// <summary>The DXGI adapters (DirectML).</summary>
    IReadOnlyList<DxgiAdapter> Adapters();

    /// <summary>The execution provider of this platform's GPUs: DirectML (one device per DXGI adapter) or CoreML (one device for the Mac).</summary>
    EmbeddingGpuBackend Backend => EmbeddingGpuBackend.DirectML;

    /// <summary>The DirectML library used or to be used (Windows builds with DirectML), else null.</summary>
    DirectMlLibrary? DirectMl() => null;
}

/// <summary>
/// This process: the ONNX Runtime build's providers, DXGI, CoreML on Apple Silicon, and the DirectML library (the one of Windows, or the
/// redistributable installed into the data directory, which is loaded here before any DirectML session exists).
/// </summary>
public sealed class SystemEmbeddingGpuDetector : IEmbeddingGpuDetector
{
    private readonly string? installed;

    public SystemEmbeddingGpuDetector(IDataPaths? paths = null, ILogger<SystemEmbeddingGpuDetector>? logger = null)
    {
        if (paths is null || !OperatingSystem.IsWindows()) return;
        DirectMlRedistributable.ApplyPendingRemoval(paths.DataDirectory, logger);
        installed = DirectMlRedistributable.InstalledDll(paths.DataDirectory);
        DirectMlRuntime.InstalledPath = installed;
        if (installed is not null && EmbeddingGpuSupport.DirectMlProvider && !DirectMlRuntime.TryLoadInstalled(installed, out var error))
            logger?.LogWarning("The DirectML redistributable in {Path} is not used: {Reason}", installed, error);
    }

    public string? GpuUnsupported() => EmbeddingGpuSupport.Evaluate(EmbeddingGpuSupport.Current(Installed)).Unsupported;

    public IReadOnlyList<DxgiAdapter> Adapters() => OperatingSystem.IsWindows() ? DxgiAdapters.Enumerate() : [];

    public EmbeddingGpuBackend Backend => OperatingSystem.IsMacOS() ? EmbeddingGpuBackend.CoreML : EmbeddingGpuBackend.DirectML;

    public DirectMlLibrary? DirectMl() => OperatingSystem.IsWindows() && EmbeddingGpuSupport.DirectMlProvider ? DirectMlRuntime.Current(Installed) : null;

    /// <summary>The installed redistributable (also one installed after this process started).</summary>
    private string? Installed => DirectMlRuntime.InstalledPath ?? installed;
}

/// <summary>
/// Detects what this build and machine offer for GPU embeddings: DirectML (Windows; the DXGI adapters matched to the chat runtime's Vulkan
/// devices when the Vulkan probe is registered, and a recent enough DirectML library) or CoreML (macOS on Apple Silicon). Detected once;
/// <c>refresh</c> detects again.
/// </summary>
public sealed class EmbeddingHardwareProbe(ContextIndexOptions options, IServiceProvider services, ILogger<EmbeddingHardwareProbe> logger,
    IEmbeddingGpuDetector detector)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private EmbeddingHardwareEnvironment? last;
    private long version;

    /// <summary>Incremented when a detection finds other GPUs than before.</summary>
    public long Version => Interlocked.Read(ref version);

    /// <summary>The last detection, or null before the first.</summary>
    public EmbeddingHardwareEnvironment? Last => last;

    public async Task<EmbeddingHardwareEnvironment> GetAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        if (!refresh && last is { } cached) return cached;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!refresh && last is { } current) return current;
            IReadOnlyList<GpuDevice> vulkan = [];
            var unsupported = detector.GpuUnsupported();
            IReadOnlyList<EmbeddingGpu> gpus = [];
            // The machine's GPUs are detected whatever this build or operating system can do with them (the Hardware tab lists them with the
            // reason they are not used): the DXGI adapters on Windows, matched to the chat runtime's Vulkan devices, else those devices.
            if (services.GetService<IGpuProbe>() is { } probe)
            {
                try { vulkan = (await probe.ProbeAsync(refresh, cancellationToken)).Devices; }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { vulkan = []; }
            }
            IReadOnlyList<DxgiAdapter> adapters = detector.Backend == EmbeddingGpuBackend.DirectML ? await Task.Run(detector.Adapters, cancellationToken) : [];
            var system = adapters.Any(a => !a.Software) ? EmbeddingHardwareResolver.Match(adapters, vulkan) : EmbeddingHardwareResolver.FromVulkan(vulkan);
            if (detector.Backend == EmbeddingGpuBackend.CoreML)
            {
                if (unsupported is null) gpus = [EmbeddingGpu.CoreMl];
            }
            // With a DirectML that is too old the GPUs are still listed (disabled, with the reason).
            else if (unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated)
            {
                gpus = EmbeddingHardwareResolver.Match(adapters, vulkan);
            }
            var detected = Environment(options.Embeddings, unsupported, gpus, detector.DirectMl(),
                unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated ? detector.Backend : null, system);
            var changed = last is not null && (!last.Gpus.SequenceEqual(detected.Gpus) || last.GpuUnsupported != detected.GpuUnsupported);
            if (last is null || changed || !last.SystemGpus.SequenceEqual(detected.SystemGpus))
            {
                if (changed) Interlocked.Increment(ref version);
                var library = detected.DirectMl is { } dml ? $"; DirectML {dml.Version ?? dml.FileVersion ?? "missing"} ({dml.Source})" : "";
                logger.LogInformation("Embedding hardware: {Gpus}", (detected.GpuUnsupported is { } reason
                    ? "CPU only (" + EmbeddingHardwareReasons.Describe(reason) + ")" + (detected.SystemGpus.Count == 0 ? ""
                        : "; GPUs not used for embeddings: " + string.Join("; ", detected.SystemGpus.Select(g => g.Name)))
                    : detected.Gpus.Count == 0 ? "no GPU adapter"
                    : string.Join("; ", detected.Gpus.Select(g => g.Backend == EmbeddingGpuBackend.CoreML
                        ? $"CoreML: {g.Name} (not verified on real hardware yet)"
                        : $"DirectML adapter {g.AdapterIndex}: {g.Name} ({g.StableId})"))) + library);
            }
            last = detected;
            return detected;
        }
        finally
        {
            gate.Release();
        }
    }

    internal static EmbeddingHardwareEnvironment Environment(EmbeddingOptions configured, string? unsupported, IReadOnlyList<EmbeddingGpu> gpus,
        DirectMlLibrary? directMl = null, EmbeddingGpuBackend? backend = null, IReadOnlyList<EmbeddingGpu>? system = null) => new()
    {
        GpuUnsupported = unsupported, Gpus = unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated ? gpus : [], DirectMl = directMl,
        SystemGpus = (unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated) && gpus.Count > 0 ? gpus : system ?? gpus,
        Backend = backend ?? gpus.FirstOrDefault()?.Backend ?? (unsupported is null or EmbeddingHardwareReasons.DirectMlOutdated ? EmbeddingGpuBackend.DirectML : null),
        Configured = configured.Acceleration, ConfiguredAdapter = configured.DeviceId, CpuThreads = OnnxEmbeddingProvider.DefaultParallelism,
    };

    /// <summary>Null when this process can embed on a GPU (DirectML on Windows, CoreML on Apple Silicon); otherwise why not.</summary>
    public static string? GpuUnsupported() => EmbeddingGpuSupport.Evaluate(EmbeddingGpuSupport.Current(DirectMlRuntime.InstalledPath)).Unsupported;

    /// <summary>True when the loaded ONNX Runtime contains the DirectML execution provider (a Windows build; the default there).</summary>
    public static bool DirectMlBuild => EmbeddingGpuSupport.DirectMlProvider;
}

/// <summary>
/// Plans from the administrators' choices (<see cref="EmbeddingHardwareStore"/>) and the detected hardware; audits a model that could not
/// use the GPU it was given (<c>embedding-hardware.fell-back</c>) and remembers where each profile's model runs (usage statistics). At load
/// time a GPU plan gives way to the chat models loaded on that GPU (<see cref="EmbeddingGpuArbitration"/>, unless
/// <c>ContextIndex:Embeddings:ShareGpuWithChat</c> is false).
/// </summary>
public sealed class EmbeddingDevicePlanner(EmbeddingHardwareStore store, EmbeddingHardwareProbe probe, IServiceScopeFactory scopes, ILogger<EmbeddingDevicePlanner> logger,
    EmbeddingSpeedRecorder? speeds = null, ContextIndexOptions? options = null, IServiceProvider? services = null)
    : IEmbeddingDevicePlanner
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, EmbeddingExecution> executions = new(StringComparer.Ordinal);

    public long Version => store.Version * 1_000_000 + probe.Version;

    /// <summary>Where each profile's model ran when it was last loaded in this process.</summary>
    public IReadOnlyDictionary<string, EmbeddingExecution> Executions => executions;

    public async ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
        EmbeddingHardwareResolver.Resolve(await probe.GetAsync(false, cancellationToken), await store.GetAsync(cancellationToken), profile.Id, profile.Model);

    public void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample) => speeds?.Record(sample);

    /// <summary>The chat runtime's reservations on the plan's GPU decide (in-memory snapshot; the chat runtime never waits for an embedding model).</summary>
    public EmbeddingDevicePlan Admit(EmbeddingProfile profile, EmbeddingDevicePlan plan)
    {
        if (plan.Gpu is not { } gpu || options?.Embeddings.ShareGpuWithChat == false) return plan;
        if (services?.GetService<ChatModelRuntime>() is not { } chat) return plan;
        if (chat.GpuReservations().FirstOrDefault(r => string.Equals(r.DeviceId, gpu.StableId, StringComparison.Ordinal)) is not { } reserved) return plan;
        return EmbeddingGpuArbitration.Admit(plan, reserved.Bytes, reserved.Models);
    }

    public void Loaded(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution)
    {
        executions[profile.Id] = execution;
        if (execution.Reason is not (EmbeddingHardwareReasons.LoadFailed or EmbeddingHardwareReasons.DeviceLost or EmbeddingHardwareReasons.DeviceMissing
            or EmbeddingHardwareReasons.GpuMemory or EmbeddingHardwareReasons.GpuChatMemory)) return;
        var details = $"{plan.Choice} ({plan.Source.ToString().ToLowerInvariant()}): {EmbeddingHardwareReasons.Describe(execution.Reason)}" +
                      (execution.Detail is { Length: > 0 } detail ? $" ({detail})" : "") + $"; runs on {execution.Status}";
        // The provider loads under its lock: the audit entry is written in the background.
        _ = Task.Run(async () =>
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                    await audit.WriteAsync(new AuditEvent
                    {
                        Actor = "system", Action = "embedding-hardware.fell-back", Target = profile.Id, Success = false,
                        Details = details.Length > 1000 ? details[..1000] : details,
                    }, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "The embedding hardware fallback of {Profile} could not be audited", profile.Id);
            }
        });
    }
}

/// <summary>
/// Plans from <c>ContextIndex:Embeddings</c> alone (no management database; the CLI, tools and tests that create a provider directly):
/// the automatic choice with the configured acceleration and adapter.
/// </summary>
public sealed class ConfiguredEmbeddingDevicePlanner(EmbeddingOptions options) : IEmbeddingDevicePlanner
{
    private readonly Lazy<EmbeddingHardwareEnvironment> environment = new(() =>
    {
        var unsupported = options.Acceleration == EmbeddingAcceleration.Cpu ? null : EmbeddingHardwareProbe.GpuUnsupported();
        IReadOnlyList<EmbeddingGpu> gpus = unsupported is not null || options.Acceleration == EmbeddingAcceleration.Cpu ? []
            : OperatingSystem.IsMacOS() ? [EmbeddingGpu.CoreMl]
            : EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), []);
        return EmbeddingHardwareProbe.Environment(options, unsupported, gpus);
    });

    public long Version => 0;

    public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
        ValueTask.FromResult(EmbeddingHardwareResolver.Resolve(environment.Value, new EmbeddingHardwareSettings(), profile.Id, profile.Model));
}

/// <summary>Where a loaded local model runs now (null fields before it is loaded).</summary>
public sealed record EmbeddingExecution
{
    public bool Loaded { get; init; }
    public bool OnGpu { get; init; }
    /// <summary>DirectML's adapter index when on the GPU (0 for CoreML).</summary>
    public int? AdapterIndex { get; init; }
    /// <summary>The execution provider when on the GPU.</summary>
    public EmbeddingGpuBackend? Backend { get; init; }
    public string? DeviceName { get; init; }
    public int Threads { get; init; }
    /// <summary><see cref="EmbeddingHardwareReasons"/> when the model runs on the CPU (or not on the chosen GPU).</summary>
    public string? Reason { get; init; }
    /// <summary>Technical detail of a failure (English, from ONNX Runtime).</summary>
    public string? Detail { get; init; }
    /// <summary>"CPU (12 threads)", "DirectML (GPU 1: …)", "CoreML (…)", with the reason of a fallback; English, as in the log.</summary>
    public string Status { get; init; } = "not loaded";
}

/// <summary>One embedding profile on the hardware page.</summary>
public sealed record EmbeddingProfileHardware
{
    public required string ProfileId { get; init; }
    public required string DisplayName { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    /// <summary>The built-in ONNX provider runs on this machine; other providers run on their server, whose hardware is chosen there.</summary>
    public bool Local { get; init; }
    public bool Enabled { get; init; }
    public bool IsDefault { get; init; }
    public string? Endpoint { get; init; }
    /// <summary>The profile's own choice; null: it follows the default.</summary>
    public string? Device { get; init; }
    public string? DeviceName { get; init; }
    /// <summary>Where the model is to run (local profiles).</summary>
    public EmbeddingDevicePlan? Plan { get; init; }
    /// <summary>Where it runs now (a loaded local model), else null.</summary>
    public EmbeddingExecution? Running { get; init; }
    /// <summary>The last unload of its model in this process (manual, idle or for a chat model), else null.</summary>
    public EmbeddingUnloadInfo? LastUnload { get; init; }
    /// <summary>When the idle unload will unload the loaded, unused model (null: not loaded, in use, or idle unload off).</summary>
    public DateTimeOffset? UnloadsAt { get; init; }
    /// <summary>The options of the profile's own choice (besides following the default), each enabled only where it can work.</summary>
    public IReadOnlyList<EmbeddingDeviceOption> Options { get; init; } = [];
}

/// <summary>Where a catalog model can run on this machine (also before it is downloaded): its sizes and every device option.</summary>
public sealed record EmbeddingModelCompatibility
{
    public required string ModelId { get; init; }
    public bool Installed { get; init; }
    public long DownloadBytes { get; init; }
    /// <summary>Estimated memory on the CPU (the session takes about twice the model's files).</summary>
    public long CpuMemoryBytes { get; init; }
    /// <summary>Estimated GPU memory (<see cref="EmbeddingHardwareResolver.GpuMemoryNeeded"/>).</summary>
    public long GpuMemoryBytes { get; init; }
    /// <summary>The catalog marks the model for the GPU (fp16).</summary>
    public bool GpuRecommended { get; init; }
    /// <summary>Where the model runs with the current default.</summary>
    public required EmbeddingDevicePlan WithDefault { get; init; }
    public IReadOnlyList<EmbeddingDeviceOption> Options { get; init; } = [];
}

/// <summary>The hardware of the local embedding models: what this build and machine offer, the default and every profile's placement.</summary>
public sealed record EmbeddingHardwareOverview
{
    public string Default { get; init; } = EmbeddingDeviceChoices.Auto;
    public string? DefaultDeviceName { get; init; }
    /// <summary>A GPU can be chosen now.</summary>
    public bool GpuSelectable { get; init; }
    /// <summary>
    /// Why no GPU can be chosen: <see cref="EmbeddingHardwareReasons.UnsupportedOs"/>, <see cref="EmbeddingHardwareReasons.NoDirectMl"/>,
    /// <see cref="EmbeddingHardwareReasons.ConfigurationCpu"/> or <see cref="EmbeddingHardwareReasons.NoDevice"/>; null when one can.
    /// </summary>
    public string? GpuUnavailableReason { get; init; }
    /// <summary>This build contains the DirectML execution provider (Windows).</summary>
    public bool DirectMlBuild { get; init; }
    /// <summary>The execution provider of the GPUs (DirectML on Windows, CoreML on Apple Silicon), else null (CPU only).</summary>
    public EmbeddingGpuBackend? Backend { get; init; }
    /// <summary>The DirectML library and whether the redistributable is needed or installed (Windows builds with DirectML), else null.</summary>
    public DirectMlStatus? DirectMl { get; init; }
    /// <summary><c>ContextIndex:Embeddings:Acceleration</c> (Auto, Cpu, DirectML).</summary>
    public string Configured { get; init; } = nameof(EmbeddingAcceleration.Auto);
    public int? ConfiguredAdapter { get; init; }
    public int CpuThreads { get; init; }
    public IReadOnlyList<EmbeddingGpu> Gpus { get; init; } = [];
    /// <summary>
    /// Every GPU of the machine, also those this build or operating system cannot use for embeddings (then <see cref="GpuUnavailableReason"/>
    /// says why): never empty when the machine has a GPU that DXGI or the chat runtime's Vulkan probe found.
    /// </summary>
    public IReadOnlyList<EmbeddingGpu> DetectedGpus { get; init; } = [];
    /// <summary>The GPU the automatic choice uses, when a GPU can be chosen.</summary>
    public string? AutomaticGpu { get; init; }
    public IReadOnlyList<EmbeddingProfileHardware> Profiles { get; init; } = [];
    /// <summary>The options of the default (GPU options enabled when a GPU can be chosen; models that cannot use it run on the CPU).</summary>
    public IReadOnlyList<EmbeddingDeviceOption> DefaultOptions { get; init; } = [];
    /// <summary>Every catalog model: where it can run here, installed or not.</summary>
    public IReadOnlyList<EmbeddingModelCompatibility> Catalog { get; init; } = [];
    /// <summary>The idle time that applies: a loaded local model is unloaded after so many minutes without use (0: never).</summary>
    public int IdleUnloadMinutes { get; init; }
    /// <summary>The administrators' own idle time (null: the configured one applies).</summary>
    public int? IdleUnloadOwn { get; init; }
    /// <summary><c>ContextIndex:Embeddings:IdleUnloadMinutes</c> (the default).</summary>
    public int IdleUnloadConfigured { get; init; }
    /// <summary><c>ContextIndex:Embeddings:ShareGpuWithChat</c>: idle embedding models make room for chat models on a shared GPU.</summary>
    public bool ShareGpuWithChat { get; init; }
}

/// <summary>The idle time of the local embedding models in a request: minutes (0: never), or null for the configured default.</summary>
public sealed record SetEmbeddingIdleUnloadRequest(int? Minutes);

/// <summary>The result of an idle-time change.</summary>
public sealed record EmbeddingIdleUnloadResult
{
    /// <summary>The administrators' own value (null: the configured default applies).</summary>
    public int? Own { get; init; }
    /// <summary>The idle time that applies now (0: never).</summary>
    public int Minutes { get; init; }
    public bool Changed { get; init; }
}

/// <summary>When a hardware change takes effect.</summary>
public static class EmbeddingHardwareApplies
{
    /// <summary>Nothing changed.</summary>
    public const string Unchanged = "unchanged";
    /// <summary>No affected model is loaded: the next use loads it on the new hardware.</summary>
    public const string NextUse = "next-use";
    /// <summary>A loaded model moves: it is reloaded at its next embedding call (a running indexing run continues on the new hardware).</summary>
    public const string Reload = "reload";
}

/// <summary>The result of a hardware change.</summary>
public sealed record EmbeddingHardwareChangeResult
{
    public string? Device { get; init; }
    public string? DeviceName { get; init; }
    public bool Changed { get; init; }
    /// <summary><see cref="EmbeddingHardwareApplies"/>.</summary>
    public string Applies { get; init; } = EmbeddingHardwareApplies.Unchanged;
}

/// <summary>The result of unloading a local embedding model.</summary>
public sealed record EmbeddingUnloadResult
{
    public required string ProfileId { get; init; }
    /// <summary>The model was loaded and is unloaded now (false: it was not loaded).</summary>
    public bool Unloaded { get; init; }
    /// <summary>Where it ran ("CPU (12 threads)", "DirectML (GPU 0: …)"; English, as in the log), when it was loaded.</summary>
    public string? Was { get; init; }
}

/// <summary>A device choice in a request: "auto", "cpu", "gpu:&lt;stable id&gt;" or (a profile) null to follow the default.</summary>
public sealed record SetEmbeddingDeviceRequest(string? Device);

/// <summary>
/// The administrators' view and changes of the embedding hardware (the "Hardware" tab of Administration › Embedding models and
/// <c>/api/v1/admin/embedding-hardware</c>). Changes are validated against what the build and machine offer and audited
/// (<c>embedding-hardware.default-changed</c>, <c>embedding-hardware.profile-changed</c>); they apply without a restart.
/// </summary>
public sealed class EmbeddingHardwareService(
    EmbeddingHardwareStore store, EmbeddingHardwareProbe probe, IEmbeddingProfileStore profiles, EmbeddingService embeddings, IAuditLog audit,
    ModelDownloadService downloads, IDataPaths paths, ContextIndexOptions options)
{
    public async Task<EmbeddingHardwareOverview> GetOverviewAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = await probe.GetAsync(refresh, cancellationToken);
        var settings = await store.GetAsync(cancellationToken);
        var rows = new List<EmbeddingProfileHardware>();
        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            var local = IsLocal(profile);
            var own = local && settings.Profiles.TryGetValue(profile.Id, out var setting) ? setting : null;
            var model = local ? MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as IResidentEmbeddingModel : null;
            var residency = model?.Residency ?? EmbeddingResidency.None;
            var running = residency is { Loaded: true, Execution.Loaded: true } ? residency.Execution : null;
            rows.Add(new EmbeddingProfileHardware
            {
                ProfileId = profile.Id, DisplayName = profile.DisplayName, Provider = profile.Provider, Model = profile.Model, Local = local,
                Enabled = profile.Enabled, IsDefault = profile.IsDefault, Endpoint = local ? null : profile.Endpoint,
                Device = own?.Device, DeviceName = own?.DeviceName,
                Plan = local ? EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model) : null, Running = running,
                LastUnload = residency.LastUnload, UnloadsAt = residency.UnloadsAt(settings.IdleMinutes(options.Embeddings)),
                Options = local ? EmbeddingHardwareResolver.Options(environment, profile.Model) : [],
            });
        }
        // The built-in models and those installed from Hugging Face.
        var catalog = ModelCatalog.Available.Select(model => Compatibility(environment, settings, model.Id, new EmbeddingModelTraits(model.PreferGpu, model.TotalBytes),
            Installed(model.Id))).ToList();
        return new EmbeddingHardwareOverview
        {
            Default = settings.Default, DefaultDeviceName = settings.DefaultDeviceName, GpuSelectable = environment.GpuSelectable,
            GpuUnavailableReason = UnavailableReason(environment), DirectMlBuild = environment.Backend == EmbeddingGpuBackend.DirectML,
            Backend = environment.Backend,
            DirectMl = environment.Backend == EmbeddingGpuBackend.DirectML && (environment.DirectMl is not null || environment.GpuUnsupported is not null)
                ? DirectMlRedistributable.Status(environment, paths.DataDirectory, System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture,
                    !string.Equals(options.Embeddings.DirectMlFeed, "off", StringComparison.OrdinalIgnoreCase))
                : null,
            Configured = environment.Configured.ToString(), ConfiguredAdapter = environment.ConfiguredAdapter, CpuThreads = environment.CpuThreads,
            Gpus = environment.Gpus, DetectedGpus = environment.SystemGpus, AutomaticGpu = environment.GpuSelectable ? environment.AutomaticGpu?.Name : null, Profiles = rows,
            DefaultOptions = EmbeddingHardwareResolver.Options(environment, null), Catalog = catalog,
            IdleUnloadMinutes = settings.IdleMinutes(options.Embeddings), IdleUnloadOwn = settings.IdleUnloadMinutes,
            IdleUnloadConfigured = EmbeddingIdlePolicy.Clamp(options.Embeddings.IdleUnloadMinutes), ShareGpuWithChat = options.Embeddings.ShareGpuWithChat,
        };
    }

    /// <summary>
    /// Sets the idle time of all local embedding models: minutes without use after which a loaded model is unloaded (0: never; at most a
    /// week), or null for <c>ContextIndex:Embeddings:IdleUnloadMinutes</c>. Audited <c>embedding-hardware.idle-unload-changed</c> (old → new);
    /// applies at the next check (within a minute), without a restart.
    /// </summary>
    public async Task<EmbeddingIdleUnloadResult> SetIdleUnloadAsync(AccessScope scope, int? minutes, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (minutes is { } value && !EmbeddingIdlePolicy.IsValid(value)) throw Invalid("minutes", ServiceMessages.EmbeddingIdleUnloadRange);
        var (previous, saved) = await store.UpdateAsync(current => current with { IdleUnloadMinutes = minutes }, scope.DisplayName, cancellationToken);
        var changed = previous.IdleUnloadMinutes != saved.IdleUnloadMinutes;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.idle-unload-changed", Target = "embeddings",
                Details = $"{DescribeIdle(previous)} → {DescribeIdle(saved)}",
            }, cancellationToken);
        }
        return new EmbeddingIdleUnloadResult { Own = saved.IdleUnloadMinutes, Minutes = saved.IdleMinutes(options.Embeddings), Changed = changed };
    }

    /// <summary>"15 min", "never" or "default (15 min)".</summary>
    private string DescribeIdle(EmbeddingHardwareSettings settings)
    {
        static string Text(int minutes) => minutes == 0 ? "never" : $"{minutes} min";
        return settings.IdleUnloadMinutes is { } own ? Text(own) : $"default ({Text(settings.IdleMinutes(options.Embeddings))})";
    }

    /// <summary>
    /// Where a model that is not installed yet can run here: a Hugging Face export before its download (its size and whether its precision
    /// is made for the GPU), with the same rules as the catalog models.
    /// </summary>
    public async Task<EmbeddingModelCompatibility> GetCompatibilityAsync(AccessScope scope, string modelId, EmbeddingModelTraits traits, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var environment = await probe.GetAsync(false, cancellationToken);
        var settings = await store.GetAsync(cancellationToken);
        return Compatibility(environment, settings, modelId, traits, Installed(modelId));
    }

    private static EmbeddingModelCompatibility Compatibility(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, string modelId,
        EmbeddingModelTraits traits, bool installed) => new()
    {
        ModelId = modelId, Installed = installed, DownloadBytes = traits.Bytes, CpuMemoryBytes = 2 * traits.Bytes,
        GpuMemoryBytes = EmbeddingHardwareResolver.GpuMemoryNeeded(traits.Bytes), GpuRecommended = traits.GpuRecommended,
        WithDefault = EmbeddingHardwareResolver.Resolve(environment, settings.Default, EmbeddingDeviceSource.Default, modelId, traits),
        Options = EmbeddingHardwareResolver.Options(environment, modelId, traits),
    };

    private bool Installed(string modelId)
    {
        try { return downloads.GetState(modelId).Installed; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Sets the default of all local embedding models ("auto", "cpu" or "gpu:&lt;id&gt;").</summary>
    public async Task<EmbeddingHardwareChangeResult> SetDefaultAsync(AccessScope scope, string? device, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var choice = EmbeddingDeviceChoices.Normalize(device) ?? throw Invalid("device", ServiceMessages.EmbeddingDeviceInvalid);
        var settings = await store.GetAsync(cancellationToken);
        var name = await ValidateAsync(choice, null, settings.Default, settings.DefaultDeviceName, "device", cancellationToken);
        var (previous, saved) = await store.UpdateAsync(current => current with { Default = choice, DefaultDeviceName = name }, scope.DisplayName, cancellationToken);
        var changed = previous.Default != saved.Default;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.default-changed", Target = "embeddings",
                Details = $"{Describe(previous.Default, previous.DefaultDeviceName)} → {Describe(saved.Default, saved.DefaultDeviceName)}",
            }, cancellationToken);
        }
        return new EmbeddingHardwareChangeResult
        {
            Device = saved.Default, DeviceName = saved.DefaultDeviceName, Changed = changed,
            Applies = !changed ? EmbeddingHardwareApplies.Unchanged : await AppliesAsync(previous, saved, null, cancellationToken),
        };
    }

    /// <summary>Sets one local profile's own choice; null follows the default.</summary>
    public async Task<EmbeddingHardwareChangeResult> SetProfileAsync(AccessScope scope, string profileId, string? device, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var choice = EmbeddingDeviceChoices.Normalize(device);
        var settings = await store.GetAsync(cancellationToken);
        var stored = settings.Profiles.GetValueOrDefault(profile.Id);
        string? name = null;
        if (choice is not null) name = await ValidateAsync(choice, profile.Model, stored?.Device, stored?.DeviceName, "device", cancellationToken);
        var (previous, saved) = await store.UpdateAsync(current =>
        {
            var own = new Dictionary<string, EmbeddingDeviceSetting>(current.Profiles, StringComparer.Ordinal);
            if (choice is null) own.Remove(profile.Id);
            else own[profile.Id] = new EmbeddingDeviceSetting { Device = choice, DeviceName = name };
            return current with { Profiles = own };
        }, scope.DisplayName, cancellationToken);
        var before = previous.Profiles.GetValueOrDefault(profile.Id);
        var after = saved.Profiles.GetValueOrDefault(profile.Id);
        var changed = before?.Device != after?.Device;
        if (changed)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-hardware.profile-changed", Target = profile.Id,
                Details = $"{Describe(before?.Device, before?.DeviceName)} → {Describe(after?.Device, after?.DeviceName)}",
            }, cancellationToken);
        }
        return new EmbeddingHardwareChangeResult
        {
            Device = after?.Device, DeviceName = after?.DeviceName, Changed = changed,
            Applies = !changed ? EmbeddingHardwareApplies.Unchanged : await AppliesAsync(previous, saved, profile.Id, cancellationToken),
        };
    }

    /// <summary>
    /// Unloads the model of a local profile and frees its memory (its ONNX Runtime sessions; audited <c>embedding-profile.model-unloaded</c>
    /// with where it ran): calls that run now finish first, and the next use loads it again where it is planned. A model that is not loaded
    /// stays so (<see cref="EmbeddingUnloadResult.Unloaded"/> false, still audited).
    /// </summary>
    public async Task<EmbeddingUnloadResult> UnloadAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await profiles.GetAsync(profileId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
        if (!IsLocal(profile)) throw Invalid("profileId", ServiceMessages.EmbeddingDeviceNotLocal);
        var model = MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) as IResidentEmbeddingModel;
        var unload = model?.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo
        {
            Kind = EmbeddingUnloadKinds.Manual, At = DateTimeOffset.UtcNow, Actor = scope.DisplayName,
        }, OnlyIdle: false));
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.model-unloaded", Target = profile.Id,
            Details = unload is not null ? $"{profile.Model}: loaded, {unload.Was} → not loaded" : $"{profile.Model}: not loaded → not loaded (nothing to unload)",
        }, cancellationToken);
        return new EmbeddingUnloadResult { ProfileId = profile.Id, Unloaded = unload is not null, Was = unload?.Was };
    }

    /// <summary>Forgets the own choice of a deleted profile (a new profile with the same id starts with the default).</summary>
    public async Task ForgetProfileAsync(string profileId, string actor, CancellationToken cancellationToken)
    {
        if ((await store.GetAsync(cancellationToken)).For(profileId) is null) return;
        await store.UpdateAsync(current => current with
        {
            Profiles = current.Profiles.Where(p => p.Key != profileId).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        }, actor, cancellationToken);
    }

    /// <summary>Whether a loaded model moves to other hardware (it is then reloaded at its next call) or the change waits for the next use.</summary>
    private async Task<string> AppliesAsync(EmbeddingHardwareSettings previous, EmbeddingHardwareSettings saved, string? onlyProfile, CancellationToken cancellationToken)
    {
        var environment = await probe.GetAsync(false, cancellationToken);
        foreach (var profile in await profiles.ListAsync(cancellationToken))
        {
            if (!IsLocal(profile) || (onlyProfile is not null && profile.Id != onlyProfile)) continue;
            if (MeteredEmbeddingProvider.Unwrap(embeddings.Cached(profile.Id)) is not OnnxEmbeddingProvider { Execution.Loaded: true }) continue;
            var before = EmbeddingHardwareResolver.Resolve(environment, previous, profile.Id, profile.Model).PlacementKey;
            var after = EmbeddingHardwareResolver.Resolve(environment, saved, profile.Id, profile.Model).PlacementKey;
            if (before != after) return EmbeddingHardwareApplies.Reload;
        }
        return EmbeddingHardwareApplies.NextUse;
    }

    /// <summary>
    /// Checks a choice against the build, the configuration, the detected GPUs and (for a profile) the model: only options that can work
    /// are accepted. Returns the GPU's name for a GPU choice.
    /// </summary>
    private async Task<string?> ValidateAsync(string choice, string? model, string? stored, string? storedName, string field, CancellationToken cancellationToken)
    {
        if (!EmbeddingDeviceChoices.IsValid(choice)) throw Invalid(field, ServiceMessages.EmbeddingDeviceInvalid);
        if (EmbeddingDeviceChoices.DeviceIdOf(choice) is not { } id) return null;
        var environment = await probe.GetAsync(false, cancellationToken);
        if (environment.Gpus.FirstOrDefault(g => g.StableId == id) is { } gpu)
        {
            if (!environment.GpuSelectable) throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingGpuUnavailable, EmbeddingHardwareReasons.Describe(UnavailableReason(environment))));
            if (EmbeddingHardwareResolver.Options(environment, model).FirstOrDefault(o => o.Choice == choice) is { Enabled: false, Reason: { } reason })
                throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingGpuUnavailable, EmbeddingHardwareReasons.Describe(reason)));
            return gpu.Name;
        }
        // A chosen GPU that is missing now (removed, not detected) may stay chosen; it cannot be chosen anew.
        if (choice == stored) return storedName;
        if (!environment.GpuSelectable) throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingGpuUnavailable, EmbeddingHardwareReasons.Describe(UnavailableReason(environment))));
        throw Invalid(field, ServiceMessages.Format(ServiceMessages.EmbeddingDeviceNotDetected, id));
    }

    private static string? UnavailableReason(EmbeddingHardwareEnvironment environment) =>
        environment.GpuUnsupported ?? (environment.Configured == EmbeddingAcceleration.Cpu ? EmbeddingHardwareReasons.ConfigurationCpu
            : environment.Gpus.Count == 0 ? EmbeddingHardwareReasons.NoDevice : null);

    private static bool IsLocal(EmbeddingProfile profile) => string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase);

    private static string Describe(string? choice, string? name) => choice switch
    {
        null => "default",
        _ when EmbeddingDeviceChoices.DeviceIdOf(choice) is not null && name is { Length: > 0 } => $"{choice} ({name})",
        _ => choice,
    };

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.EmbeddingHardwareAdminOnly);
    }

    private static ValidationException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
