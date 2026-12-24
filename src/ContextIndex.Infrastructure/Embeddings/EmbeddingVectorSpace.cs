// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Engine.Embeddings.Onnx;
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

    /// <summary>
    /// Minimum and mean cosine of two probes, compared by ContextIndex Engine (<see cref="EmbeddingProbeRecord.CompareWith"/>). The engine keeps no
    /// record of a device with a vector that has no direction; such a probe is compared here, with the same arithmetic.
    /// </summary>
    public static (double Min, double Mean)? Compare(EmbeddingProbe a, EmbeddingProbe b)
    {
        var (first, second) = (a.Decode(), b.Decode());
        if (a.Dimensions != b.Dimensions || Record(first) is not { } mine || Record(second) is not { } other) return Compare(first, second);
        var cosines = mine.CompareWith(other);
        return (Math.Min(1, cosines.Min), cosines.Mean);
    }

    /// <summary>The vectors with the texts they belong to; null for another number of vectors and for a vector that cannot be used.</summary>
    private static EmbeddingProbeRecord? Record(float[][] vectors) =>
        vectors.Length != ProbeTexts.Count || vectors.Any(v => !v.All(float.IsFinite) || v.All(x => x == 0)) ? null
            : new EmbeddingProbeRecord(ProbeTexts, Array.ConvertAll(vectors, v => new ReadOnlyMemory<float>(v)));

    /// <summary>The cosine of two vectors of the same length, computed by ContextIndex Engine; 0 when one of them has no direction.</summary>
    public static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b) => VectorPooling.CosineSimilarity(a, b);

    /// <summary>The version of ONNX Runtime the probes were measured with (another version measures them again).</summary>
    public static string Runtime { get; } = typeof(Microsoft.ML.OnnxRuntime.InferenceSession).Assembly.GetName().Version?.ToString() ?? "unknown";
}

/// <summary>
/// The periodic checks of the vector spaces (administrators' settings, <see cref="EmbeddingHardwareSettings.SpotCheckHours"/> and
/// <see cref="EmbeddingHardwareSettings.DeviceGoneDays"/>).
/// </summary>
public static class EmbeddingVectorChecks
{
    /// <summary>A loaded model's probe texts are embedded again and compared with its space's vectors once a week by default.</summary>
    public const int DefaultSpotCheckHours = 168;
    /// <summary>At most once a year; 0 turns the periodic spot check off (driver, runtime and machine changes still measure again).</summary>
    public const int MaxSpotCheckHours = 8760;
    /// <summary>The device that made a space's vectors may be missing this many days before the administrators are asked what to do.</summary>
    public const int DefaultDeviceGoneDays = 7;
    public const int MinDeviceGoneDays = 1;
    public const int MaxDeviceGoneDays = 365;

    public static bool IsValidSpotCheckHours(int? hours) => hours is null or >= 0 and <= MaxSpotCheckHours;

    public static bool IsValidDeviceGoneDays(int? days) => days is null or >= MinDeviceGoneDays and <= MaxDeviceGoneDays;
}

/// <summary>What changed between two probes of a device (codes; the UI localizes them): the reason the probe texts were embedded again.</summary>
public static class EmbeddingProbeChanges
{
    /// <summary>The data folder runs on another machine (another processor, other GPUs).</summary>
    public const string Machine = "machine";
    /// <summary>The operating system was updated (on Windows it brings DirectML; on macOS CoreML).</summary>
    public const string Os = "os";
    /// <summary>The GPU driver was updated (or rolled back).</summary>
    public const string Driver = "driver";
    /// <summary>ContextIndex ships another ONNX Runtime version.</summary>
    public const string Runtime = "runtime";
    /// <summary>ContextIndex uses other probe texts.</summary>
    public const string ProbeVersion = "probe-version";

    public static IReadOnlyList<string> All { get; } = [Machine, Os, Driver, Runtime, ProbeVersion];

    /// <summary>
    /// The first difference of two probes' identities (machine, OS, driver, runtime, probe texts), else null. A part the earlier probe does not
    /// know (probes stored before it was recorded) is no difference.
    /// </summary>
    public static string? Between(EmbeddingProbe? before, EmbeddingProbe? after)
    {
        if (before is null || after is null) return null;
        if (before.Machine is not null && before.Machine != after.Machine) return Machine;
        if (before.Os is not null && before.Os != after.Os) return Os;
        if (before.Driver is not null && before.Driver != after.Driver) return Driver;
        if (before.Runtime != after.Runtime) return Runtime;
        return before.ProbeVersion != after.ProbeVersion ? ProbeVersion : null;
    }
}

/// <summary>
/// The identity of the machine and devices a probe is measured on: a probe is current only while the machine, the operating system and the
/// device's driver are the ones it was measured with; otherwise the probe texts are embedded again and compared with the space's vectors.
/// </summary>
public interface IEmbeddingDeviceIdentities
{
    /// <summary>A fingerprint of this machine (16 hex digits of a SHA-256; the machine's own id never leaves it).</summary>
    string Machine { get; }

    /// <summary>The operating system and its version.</summary>
    string Os { get; }

