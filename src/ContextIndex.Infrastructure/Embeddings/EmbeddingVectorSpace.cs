using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>The device a vector comes from: <c>cpu</c> or <c>gpu:&lt;stable id&gt;</c> (the ids of the hardware choices).</summary>
public static class EmbeddingDevices
{
    public const string Cpu = "cpu";
    public const string GpuPrefix = "gpu:";

    public static string Of(EmbeddingGpu? gpu) => gpu is null ? Cpu : GpuPrefix + gpu.StableId;

    public static bool IsCpu(string? device) => device == Cpu;

    /// <summary>The GPU's stable id of a GPU device, else null.</summary>
    public static string? StableIdOf(string? device) => device is { Length: > 4 } d && d.StartsWith(GpuPrefix, StringComparison.Ordinal) ? d[GpuPrefix.Length..] : null;
}

/// <summary>
/// What happens when a local model has to embed passages on a device whose vectors differ from the vectors already in its vector space (the
/// consistency check below the threshold): a GPU fell back to the CPU (device lost, chat models need its memory, missing), or the hardware
/// choice moved the model. Vectors are never mixed silently; queries (search) always continue on the device at hand.
/// </summary>
public static class EmbeddingFallbackPolicies
{
    /// <summary>
    /// Default: embedding of passages pauses (indexing runs end with the embedding phase pending, nothing is lost), the administrators are
    /// notified, and embedding resumes by itself when the device that made the vectors is back (a new indexing run is queued).
    /// </summary>
    public const string Pause = "pause";
    /// <summary>
    /// Continue on the device at hand and remember every vector made there; when the original device is back, those vectors are deleted
    /// and embedded again there (they are approximate until then).
    /// </summary>
    public const string ContinueAndMark = "continue-mark";
    /// <summary>
    /// Switch the profile to a vector space of the device at hand (its model key changes) and embed everything again there; the previous
    /// vector space is kept for <see cref="EmbeddingVectorSpaceStore.RetentionDays"/> days, so switching back reuses it.
    /// </summary>
    public const string SwitchSpace = "switch-space";

    public const string Default = Pause;

    public static IReadOnlyList<string> All { get; } = [Pause, ContinueAndMark, SwitchSpace];

    public static bool IsValid(string? policy) => policy is Pause or ContinueAndMark or SwitchSpace;
}

/// <summary>The consistency check of a model across devices: thresholds, the probe texts and the arithmetic.</summary>
public static class EmbeddingConsistency
{
    /// <summary>Two devices produce the same vectors when the minimum cosine over the probe texts reaches this (owner decision: 0.999).</summary>
    public const double DefaultThreshold = 0.999;
    public const double MinThreshold = 0.9;
    public const double MaxThreshold = 0.999999;
    /// <summary>
    /// A device embeds batch-independently when a text's vector in a padded batch matches its vector alone to this cosine (fp16 and fp32
    /// exports: 0.999999 and better; int8 exports with dynamic quantization: 0.993).
    /// </summary>
    public const double BatchThreshold = 0.99999;
    /// <summary>Version of <see cref="ProbeTexts"/>: probes of another version are measured again.</summary>
    public const string ProbeVersion = "1";

    public static bool IsValidThreshold(double value) => double.IsFinite(value) && value is >= MinThreshold and <= MaxThreshold;

    /// <summary>
    /// The fixed probe texts: short and long, prose and source code, several languages and scripts - the shapes and token ranges real chunks
    /// have (the longest reach several hundred tokens).
    /// </summary>
    public static IReadOnlyList<string> ProbeTexts { get; } = BuildProbeTexts();