    /// <summary>The driver of a device now: a GPU's driver version; null for the CPU, a device that is not here, or when unknown.</summary>
    string? Driver(string device);
}

/// <summary>This machine: the operating system's machine id (hashed), its description and the GPU drivers the last hardware detection found.</summary>
public sealed class SystemEmbeddingDeviceIdentities(Func<EmbeddingHardwareEnvironment?>? environment = null) : IEmbeddingDeviceIdentities
{
    private static readonly Lazy<string> Fingerprint = new(MachineFingerprint.Compute);

    public string Machine => Fingerprint.Value;

    public string Os { get; } = System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim();

    public string? Driver(string device) => EmbeddingDevices.IsCpu(device) ? null
        : environment?.Invoke()?.Gpus.FirstOrDefault(g => EmbeddingDevices.Of(g) == device)?.DriverVersion;
}

/// <summary>
/// A stable fingerprint of the machine: the operating system's machine id (Windows <c>MachineGuid</c>, Linux <c>/etc/machine-id</c>, macOS
/// <c>IOPlatformUUID</c>), else the machine name, hashed (SHA-256, 16 hex digits). Moving the data folder to another machine changes it.
/// </summary>
public static class MachineFingerprint
{
    public static string Compute()
    {
        var id = ReadMachineId();
        if (string.IsNullOrWhiteSpace(id)) id = "name:" + Environment.MachineName;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("contextindex-machine|" + id.Trim().ToLowerInvariant())))[..16];
    }

    private static string? ReadMachineId()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string;
            if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
                foreach (var path in new[] { "/etc/machine-id", "/var/lib/dbus/machine-id" })
                    if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } text) return text;
            if (OperatingSystem.IsMacOS())
            {
                using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/sbin/ioreg", "-rd1 -c IOPlatformExpertDevice")
                {
                    RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
                });
                if (process is null) return null;
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(2000);
                var match = Regex.Match(output, "\"IOPlatformUUID\"\\s*=\\s*\"([^\"]+)\"", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                return match.Success ? match.Groups[1].Value : null;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Unreadable: the machine name stands in.
        }
        return null;
    }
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
    /// <summary>The GPU driver it was measured with (null: the CPU, or unknown).</summary>
    public string? Driver { get; init; }
    /// <summary>The operating system it was measured on.</summary>
    public string? Os { get; init; }
    /// <summary>The fingerprint of the machine it was measured on (<see cref="MachineFingerprint"/>).</summary>
    public string? Machine { get; init; }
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
    /// <summary>The data folder moved to another machine, whose device produces the same vectors: that device stands in for the original one.</summary>
    public const string Rehomed = "rehomed";
}

/// <summary>Why the guard checked a space's vectors (codes; the UI localizes them).</summary>
public static class EmbeddingVectorCheckTriggers
{
    /// <summary>The model loaded on a device (the first measurement there, or a device other than the one that made the vectors).</summary>
    public const string Load = "load";
    /// <summary>The driver, ONNX Runtime, operating system or machine changed: the probe texts were embedded again.</summary>
    public const string Reprobe = "re-probe";
    /// <summary>The periodic spot check (<see cref="EmbeddingHardwareSettings.SpotCheckHours"/>).</summary>
    public const string SpotCheck = "spot-check";
    /// <summary>An administrator asked for a check.</summary>
    public const string Manual = "manual";
}

/// <summary>The last comparison of a device's vectors with the vectors a space holds.</summary>
public sealed record EmbeddingVectorCheck
{
    public DateTimeOffset At { get; init; }
    /// <summary><see cref="EmbeddingDevices"/>.</summary>
    public required string Device { get; init; }
    public string? DeviceName { get; init; }
    /// <summary>Minimum cosine over the probe texts (null: could not be compared).</summary>
    public double? MinCosine { get; init; }
    public bool Consistent { get; init; }
    /// <summary><see cref="EmbeddingVectorCheckTriggers"/>.</summary>
    public string Trigger { get; init; } = EmbeddingVectorCheckTriggers.Load;
    /// <summary><see cref="EmbeddingProbeChanges"/>: what changed since the space's vectors were made (a re-probe), else null.</summary>
    public string? Change { get; init; }
}

/// <summary>What an administrator is asked to decide about a space whose device is gone (codes; the UI localizes them).</summary>
public static class EmbeddingVectorSpaceDecisionKinds
{
    /// <summary>The data folder runs on another machine and the device that made the vectors is not here (or the vectors differ here).</summary>
    public const string MachineChanged = "machine-changed";
    /// <summary>The device that made the vectors has been missing for <see cref="EmbeddingHardwareSettings.DeviceGoneDays"/> days.</summary>
    public const string DeviceGone = "device-gone";
}

/// <summary>The answers to a pending decision (API and UI).</summary>
public static class EmbeddingVectorSpaceDecisions
{
    /// <summary>Switch the space to a device here: every chunk is embedded again; the old vectors are kept for 30 days.</summary>
    public const string ReEmbedHere = "re-embed-here";
    /// <summary>Continue on the device at hand and mark its vectors (they are embedded again if the original device ever returns).</summary>
    public const string ContinueAndMark = "continue-mark";
    /// <summary>Keep waiting for the device: asked again after the same number of days.</summary>
    public const string KeepWaiting = "keep-waiting";

    public static IReadOnlyList<string> All { get; } = [ReEmbedHere, ContinueAndMark, KeepWaiting];

    public static bool IsValid(string? decision) => decision is ReEmbedHere or ContinueAndMark or KeepWaiting;
}

/// <summary>A decision the administrators are asked for (shown on the Hardware tab and notified).</summary>
public sealed record EmbeddingVectorSpaceDecision
{
    /// <summary><see cref="EmbeddingVectorSpaceDecisionKinds"/>.</summary>
    public required string Kind { get; init; }
    public DateTimeOffset Since { get; init; }
    /// <summary>The device that made the vectors.</summary>
    public string? Device { get; init; }
    public string? DeviceName { get; init; }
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
    /// <summary>
    /// The vectors as the space holds them: the probe of the reference device when it made them (with its driver, runtime, operating system and
    /// machine). Every later probe - another device, a new driver, a spot check - is compared with it. Null for a space recorded before.
    /// </summary>
    public EmbeddingProbe? ReferenceProbe { get; init; }
    /// <summary>The fingerprint of the machine whose device made the vectors (<see cref="MachineFingerprint"/>).</summary>
    public string? Machine { get; init; }
    /// <summary>The fallback policy an administrator chose for this space in a decision (continue-mark), else null (the global one applies).</summary>
    public string? Policy { get; init; }
    /// <summary>The last comparison of a device's vectors with this space's (load, re-probe, spot check).</summary>
    public EmbeddingVectorCheck? LastCheck { get; init; }
    /// <summary>Since when the reference device is missing on this machine (null: it is here).</summary>
    public DateTimeOffset? ReferenceMissingSince { get; init; }
    /// <summary>The decision the administrators are asked for, else null.</summary>
    public EmbeddingVectorSpaceDecision? Decision { get; init; }
    /// <summary>"Keep waiting": no decision is asked for before this moment.</summary>
    public DateTimeOffset? WaitUntil { get; init; }
}

/// <summary>The probes and vector spaces (<c>ci_settings</c> key <c>embedding-vector-spaces</c>).</summary>
public sealed record EmbeddingVectorSpaceData
{
    /// <summary>The spaces that existed when tracking began were recorded (<see cref="EmbeddingVectorSpaceOrigins.Inferred"/>).</summary>
    public bool Initialized { get; init; }
    public IReadOnlyList<EmbeddingProbe> Probes { get; init; } = [];
    public IReadOnlyList<EmbeddingVectorSpaceRecord> Spaces { get; init; } = [];
}

/// <summary>
/// The device marker of a profile revision: <c>&lt;revision&gt;-on-cpu</c> or <c>-on-gpu&lt;8 hex of the GPU's stable id&gt;</c>, with
/// <c>-g&lt;n&gt;</c> for a later space of the same device (re-embedded after a driver update or a move to another machine).
/// </summary>
public static partial class EmbeddingVectorSpaceMarker
{
    public static string BaseRevision(string? revision) => Marker().Replace(revision ?? "", "");

    public static string Tag(string device) =>
        EmbeddingDevices.IsCpu(device) ? "cpu" : "gpu" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(device)))[..8];

    public static string RevisionFor(string? revision, string device, int generation = 1) =>
        (BaseRevision(revision) is { Length: > 0 } baseRevision ? baseRevision : "default") + $"-on-{Tag(device)}" + (generation > 1 ? $"-g{generation}" : "");

    [GeneratedRegex("-on-(cpu|gpu[0-9a-f]{8})(-g[0-9]{1,4})?$", RegexOptions.CultureInvariant, 1000)]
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
            var next = change(data);
            if (ReferenceEquals(next, data)) return data;
            saved = data = next;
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
                Spaces = (read.Spaces ?? []).Where(s => s is { ModelKey.Length: > 0, ReferenceDevice.Length: > 0 })
                    .Select(s => s with
                    {
                        Policy = EmbeddingFallbackPolicies.IsValid(s.Policy) ? s.Policy : null,
                        ReferenceProbe = s.ReferenceProbe is { Model.Length: > 0, Device.Length: > 0 } probe ? probe : null,
                        LastCheck = s.LastCheck is { Device.Length: > 0 } check ? check : null,
                        Decision = s.Decision is { Kind: EmbeddingVectorSpaceDecisionKinds.MachineChanged or EmbeddingVectorSpaceDecisionKinds.DeviceGone } decision ? decision : null,
                    }).ToList(),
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
    /// <summary>
    /// The device that made the vectors now produces other vectors than the space holds: its driver, ONNX Runtime, the operating system or the
    /// machine changed (a re-probe or a spot check below the threshold).
    /// </summary>
    public const string Drifted = "drifted";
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
    /// <summary><see cref="EmbeddingProbeChanges"/>: the device's probe was measured again because this changed (a re-probe), else null.</summary>
    public string? Change { get; init; }
    /// <summary>The previous identity of the device's probe (driver, runtime, OS) when it was measured again, for the audit entry.</summary>
    public string? ChangedFrom { get; init; }
    public string? ChangedTo { get; init; }
    /// <summary><see cref="EmbeddingVectorCheckTriggers"/> of a comparison, else null (same device, nothing compared).</summary>
    public string? Trigger { get; init; }
    /// <summary>A decision was raised for the space (<see cref="EmbeddingVectorSpaceDecisionKinds"/>): the administrators are notified.</summary>
    public string? DecisionRaised { get; init; }
    /// <summary>The space moved to this machine's device, whose vectors match (<see cref="EmbeddingVectorSpaceOrigins.Rehomed"/>).</summary>
    public bool Rehomed { get; init; }
}