    private static string[] BuildProbeTexts()
    {
        var code = """
                   public sealed class OrderService(IOrderRepository orders, ILogger<OrderService> logger)
                   {
                       public async Task<Order> PlaceAsync(Cart cart, CancellationToken cancellationToken)
                       {
                           if (cart.Items.Count == 0) throw new InvalidOperationException("The cart is empty.");
                           var order = Order.From(cart);
                           await orders.AddAsync(order, cancellationToken);
                           logger.LogInformation("Order {Id} placed with {Count} items", order.Id, cart.Items.Count);
                           return order;
                       }
                   }
                   """;
        var prose = "Indexing reads every file of a project, splits it into chunks along its structure, and stores keywords, entities and " +
                    "relations. Semantic search compares the meaning of a question with the meaning of every chunk, so a search finds code " +
                    "and documentation that use other words than the question. ";
        return
        [
            "query: how is an order placed?",
            "Bestellungen werden erst nach der Zahlungsbestätigung versendet.",
            "Les commandes sont expédiées après la confirmation du paiement.",
            "تُشحن الطلبات بعد تأكيد الدفع.",
            "SELECT o.id, o.total FROM orders o JOIN customers c ON c.id = o.customer_id WHERE c.country = 'CH' ORDER BY o.total DESC;",
            code,
            prose,
            string.Concat(Enumerable.Repeat(prose, 4)),
            string.Concat(Enumerable.Repeat(code, 3)),
            "# Configuration\n\nSet `ContextIndex:Embeddings:Acceleration` to `Cpu` to keep every model on the processor.",
            "def fib(n):\n    a, b = 0, 1\n    for _ in range(n):\n        a, b = b, a + b\n    return a\n",
            "Η αναζήτηση βρίσκει κώδικα και τεκμηρίωση με άλλες λέξεις από την ερώτηση.",
            "Sipariş ödeme onaylandıktan sonra gönderilir; iade süresi otuz gündür.",
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>",
            "x",
            string.Concat(Enumerable.Repeat("Il modello di embedding confronta il significato delle domande con quello dei frammenti. ", 12)),
        ];
    }

    /// <summary>Minimum and mean cosine of two equally long lists of L2-normalized vectors (null when they cannot be compared).</summary>
    public static (double Min, double Mean)? Compare(IReadOnlyList<float[]> a, IReadOnlyList<float[]> b)
    {
        if (a.Count == 0 || a.Count != b.Count) return null;
        double min = 1, sum = 0;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Length != b[i].Length || a[i].Length == 0) return null;
            var cosine = Cosine(a[i], b[i]);
            min = Math.Min(min, cosine);
            sum += cosine;
        }
        return (min, sum / a.Count);
    }

    public static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            na += (double)a[i] * a[i];
            nb += (double)b[i] * b[i];
        }
        return na == 0 || nb == 0 ? 0 : dot / Math.Sqrt(na * nb);
    }

    /// <summary>The version of ONNX Runtime the probes were measured with (another version measures them again).</summary>
    public static string Runtime { get; } = typeof(Microsoft.ML.OnnxRuntime.InferenceSession).Assembly.GetName().Version?.ToString() ?? "unknown";
}

/// <summary>The probe texts embedded by one model on one device (one text per call), with whether that device embeds batch-independently.</summary>
public sealed record EmbeddingProbe
{
    public required string Model { get; init; }
    /// <summary><see cref="EmbeddingDevices"/>.</summary>
    public required string Device { get; init; }
    public string? DeviceName { get; init; }
    public string Runtime { get; init; } = EmbeddingConsistency.Runtime;
    public string ProbeVersion { get; init; } = EmbeddingConsistency.ProbeVersion;
    public DateTimeOffset MeasuredAt { get; init; }
    public int Dimensions { get; init; }
    /// <summary>The vectors, float32 little-endian, base64.</summary>
    public string Vectors { get; init; } = "";
    /// <summary>Minimum cosine between a text in one padded batch of all probe texts and the same text alone (GPUs; null on the CPU, which embeds one text per call).</summary>
    public double? BatchMinCosine { get; init; }

    /// <summary>The device embeds batch-independently (always on the CPU).</summary>
    public bool BatchIndependent => BatchMinCosine is not { } value || value >= EmbeddingConsistency.BatchThreshold;

    public float[][] Decode()
    {
        if (Dimensions <= 0 || Vectors.Length == 0) return [];
        var bytes = Convert.FromBase64String(Vectors);
        var all = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(bytes).ToArray();
        if (all.Length % Dimensions != 0) return [];
        return Enumerable.Range(0, all.Length / Dimensions).Select(i => all.AsSpan(i * Dimensions, Dimensions).ToArray()).ToArray();
    }

    public static string Encode(IReadOnlyList<float[]> vectors)
    {
        var all = vectors.SelectMany(v => v).ToArray();
        return Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(all.AsSpan()));
    }
}

/// <summary>How a vector space got its reference device.</summary>
public static class EmbeddingVectorSpaceOrigins
{
    /// <summary>The space existed before vector spaces were tracked: its device follows the rules of that time (automatic: the CPU, except models made for the GPU).</summary>
    public const string Inferred = "inferred";
    /// <summary>The device of the space's first embedding.</summary>
    public const string Established = "established";
    /// <summary>An administrator or the <see cref="EmbeddingFallbackPolicies.SwitchSpace"/> policy switched the profile to this space.</summary>
    public const string Switched = "switched";
}

/// <summary>A vector space (one model key): the device whose vectors it holds.</summary>
public sealed record EmbeddingVectorSpaceRecord
{
    public required string ModelKey { get; init; }
    public required string Model { get; init; }
    /// <summary>The profile's revision for this space (with its device marker, <see cref="EmbeddingVectorSpaceMarker"/>).</summary>
    public string? Revision { get; init; }
    public string? ProfileId { get; init; }
    /// <summary><see cref="EmbeddingDevices"/>.</summary>
    public required string ReferenceDevice { get; init; }
    public string? ReferenceDeviceName { get; init; }
    /// <summary><see cref="EmbeddingVectorSpaceOrigins"/>.</summary>
    public string Origin { get; init; } = EmbeddingVectorSpaceOrigins.Established;
    public DateTimeOffset EstablishedAt { get; init; }
    /// <summary>When a switch left this space (its vectors are kept for <see cref="EmbeddingVectorSpaceStore.RetentionDays"/> days); null: in use.</summary>
    public DateTimeOffset? RetiredAt { get; init; }
}

/// <summary>The probes and vector spaces (<c>ci_settings</c> key <c>embedding-vector-spaces</c>).</summary>
public sealed record EmbeddingVectorSpaceData
{
    /// <summary>The spaces that existed when tracking began were recorded (<see cref="EmbeddingVectorSpaceOrigins.Inferred"/>).</summary>
    public bool Initialized { get; init; }
    public IReadOnlyList<EmbeddingProbe> Probes { get; init; } = [];
    public IReadOnlyList<EmbeddingVectorSpaceRecord> Spaces { get; init; } = [];
}

/// <summary>The device marker of a profile revision: <c>&lt;revision&gt;-on-cpu</c> or <c>-on-gpu&lt;8 hex of the GPU's stable id&gt;</c>.</summary>
public static partial class EmbeddingVectorSpaceMarker
{
    public static string BaseRevision(string? revision) => Marker().Replace(revision ?? "", "");