/// <summary>Something the periodic watch of the vector spaces found (audited and notified by the service).</summary>
/// <param name="Kind"><see cref="EmbeddingVectorSpaceDecisionKinds"/> of a raised decision.</param>
public sealed record EmbeddingVectorSpaceWatchEvent(EmbeddingProfile Profile, EmbeddingVectorSpaceRecord Space, string Kind);

/// <summary>
/// The vector-space guard: a model key's vectors come from one reference device, and another device may add vectors only when its vectors
/// match (the probe texts' minimum cosine reaches the threshold). Probes are measured once per model, device, driver, operating system,
/// machine and ONNX Runtime version (the provider measures them when it loads the model: a GPU load also measures the CPU, so a later fallback
/// is decided at once) and stored. Every comparison is made against the space's reference probe - the vectors as they were made - so a new
/// driver, runtime or machine that changes the reference device's own vectors is caught too (<see cref="EmbeddingGuardReasons.Drifted"/>).
/// </summary>
public sealed class EmbeddingVectorGuard(EmbeddingVectorSpaceStore store, Func<EmbeddingHardwareSettings>? settings = null, TimeProvider? time = null,
    IEmbeddingDeviceIdentities? identities = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public EmbeddingVectorSpaceStore Store => store;

    /// <summary>The identity of this machine and its devices (null: tests and tools without one; every probe then counts as current).</summary>
    public IEmbeddingDeviceIdentities? Identities => identities;

    private EmbeddingHardwareSettings Settings => settings?.Invoke() ?? new EmbeddingHardwareSettings();

    private string? Machine => identities?.Machine;

    /// <summary>
    /// The current probe of a model on a device: same runtime and probe version, measured on this machine and operating system, with the
    /// device's present driver (any driver while it is not known, e.g. the GPU is not here). Else null.
    /// </summary>
    public EmbeddingProbe? Probe(string model, string device)
    {
        var driver = identities?.Driver(device);
        return store.Current.Probes.FirstOrDefault(p =>
            string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase) && p.Device == device && p.Runtime == EmbeddingConsistency.Runtime
            && p.ProbeVersion == EmbeddingConsistency.ProbeVersion && p.Machine == Machine && p.Os == identities?.Os && (driver is null || p.Driver == driver));
    }

    /// <summary>The newest probe of a model on a device, whatever it was measured with.</summary>
    public EmbeddingProbe? LatestProbe(string model, string device) => store.Current.Probes.Where(p =>
        string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase) && p.Device == device).MaxBy(p => p.MeasuredAt);

    /// <summary>Stores a probe (stamped with this machine, operating system and the device's driver) as the device's current one.</summary>
    public EmbeddingProbe Record(EmbeddingProbe probe)
    {
        var stamped = Stamp(probe);
        store.Update(data => data with
        {
            Probes = [.. data.Probes.Where(p => !(string.Equals(p.Model, stamped.Model, StringComparison.OrdinalIgnoreCase) && p.Device == stamped.Device)), stamped],
        });
        return stamped;
    }

    private EmbeddingProbe Stamp(EmbeddingProbe probe) => identities is null ? probe : probe with
    {
        Machine = probe.Machine ?? identities.Machine, Os = probe.Os ?? identities.Os, Driver = probe.Driver ?? identities.Driver(probe.Device),
    };

    /// <summary>Minimum and mean cosine of two devices' probes of a model (null: one is not measured).</summary>
    public (double Min, double Mean)? Compare(string model, string a, string b)
    {
        if (a == b) return (1, 1);
        var first = Probe(model, a);
        var second = Probe(model, b);
        return first is null || second is null ? null : EmbeddingConsistency.Compare(first, second);
    }

    /// <summary>
    /// A device's current vectors compared with the vectors a space holds: its reference probe, else (spaces recorded before) the reference
    /// device's current probe. Null when one is not measured.
    /// </summary>
    public (double Min, double Mean)? CompareWithSpace(EmbeddingVectorSpaceRecord space, string device)
    {
        var mine = Probe(space.Model, device);
        var reference = space.ReferenceProbe ?? Probe(space.Model, space.ReferenceDevice);
        if (mine is null || reference is null) return space.ReferenceDevice == device && space.ReferenceProbe is null ? (1, 1) : null;
        return EmbeddingConsistency.Compare(mine, reference);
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
        return CompareWithSpace(space, device) is { } cosine && cosine.Min < Settings.Threshold ? space.ReferenceDevice : null;
    }

    /// <summary>
    /// Decides whether <see cref="EmbeddingGuardRequest.Device"/> may embed passages of the profile's space. <paramref name="measure"/> embeds
    /// the probe texts on a device that is not measured yet (the device at hand, or the CPU) and returns the probe (null: it cannot). The device
    /// at hand is measured again when its driver, the runtime, the operating system or the machine changed, or when the periodic spot check
    /// is due (<paramref name="remeasure"/>), and compared with the vectors the space holds.
    /// </summary>
    public EmbeddingGuardVerdict Check(EmbeddingGuardRequest request, Func<string, EmbeddingProbe?> measure, bool remeasure = false)
    {
        var profile = request.Profile;
        var current = Settings;
        var space = Space(profile.ModelKey);
        if (space is not null) space = Adopt(space);
        var previous = LatestProbe(profile.Model, request.Device);
        var stored = remeasure ? null : Probe(profile.Model, request.Device);
        var mine = stored ?? Measure(request.Device);
        // A GPU load also measures the CPU, so that a later fallback to the CPU is decided without loading anything.
        if (!EmbeddingDevices.IsCpu(request.Device) && Probe(profile.Model, EmbeddingDevices.Cpu) is null) Measure(EmbeddingDevices.Cpu);
        if (space is null)
        {
            Establish(profile, request.Device, request.DeviceName, EmbeddingVectorSpaceOrigins.Established, mine);
            return new EmbeddingGuardVerdict
            {
                Action = EmbeddingGuardAction.Proceed, Reason = EmbeddingGuardReasons.Established, ReferenceDevice = request.Device,
                ReferenceDeviceName = request.DeviceName,
            };
        }
        var sameDevice = space.ReferenceDevice == request.Device;
        var moved = space.Machine is { } machine && Machine is { } here && machine != here;
        var reference = space.ReferenceProbe ?? Probe(profile.Model, space.ReferenceDevice)
                        ?? (!moved && request.Available.Contains(space.ReferenceDevice) && EmbeddingDevices.IsCpu(space.ReferenceDevice) ? Measure(space.ReferenceDevice) : null);
        var verdict = new EmbeddingGuardVerdict
        {
            Action = EmbeddingGuardAction.Proceed, Reason = EmbeddingGuardReasons.SameDevice, ReferenceDevice = space.ReferenceDevice,
            ReferenceDeviceName = space.ReferenceDeviceName,
        };
        // The device that made the vectors, with the driver, runtime, system and machine it made them with: nothing to compare.
        if (sameDevice && !moved && (reference is null || mine is null || !remeasure && EmbeddingProbeChanges.Between(reference, mine) is null))
        {
            if (space.ReferenceProbe is null && mine is not null) SetReference(space.ModelKey, mine);
            return verdict;
        }
        var cosine = mine is null || reference is null ? null : EmbeddingConsistency.Compare(mine, reference);
        var change = sameDevice || moved ? EmbeddingProbeChanges.Between(reference, mine) : stored is null ? EmbeddingProbeChanges.Between(previous, mine) : null;
        var trigger = remeasure ? EmbeddingVectorCheckTriggers.SpotCheck
            : stored is null && change is not null ? EmbeddingVectorCheckTriggers.Reprobe : EmbeddingVectorCheckTriggers.Load;
        var consistent = cosine is { } value && value.Min >= current.Threshold;
        RecordCheck(space.ModelKey, request.Device, request.DeviceName, cosine, consistent, trigger, change);
        var changedFrom = change is null ? null : Describe(sameDevice || moved ? reference : previous, change);
        verdict = verdict with
        {
            Reason = sameDevice ? EmbeddingGuardReasons.SameDevice : EmbeddingGuardReasons.Consistent, MinCosine = cosine?.Min, MeanCosine = cosine?.Mean, Change = change, ChangedFrom = changedFrom,
            ChangedTo = change is null ? null : Describe(mine, change), Trigger = trigger,
        };
        if (consistent)
        {
            // Another machine whose device produces the same vectors: that device stands in for the original one from now on.
            if (moved && (sameDevice || !request.Available.Contains(space.ReferenceDevice)))
            {
                Rehome(space.ModelKey, request.Device, request.DeviceName);
                verdict = verdict with { Rehomed = true, ReferenceDevice = request.Device, ReferenceDeviceName = request.DeviceName };
            }
            return verdict;
        }
        verdict = verdict with
        {
            Reason = sameDevice ? EmbeddingGuardReasons.Drifted : cosine is null ? EmbeddingGuardReasons.Unmeasured : EmbeddingGuardReasons.Inconsistent,
        };
        // Automatic keeps the device that made the vectors when it is here; anything else is a fallback the policy decides.
        if (!sameDevice && !moved && !request.Fallback && request.Planned.Choice == EmbeddingDeviceChoices.Auto && request.Available.Contains(space.ReferenceDevice))
            return verdict with { Action = EmbeddingGuardAction.UseReference };
        // On another machine whose device makes other vectors the administrators decide what to do (the policy applies meanwhile).
        if (moved && RaiseDecision(space.ModelKey, EmbeddingVectorSpaceDecisionKinds.MachineChanged)) verdict = verdict with { DecisionRaised = EmbeddingVectorSpaceDecisionKinds.MachineChanged };
        return Apply(verdict, Space(space.ModelKey)?.Policy ?? current.Policy);

        EmbeddingProbe? Measure(string device)
        {
            var probe = measure(device);
            return probe is null ? null : Record(probe);
        }
    }

    /// <summary>
    /// The periodic or manual spot check of a loaded model: <paramref name="fresh"/> (the probe texts embedded again on the device it runs on)
    /// is compared with the vectors the space holds and stored as the device's current probe; below the threshold the policy applies.
    /// </summary>
    public EmbeddingGuardVerdict SpotCheck(EmbeddingProfile profile, EmbeddingProbe fresh, string? deviceName, string trigger = EmbeddingVectorCheckTriggers.SpotCheck)
    {
        var stamped = Record(fresh);
        var space = Space(profile.ModelKey) is { } known ? Adopt(known) : null;
        if (space is null)
            return new EmbeddingGuardVerdict { Action = EmbeddingGuardAction.Proceed, Reason = EmbeddingGuardReasons.Established, ReferenceDevice = fresh.Device, Trigger = trigger };
        var reference = space.ReferenceProbe ?? Probe(profile.Model, space.ReferenceDevice);
        if (space.ReferenceProbe is null && space.ReferenceDevice == fresh.Device) SetReference(space.ModelKey, reference = stamped);
        var cosine = reference is null ? null : EmbeddingConsistency.Compare(stamped, reference);
        var consistent = cosine is { } value && value.Min >= Settings.Threshold;
        var sameDevice = space.ReferenceDevice == fresh.Device;
        var change = EmbeddingProbeChanges.Between(reference, stamped);
        RecordCheck(space.ModelKey, fresh.Device, deviceName, cosine, consistent, trigger, sameDevice ? change : null);
        var verdict = new EmbeddingGuardVerdict
        {
            Action = EmbeddingGuardAction.Proceed, Reason = sameDevice ? EmbeddingGuardReasons.SameDevice : EmbeddingGuardReasons.Consistent,
            ReferenceDevice = space.ReferenceDevice, ReferenceDeviceName = space.ReferenceDeviceName, MinCosine = cosine?.Min, MeanCosine = cosine?.Mean,
            Trigger = trigger, Change = sameDevice ? change : null,
        };
        if (consistent) return verdict;
        return Apply(verdict with { Reason = sameDevice ? EmbeddingGuardReasons.Drifted : cosine is null ? EmbeddingGuardReasons.Unmeasured : EmbeddingGuardReasons.Inconsistent },
            space.Policy ?? Settings.Policy);
    }

    /// <summary>The spot check of the space is due (never checked, or the last check is older than the interval; 0: off).</summary>
    public bool SpotCheckDue(string modelKey)
    {
        var hours = Settings.SpotCheckInterval;
        if (hours <= 0 || Space(modelKey) is not { RetiredAt: null } space) return false;
        var last = space.LastCheck?.At ?? space.ReferenceProbe?.MeasuredAt ?? space.EstablishedAt;
        return clock.GetUtcNow() - last >= TimeSpan.FromHours(hours);
    }

    private static EmbeddingGuardVerdict Apply(EmbeddingGuardVerdict verdict, string policy) => verdict with
    {
        Policy = policy,
        Action = policy switch
        {
            EmbeddingFallbackPolicies.ContinueAndMark => EmbeddingGuardAction.ProceedAndMark,
            EmbeddingFallbackPolicies.SwitchSpace => EmbeddingGuardAction.SwitchSpace,
            _ => EmbeddingGuardAction.Pause,
        },
    };

    /// <summary>"driver 32.0.15.6094", "ONNX Runtime 1.23.0", the OS or "machine 1a2b…" of a probe (audit details).</summary>
    private static string? Describe(EmbeddingProbe? probe, string change) => probe is null ? null : change switch
    {
        EmbeddingProbeChanges.Driver => "driver " + (probe.Driver ?? "unknown"),
        EmbeddingProbeChanges.Runtime => "ONNX Runtime " + probe.Runtime,
        EmbeddingProbeChanges.Os => probe.Os ?? "unknown system",
        EmbeddingProbeChanges.Machine => "machine " + (probe.Machine ?? "unknown"),
        _ => "probe texts v" + probe.ProbeVersion,
    };

    /// <summary>
    /// A space recorded before reference probes and machines were: the machine is this one, and the reference device's stored probe (the
    /// oldest one there is) becomes the reference.
    /// </summary>
    private EmbeddingVectorSpaceRecord Adopt(EmbeddingVectorSpaceRecord space)
    {
        if (space.Machine is not null && space.ReferenceProbe is not null) return space;
        var probe = space.ReferenceProbe ?? store.Current.Probes.Where(p => string.Equals(p.Model, space.Model, StringComparison.OrdinalIgnoreCase)
            && p.Device == space.ReferenceDevice && (p.Machine is null || p.Machine == (space.Machine ?? Machine))).MinBy(p => p.MeasuredAt);
        var adopted = space with { Machine = space.Machine ?? Machine, ReferenceProbe = probe };
        if (adopted == space) return space;
        Replace(space.ModelKey, _ => adopted);
        return adopted;
    }

    private void SetReference(string modelKey, EmbeddingProbe probe) => Replace(modelKey, s => s.ReferenceProbe is null ? s with { ReferenceProbe = probe, Machine = s.Machine ?? Machine } : s);

    private void RecordCheck(string modelKey, string device, string? name, (double Min, double Mean)? cosine, bool consistent, string trigger, string? change) =>
        Replace(modelKey, s => s with
        {
            LastCheck = new EmbeddingVectorCheck
            {
                At = clock.GetUtcNow(), Device = device, DeviceName = name, MinCosine = cosine?.Min, Consistent = consistent, Trigger = trigger, Change = change,
            },
        });

    private void Rehome(string modelKey, string device, string? name) => Replace(modelKey, s => s with
    {
        ReferenceDevice = device, ReferenceDeviceName = name, Machine = Machine, Origin = EmbeddingVectorSpaceOrigins.Rehomed, Decision = null,
        ReferenceMissingSince = null,
    });

    private void Replace(string modelKey, Func<EmbeddingVectorSpaceRecord, EmbeddingVectorSpaceRecord> change) => store.Update(data =>
    {
        var changed = false;
        var spaces = data.Spaces.Select(s =>
        {
            if (!string.Equals(s.ModelKey, modelKey, StringComparison.OrdinalIgnoreCase)) return s;
            var next = change(s);
            changed |= next != s;
            return next;
        }).ToList();
        return changed ? data with { Spaces = spaces } : data;
    });

    /// <summary>Asks the administrators for a decision about a space (false: one is pending, they chose already, or they wait).</summary>
    private bool RaiseDecision(string modelKey, string kind)
    {
        var raised = false;
        var now = clock.GetUtcNow();
        Replace(modelKey, s =>
        {
            if (s.Decision is not null || s.Policy is not null || s.WaitUntil is { } until && until > now || s.RetiredAt is not null) return s;
            raised = true;
            return s with { Decision = new EmbeddingVectorSpaceDecision { Kind = kind, Since = now, Device = s.ReferenceDevice, DeviceName = s.ReferenceDeviceName } };
        });
        return raised;
    }

    /// <summary>
    /// The watch of the profiles' spaces (the service calls it periodically): a space recorded before gets this machine; a reference device
    /// that is missing here is remembered since when; the administrators are asked for a decision when the space's vectors were made on another
    /// machine whose device is not here, or when the device has been missing for <see cref="EmbeddingHardwareSettings.DeviceGoneDays"/> days.
    /// A device that is back clears its missing time and a pending "device gone" decision.
    /// </summary>
    public IReadOnlyList<EmbeddingVectorSpaceWatchEvent> Watch(IEnumerable<EmbeddingProfile> profiles, IReadOnlyCollection<string> available)
    {
        var events = new List<EmbeddingVectorSpaceWatchEvent>();
        var now = clock.GetUtcNow();
        var days = Settings.DeviceGoneAfter;
        foreach (var profile in profiles)
        {
            if (Space(profile.ModelKey) is not { RetiredAt: null } found) continue;
            var space = Adopt(found);
            var moved = space.Machine is { } machine && Machine is { } here && machine != here;
            var present = !moved && (EmbeddingDevices.IsCpu(space.ReferenceDevice) || available.Contains(space.ReferenceDevice));
            if (present || moved && EmbeddingDevices.IsCpu(space.ReferenceDevice))
            {
                // The CPU of another machine is checked when the model loads (its vectors may well match).
                Replace(space.ModelKey, s => s.ReferenceMissingSince is null && s.Decision?.Kind != EmbeddingVectorSpaceDecisionKinds.DeviceGone ? s
                    : s with { ReferenceMissingSince = null, Decision = s.Decision?.Kind == EmbeddingVectorSpaceDecisionKinds.DeviceGone ? null : s.Decision });
                continue;
            }
            Replace(space.ModelKey, s => s.ReferenceMissingSince is null ? s with { ReferenceMissingSince = now } : s);
            var missingSince = Space(space.ModelKey)!.ReferenceMissingSince ?? now;
            // A device here that produced the space's vectors since the reference device went missing keeps the space whole: nothing to decide.
            var current = Space(space.ModelKey)!;
            if (!moved && current.LastCheck is { Consistent: true } check && check.At >= missingSince && check.Device != current.ReferenceDevice
                && (EmbeddingDevices.IsCpu(check.Device) || available.Contains(check.Device))) continue;
            var kind = moved ? EmbeddingVectorSpaceDecisionKinds.MachineChanged
                : now - missingSince >= TimeSpan.FromDays(days) ? EmbeddingVectorSpaceDecisionKinds.DeviceGone : null;
            if (kind is not null && RaiseDecision(space.ModelKey, kind)) events.Add(new EmbeddingVectorSpaceWatchEvent(profile, Space(space.ModelKey)!, kind));
        }
        return events;
    }

    /// <summary>
    /// Records an administrator's answer to a space's decision: <see cref="EmbeddingVectorSpaceDecisions.ContinueAndMark"/> sets the space's own
    /// policy, <see cref="EmbeddingVectorSpaceDecisions.KeepWaiting"/> asks again after <see cref="EmbeddingHardwareSettings.DeviceGoneDays"/>
    /// days, <see cref="EmbeddingVectorSpaceDecisions.ReEmbedHere"/> only clears it (the planner switches the space). Returns the space before.
    /// </summary>
    public EmbeddingVectorSpaceRecord? Decide(string modelKey, string decision)
    {
        var before = Space(modelKey);
        var now = clock.GetUtcNow();
        Replace(modelKey, s => decision switch
        {
            EmbeddingVectorSpaceDecisions.ContinueAndMark => s with { Decision = null, Policy = EmbeddingFallbackPolicies.ContinueAndMark, WaitUntil = null },
            EmbeddingVectorSpaceDecisions.KeepWaiting => s with { Decision = null, WaitUntil = now + TimeSpan.FromDays(Settings.DeviceGoneAfter) },
            _ => s with { Decision = null },
        });
        return before;
    }

    /// <summary>Records <paramref name="device"/> as the device of the profile's current space (no-op when the space is known).</summary>
    public void Establish(EmbeddingProfile profile, string device, string? deviceName, string origin, EmbeddingProbe? probe = null) => store.Update(data =>
        data.Spaces.Any(s => string.Equals(s.ModelKey, profile.ModelKey, StringComparison.OrdinalIgnoreCase)) ? data : data with
        {
            Spaces =
            [
                .. data.Spaces, new EmbeddingVectorSpaceRecord
                {
                    ModelKey = profile.ModelKey, Model = profile.Model, Revision = profile.Revision, ProfileId = profile.Id, ReferenceDevice = device,
                    ReferenceDeviceName = deviceName, Origin = origin, EstablishedAt = clock.GetUtcNow(), Machine = Machine,
                    // An inferred space's vectors were made before this probe: only a probe of their own device and machine stands for them.
                    ReferenceProbe = probe is not null && probe.Device == device ? probe : null,
                },
            ],
        });

    /// <summary>
    /// The revision that moves <paramref name="profile"/> to a vector space of <paramref name="device"/>: an earlier space of the same model whose
    /// vectors match the device's current ones (kept vectors are reused), else a new device marker - with a generation when that marker is taken
    /// by a space whose vectors differ (the same device after a driver update, or another machine's device of the same kind).
    /// </summary>
    public string RevisionFor(EmbeddingProfile profile, string device)
    {
        var baseRevision = EmbeddingVectorSpaceMarker.BaseRevision(profile.Revision);
        var threshold = Settings.Threshold;
        var siblings = store.Current.Spaces.Where(s => string.Equals(s.Model, profile.Model, StringComparison.OrdinalIgnoreCase)
            && EmbeddingVectorSpaceMarker.BaseRevision(s.Revision) == baseRevision && s.ModelKey.StartsWith(profile.Provider + ":", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var space in siblings.Where(s => s.ModelKey != profile.ModelKey))
        {
            var matches = space.ReferenceProbe is not null
                ? CompareWithSpace(space, device) is { } c && c.Min >= threshold
                : space.ReferenceDevice == device || Compare(profile.Model, device, space.ReferenceDevice) is { } legacy && legacy.Min >= threshold;
            if (matches) return space.Revision ?? baseRevision;
        }
        var taken = siblings.Select(s => s.Revision ?? "").Append(profile.Revision ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var generation = 1; ; generation++)
        {
            var revision = EmbeddingVectorSpaceMarker.RevisionFor(profile.Revision, device, generation);
            if (!taken.Contains(revision)) return revision;
        }
    }

    /// <summary>The profile moved from <paramref name="previousKey"/> to its current key on <paramref name="device"/>: the old space is retired, the new one recorded.</summary>
    public void Switched(EmbeddingProfile profile, string previousKey, string device, string? deviceName)
    {
        var now = clock.GetUtcNow();
        var current = Probe(profile.Model, device);
        store.Update(data =>
        {
            // A reused space keeps the vectors it holds (its reference probe).
            var earlier = data.Spaces.FirstOrDefault(s => string.Equals(s.ModelKey, profile.ModelKey, StringComparison.OrdinalIgnoreCase));
            return data with
            {
                Spaces =
                [
                    .. data.Spaces.Where(s => !string.Equals(s.ModelKey, profile.ModelKey, StringComparison.OrdinalIgnoreCase))
                        .Select(s => string.Equals(s.ModelKey, previousKey, StringComparison.OrdinalIgnoreCase) ? s with { RetiredAt = now, Decision = null } : s),
                    new EmbeddingVectorSpaceRecord
                    {
                        ModelKey = profile.ModelKey, Model = profile.Model, Revision = profile.Revision, ProfileId = profile.Id, ReferenceDevice = device,
                        ReferenceDeviceName = deviceName, Origin = EmbeddingVectorSpaceOrigins.Switched, EstablishedAt = now, Machine = Machine,
                        ReferenceProbe = earlier?.ReferenceProbe ?? current,
                    },
                ],
            };
        });
    }

    /// <summary>Model keys of retired spaces still within the retention (their vectors are not pruned).</summary>
    public IReadOnlyList<string> RetainedKeys() => store.Current.Spaces
        .Where(s => s.RetiredAt is { } at && clock.GetUtcNow() - at < TimeSpan.FromDays(EmbeddingVectorSpaceStore.RetentionDays))
        .Select(s => s.ModelKey).ToList();
}