    public static string Tag(string device) =>
        EmbeddingDevices.IsCpu(device) ? "cpu" : "gpu" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(device)))[..8];

    public static string RevisionFor(string? revision, string device) => BaseRevision(revision) is { Length: > 0 } baseRevision
        ? $"{baseRevision}-on-{Tag(device)}"
        : $"default-on-{Tag(device)}";

    [GeneratedRegex("-on-(cpu|gpu[0-9a-f]{8})$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Marker();
}

/// <summary>
/// Persistence of <see cref="EmbeddingVectorSpaceData"/>: read once, then served from memory (the provider decides under its load lock);
/// changes apply in memory at once and are written in the background, one write at a time. Without a database (tests, tools) it is memory only.
/// </summary>
public sealed class EmbeddingVectorSpaceStore(IServiceScopeFactory? scopes = null, ILogger<EmbeddingVectorSpaceStore>? logger = null)
{
    public const string Key = "embedding-vector-spaces";
    /// <summary>Days the vectors of a space a profile switched away from are kept (switching back reuses them).</summary>
    public const int RetentionDays = 30;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim loadGate = new(1, 1);
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly Lock gate = new();
    private EmbeddingVectorSpaceData data = new();
    private bool loaded = scopes is null;
    private long version;
    private Task pending = Task.CompletedTask;

    public EmbeddingVectorSpaceData Current { get { lock (gate) return data; } }

    /// <summary>Incremented by every change.</summary>
    public long Version => Interlocked.Read(ref version);

    public bool Loaded => Volatile.Read(ref loaded);

    public async Task<EmbeddingVectorSpaceData> GetAsync(CancellationToken cancellationToken = default)
    {
        if (Loaded) return Current;
        await loadGate.WaitAsync(cancellationToken);
        try
        {
            if (Loaded) return Current;
            using var scope = scopes!.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var json = (await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken))?.Value;
            var read = Read(json);
            lock (gate) data = read;
            Volatile.Write(ref loaded, true);
            return read;
        }
        finally
        {
            loadGate.Release();
        }
    }

    /// <summary>Changes the data in memory now and stores it in the background.</summary>
    public EmbeddingVectorSpaceData Update(Func<EmbeddingVectorSpaceData, EmbeddingVectorSpaceData> change)
    {
        EmbeddingVectorSpaceData saved;
        lock (gate)
        {
            saved = data = change(data);
            Interlocked.Increment(ref version);
            if (scopes is not null) pending = PersistAsync(saved);
        }
        return saved;
    }

    /// <summary>Waits for the background writes (tests, shutdown).</summary>
    public Task FlushAsync() { lock (gate) return pending; }

    private async Task PersistAsync(EmbeddingVectorSpaceData snapshot)
    {
        await writeGate.WaitAsync();
        try
        {
            // Only the newest data is written.
            if (!ReferenceEquals(snapshot, Current)) return;
            using var scope = scopes!.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key);
            var json = JsonSerializer.Serialize(snapshot, Json);
            if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = "system" });
            else
            {
                row.Value = json;
                row.UpdatedAt = DateTimeOffset.UtcNow;
                row.UpdatedBy = "system";
            }
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            (logger ?? (ILogger)NullLogger.Instance).LogWarning(ex, "The embedding vector spaces could not be stored");
        }
        finally
        {
            writeGate.Release();
        }
    }

    internal static EmbeddingVectorSpaceData Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new EmbeddingVectorSpaceData();
        try
        {
            var read = JsonSerializer.Deserialize<EmbeddingVectorSpaceData>(json, Json) ?? new EmbeddingVectorSpaceData();
            return read with
            {
                Probes = (read.Probes ?? []).Where(p => p is { Model.Length: > 0, Device.Length: > 0 }).ToList(),
                Spaces = (read.Spaces ?? []).Where(s => s is { ModelKey.Length: > 0, ReferenceDevice.Length: > 0 }).ToList(),
            };
        }
        catch (JsonException)
        {
            return new EmbeddingVectorSpaceData();
        }
    }
}

/// <summary>What the guard decided for passages on a device.</summary>
public enum EmbeddingGuardAction
{
    /// <summary>Embed: the device made the space's vectors or produces the same vectors.</summary>
    Proceed = 0,
    /// <summary>Automatic: load the model on the reference device instead (the planned one's vectors differ).</summary>
    UseReference = 1,
    /// <summary>Policy <see cref="EmbeddingFallbackPolicies.Pause"/>: no passages until the reference device is back (queries continue).</summary>
    Pause = 2,
    /// <summary>Policy <see cref="EmbeddingFallbackPolicies.ContinueAndMark"/>: embed and remember the vectors for re-embedding on the reference device.</summary>
    ProceedAndMark = 3,
    /// <summary>Policy <see cref="EmbeddingFallbackPolicies.SwitchSpace"/>: switch the profile to a space of this device (re-embeds everything).</summary>
    SwitchSpace = 4,
}

/// <summary>Why the guard decided so (codes; the UI localizes them).</summary>
public static class EmbeddingGuardReasons
{
    /// <summary>The space had no vectors yet: this device made it.</summary>
    public const string Established = "established";
    /// <summary>This device made the space's vectors.</summary>
    public const string SameDevice = "same-device";
    /// <summary>The device's vectors match the reference device's (at least the threshold).</summary>
    public const string Consistent = "consistent";
    /// <summary>The device's vectors differ from the reference device's.</summary>
    public const string Inconsistent = "inconsistent";
    /// <summary>The reference device's probe is unknown and that device is not here to measure it: treated as different.</summary>
    public const string Unmeasured = "unmeasured";
}

/// <param name="Device">The device the passages would be embedded on (<see cref="EmbeddingDevices"/>).</param>
/// <param name="Fallback">The device is not the planned one (lost, chat memory, load failure, missing).</param>
/// <param name="Available">Devices that can run the model now (the CPU and the usable GPUs).</param>
public sealed record EmbeddingGuardRequest(EmbeddingProfile Profile, EmbeddingDevicePlan Planned, string Device, string? DeviceName, bool Fallback,
    IReadOnlyCollection<string> Available);

public sealed record EmbeddingGuardVerdict
{
    public required EmbeddingGuardAction Action { get; init; }
    public required string Reason { get; init; }
    public required string ReferenceDevice { get; init; }
    public string? ReferenceDeviceName { get; init; }
    public double? MinCosine { get; init; }
    public double? MeanCosine { get; init; }
    /// <summary>The policy applied (for <see cref="EmbeddingGuardAction.Pause"/>, <see cref="EmbeddingGuardAction.ProceedAndMark"/> and <see cref="EmbeddingGuardAction.SwitchSpace"/>).</summary>
    public string? Policy { get; init; }
}

/// <summary>
/// The vector-space guard: a model key's vectors come from one reference device, and another device may add vectors only when its vectors
/// match (the probe texts' minimum cosine reaches the threshold). Probes are measured once per model, device and ONNX Runtime version (the
/// provider measures them when it loads the model: a GPU load also measures the CPU, so a later fallback is decided at once) and stored.
/// </summary>
public sealed class EmbeddingVectorGuard(EmbeddingVectorSpaceStore store, Func<EmbeddingHardwareSettings>? settings = null, TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public EmbeddingVectorSpaceStore Store => store;

    private EmbeddingHardwareSettings Settings => settings?.Invoke() ?? new EmbeddingHardwareSettings();

    /// <summary>The current probe of a model on a device (same runtime and probe version), else null.</summary>
    public EmbeddingProbe? Probe(string model, string device) => store.Current.Probes.FirstOrDefault(p =>
        string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase) && p.Device == device && p.Runtime == EmbeddingConsistency.Runtime
        && p.ProbeVersion == EmbeddingConsistency.ProbeVersion);

    public void Record(EmbeddingProbe probe) => store.Update(data => data with
    {
        Probes = [.. data.Probes.Where(p => !(string.Equals(p.Model, probe.Model, StringComparison.OrdinalIgnoreCase) && p.Device == probe.Device)), probe],
    });

    /// <summary>Minimum and mean cosine of two devices' probes of a model (null: one is not measured).</summary>
    public (double Min, double Mean)? Compare(string model, string a, string b)
    {
        if (a == b) return (1, 1);
        var first = Probe(model, a);
        var second = Probe(model, b);
        return first is null || second is null ? null : EmbeddingConsistency.Compare(first.Decode(), second.Decode());
    }

    /// <summary>The space of a model key (in use or retired), else null.</summary>
    public EmbeddingVectorSpaceRecord? Space(string modelKey) =>
        store.Current.Spaces.FirstOrDefault(s => string.Equals(s.ModelKey, modelKey, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// For an automatic plan: the reference device to keep instead of <paramref name="device"/> when this device's vectors are known to
    /// differ from the space's (the probes say so); null when the device may be used (same device, consistent, not measured yet, or no space).
    /// </summary>
    public string? AutomaticKeeps(EmbeddingProfile profile, string device)
    {
        if (Space(profile.ModelKey) is not { } space || space.ReferenceDevice == device) return null;
        return Compare(profile.Model, device, space.ReferenceDevice) is { } cosine && cosine.Min < Settings.Threshold ? space.ReferenceDevice : null;
    }

    /// <summary>
    /// Decides whether <see cref="EmbeddingGuardRequest.Device"/> may embed passages of the profile's space. <paramref name="measure"/> embeds
    /// the probe texts on a device that is not measured yet (the device at hand, or the CPU) and returns the probe (null: it cannot).
    /// </summary>
    public EmbeddingGuardVerdict Check(EmbeddingGuardRequest request, Func<string, EmbeddingProbe?> measure)
    {
        var profile = request.Profile;
        var current = Settings;
        var mine = Probe(profile.Model, request.Device) ?? Measure(request.Device);
        // A GPU load also measures the CPU, so that a later fallback to the CPU is decided without loading anything.
        if (!EmbeddingDevices.IsCpu(request.Device) && Probe(profile.Model, EmbeddingDevices.Cpu) is null) Measure(EmbeddingDevices.Cpu);
        if (Space(profile.ModelKey) is not { } space)
        {
            Establish(profile, request.Device, request.DeviceName, EmbeddingVectorSpaceOrigins.Established);
            return new EmbeddingGuardVerdict
            {
                Action = EmbeddingGuardAction.Proceed, Reason = EmbeddingGuardReasons.Established, ReferenceDevice = request.Device,
                ReferenceDeviceName = request.DeviceName,
            };
        }
        if (space.ReferenceDevice == request.Device)
            return new EmbeddingGuardVerdict
            {
                Action = EmbeddingGuardAction.Proceed, Reason = EmbeddingGuardReasons.SameDevice, ReferenceDevice = space.ReferenceDevice,
                ReferenceDeviceName = space.ReferenceDeviceName,
            };
        var reference = Probe(profile.Model, space.ReferenceDevice)
                        ?? (request.Available.Contains(space.ReferenceDevice) && EmbeddingDevices.IsCpu(space.ReferenceDevice) ? Measure(space.ReferenceDevice) : null);
        var cosine = mine is null || reference is null ? null : EmbeddingConsistency.Compare(mine.Decode(), reference.Decode());
        var verdict = new EmbeddingGuardVerdict
        {
            Action = EmbeddingGuardAction.Proceed, Reason = EmbeddingGuardReasons.Consistent, ReferenceDevice = space.ReferenceDevice,
            ReferenceDeviceName = space.ReferenceDeviceName, MinCosine = cosine?.Min, MeanCosine = cosine?.Mean,
        };
        if (cosine is { } c && c.Min >= current.Threshold) return verdict;
        verdict = verdict with { Reason = cosine is null ? EmbeddingGuardReasons.Unmeasured : EmbeddingGuardReasons.Inconsistent };
        // Automatic keeps the device that made the vectors when it is here; anything else is a fallback the policy decides.
        if (!request.Fallback && request.Planned.Choice == EmbeddingDeviceChoices.Auto && request.Available.Contains(space.ReferenceDevice))
            return verdict with { Action = EmbeddingGuardAction.UseReference };
        var policy = current.Policy;
        return verdict with
        {
            Policy = policy,
            Action = policy switch
            {
                EmbeddingFallbackPolicies.ContinueAndMark => EmbeddingGuardAction.ProceedAndMark,
                EmbeddingFallbackPolicies.SwitchSpace => EmbeddingGuardAction.SwitchSpace,
                _ => EmbeddingGuardAction.Pause,
            },
        };

        EmbeddingProbe? Measure(string device)
        {
            var probe = measure(device);
            if (probe is not null) Record(probe);
            return probe;
        }
    }

    /// <summary>Records <paramref name="device"/> as the device of the profile's current space (no-op when the space is known).</summary>
    public void Establish(EmbeddingProfile profile, string device, string? deviceName, string origin) => store.Update(data =>
        data.Spaces.Any(s => string.Equals(s.ModelKey, profile.ModelKey, StringComparison.OrdinalIgnoreCase)) ? data : data with
        {
            Spaces =
            [
                .. data.Spaces, new EmbeddingVectorSpaceRecord
                {
                    ModelKey = profile.ModelKey, Model = profile.Model, Revision = profile.Revision, ProfileId = profile.Id, ReferenceDevice = device,
                    ReferenceDeviceName = deviceName, Origin = origin, EstablishedAt = clock.GetUtcNow(),
                },
            ],
        });

    /// <summary>
    /// The revision that moves <paramref name="profile"/> to a vector space of <paramref name="device"/>: an earlier space of the same model whose
    /// vectors match the device's (kept vectors are reused), else a new device marker.
    /// </summary>
    public string RevisionFor(EmbeddingProfile profile, string device)
    {
        var baseRevision = EmbeddingVectorSpaceMarker.BaseRevision(profile.Revision);
        var threshold = Settings.Threshold;
        foreach (var space in store.Current.Spaces.Where(s => string.Equals(s.Model, profile.Model, StringComparison.OrdinalIgnoreCase)
                     && EmbeddingVectorSpaceMarker.BaseRevision(s.Revision) == baseRevision && s.ModelKey != profile.ModelKey
                     && s.ModelKey.StartsWith(profile.Provider + ":", StringComparison.OrdinalIgnoreCase)))
        {
            if (space.ReferenceDevice == device || Compare(profile.Model, device, space.ReferenceDevice) is { } c && c.Min >= threshold)
                return space.Revision ?? baseRevision;
        }
        return EmbeddingVectorSpaceMarker.RevisionFor(profile.Revision, device);
    }

    /// <summary>The profile moved from <paramref name="previousKey"/> to its current key on <paramref name="device"/>: the old space is retired, the new one recorded.</summary>
    public void Switched(EmbeddingProfile profile, string previousKey, string device, string? deviceName)
    {
        var now = clock.GetUtcNow();
        store.Update(data => data with
        {
            Spaces =
            [
                .. data.Spaces.Where(s => !string.Equals(s.ModelKey, profile.ModelKey, StringComparison.OrdinalIgnoreCase))
                    .Select(s => string.Equals(s.ModelKey, previousKey, StringComparison.OrdinalIgnoreCase) ? s with { RetiredAt = now } : s),
                new EmbeddingVectorSpaceRecord
                {
                    ModelKey = profile.ModelKey, Model = profile.Model, Revision = profile.Revision, ProfileId = profile.Id, ReferenceDevice = device,
                    ReferenceDeviceName = deviceName, Origin = EmbeddingVectorSpaceOrigins.Switched, EstablishedAt = now,
                },
            ],
        });
    }

    /// <summary>Model keys of retired spaces still within the retention (their vectors are not pruned).</summary>
    public IReadOnlyList<string> RetainedKeys() => store.Current.Spaces
        .Where(s => s.RetiredAt is { } at && clock.GetUtcNow() - at < TimeSpan.FromDays(EmbeddingVectorSpaceStore.RetentionDays))
        .Select(s => s.ModelKey).ToList();
}
