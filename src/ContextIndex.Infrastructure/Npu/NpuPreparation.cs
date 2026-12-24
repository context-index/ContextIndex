// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Npu;

/// <summary>The outcome of preparing a model for an NPU.</summary>
public static class NpuPreparationStates
{
    /// <summary>Compiled for every shape, most of its time runs on the NPU and its vectors match the CPU's: the model can use the NPU.</summary>
    public const string Supported = "supported";
    /// <summary>Prepared, but it does not run (well enough) on this NPU; the reason says why.</summary>
    public const string Unsupported = "unsupported";
    /// <summary>The preparation failed (compiler crash, timeout, error); the reason says why. It can be prepared again.</summary>
    public const string Failed = "failed";
    /// <summary>Being prepared now.</summary>
    public const string Preparing = "preparing";
}

/// <summary>One compiled shape of a prepared model.</summary>
/// <param name="CompileSeconds">The first session of the shape (compilation; later loads use the cache).</param>
/// <param name="LatencyMs">One call of the full shape, after the first.</param>
public sealed record NpuShapeResult(int Batch, int Sequence, double CompileSeconds, double LatencyMs, double TextsPerSecond, double? NpuTimeShare, double? MinCosine);

/// <summary>A model's preparation for an NPU (stored in <c>&lt;data&gt;/npu/models.json</c>).</summary>
public sealed record NpuModelPreparation
{
    public required string Model { get; init; }
    /// <summary>The longest input (tokens) the shapes were compiled for.</summary>
    public int MaxTokens { get; init; }
    /// <summary>The model file's identity (catalog SHA-256, else size and time): another file needs another preparation.</summary>
    public string FileIdentity { get; init; } = "";
    public required string Provider { get; init; }
    public string? ProviderVersion { get; init; }
    public required string Device { get; init; }
    public string? DeviceName { get; init; }
    /// <summary><see cref="NpuPreparationStates"/>.</summary>
    public required string State { get; init; }
    /// <summary>Why it is unsupported or failed (English).</summary>
    public string? Reason { get; init; }
    public IReadOnlyList<NpuShapeResult> Shapes { get; init; } = [];
    /// <summary>Share of the model's kernel time on the NPU (the smallest of the shapes).</summary>
    public double? NpuTimeShare { get; init; }
    /// <summary>Smallest cosine between the NPU's and the CPU's vectors of the probe texts.</summary>
    public double? MinCosine { get; init; }
    /// <summary>The symbolic batch and sequence dimensions of the model's inputs (fixed to the shapes in every session).</summary>
    public string? BatchDimension { get; init; }
    public string? SequenceDimension { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public string? PreparedBy { get; init; }

    /// <summary>Whether this preparation is the one of the model file, provider version and NPU now.</summary>
    public bool Matches(string fileIdentity, string? providerVersion, string device, int maxTokens) =>
        FileIdentity == fileIdentity && ProviderVersion == providerVersion && Device == device && MaxTokens >= maxTokens;
}

/// <summary>What the preparation worker gets (one JSON file).</summary>
public sealed record NpuPrepareRequest
{
    public required string ModelPath { get; init; }
    public required string TokenizerPath { get; init; }
    public required string Provider { get; init; }
    /// <summary>The library the main process registered (null: built into ONNX Runtime, CoreML).</summary>
    public string? Library { get; init; }
    public uint VendorId { get; init; }
    public uint DeviceId { get; init; }
    public required string CacheDirectory { get; init; }
    public required IReadOnlyList<NpuShape> Shapes { get; init; }
    public required IReadOnlyList<string> CacheKeys { get; init; }
    /// <summary>The pack's session options of every shape (the worker applies them; it loads no plugin).</summary>
    public required IReadOnlyList<Core.Plugins.NpuSessionDescription> Sessions { get; init; }
    public EmbeddingPooling Pooling { get; init; }
    public string Prefix { get; init; } = "";
    public required string WorkDirectory { get; init; }
    /// <summary>The tokenizers of ContextIndex Engine (<c>ContextIndex:Embeddings:EngineInference</c>).</summary>
    public bool EngineTokenizer { get; init; } = true;
    /// <summary>Calls measured per shape.</summary>
    public int Runs { get; init; } = 10;
}

/// <summary>What the worker found (one JSON file; the main process decides from it).</summary>
public sealed record NpuPrepareResult
{
    public IReadOnlyList<NpuShapeResult> Shapes { get; init; } = [];
    public string? BatchDimension { get; init; }
    public string? SequenceDimension { get; init; }
    /// <summary>Set when the model cannot be prepared at all (an unsupported input, the provider's error).</summary>
    public string? Error { get; init; }
}

/// <summary>
/// Compiles a model for every shape on the NPU and checks it, in a separate process (<see cref="Argument"/>): vendor compilers take minutes,
/// use gigabytes of memory and can end their process on a model they do not handle (measured: AMD's compiler exits the process on a failed
/// kernel build), which must never take the server down. The compiled shapes land in the provider's cache, so the server's own sessions load
/// them in seconds. Per shape: the compile time, the share of kernel time on the NPU (ONNX Runtime's profile), the smallest cosine of the probe
/// texts against the CPU, and the speed of full calls.
/// </summary>
public static class NpuPreparationWorker
{
    /// <summary>The first command-line argument of the worker process (the second: the request file).</summary>
    public const string Argument = "--npu-prepare-worker";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>The worker process: reads the request, writes the result next to it; exit code 0 also when the model is unsupported.</summary>
    public static int Main(string requestPath)
    {
        var request = JsonSerializer.Deserialize<NpuPrepareRequest>(File.ReadAllText(requestPath), Json) ?? throw new InvalidDataException("Empty request.");
        NpuPrepareResult result;
        try
        {
            result = Run(request, new OrtEpRegistry(), Console.Out.WriteLine);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or InvalidDataException or InvalidOperationException or IOException or ArgumentException or DllNotFoundException
                                       or EntryPointNotFoundException or JsonException)
        {
            result = new NpuPrepareResult { Error = ex.Message };
        }
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(requestPath)!, "result.json"), JsonSerializer.Serialize(result, Json));
        return 0;
    }

    /// <summary>Prepares in this process (the worker; tests with real hardware call it directly).</summary>
    public static NpuPrepareResult Run(NpuPrepareRequest request, IOrtEpRegistry registry, Action<string> log)
    {
        if (request.Library is { } library) registry.Register(request.Provider, library);
        Directory.CreateDirectory(request.CacheDirectory);
        Directory.CreateDirectory(request.WorkDirectory);
        using var cpu = CpuSession(request.ModelPath);
        var inputs = cpu.InputMetadata.Keys.ToList();
        if (inputs.Any(i => i.StartsWith("past_key_values.", StringComparison.Ordinal)))
            return new NpuPrepareResult { Error = "a decoder model with a key/value cache (dynamic past length) cannot be compiled for fixed NPU shapes" };
        if (inputs.FirstOrDefault(i => i is not ("input_ids" or "attention_mask" or "token_type_ids" or "position_ids")) is { } other)
            return new NpuPrepareResult { Error = $"unsupported model input '{other}'" };
        var dimensions = NpuSessions.Dimensions(cpu);
        var (pooling, output) = OnnxEmbeddingProvider.SelectOutput(request.Pooling, cpu.OutputMetadata.Keys.ToList());
        var tokenizer = EmbeddingTokenizer.Load(request.TokenizerPath, request.EngineTokenizer);
        var maxTokens = request.Shapes.Max(s => s.Sequence);
        var probes = EmbeddingConsistency.ProbeTexts.Select(t => tokenizer.Encode(request.Prefix + t, maxTokens)).ToArray();
        // The CPU's vector of every probe text (one text per call, unpadded: the reference every device is compared with).
        var reference = probes.Select(p => NpuSessions.Embed(cpu, inputs, output, pooling, [p], p.Length, tokenizer.PadId)[0]).ToArray();
        var shapes = new List<NpuShapeResult>();
        for (var s = 0; s < request.Shapes.Count; s++)
        {
            var shape = request.Shapes[s];
            var key = request.CacheKeys[s];
            log($"Compiling {shape} ({key}).");
            var started = Stopwatch.GetTimestamp();
            var profile = Path.Combine(request.WorkDirectory, "profile-" + shape);
            var description = request.Sessions[s];
            using var session = NpuSessions.Create(o => NpuExecutionProviders.Apply(o, registry, request.Provider, request.VendorId, request.DeviceId, description),
                request.ModelPath, dimensions, shape, description.CompiledModelPath, profile);
            var compile = Stopwatch.GetElapsedTime(started).TotalSeconds;
            // The probe texts that fall into this shape (the longest shape takes the rest), truncated to it, batch by batch.
            var lower = s == 0 ? 0 : request.Shapes[s - 1].Sequence;
            var members = Enumerable.Range(0, probes.Length).Where(i => probes[i].Length > lower && (probes[i].Length <= shape.Sequence || s == request.Shapes.Count - 1)).ToList();
            if (members.Count == 0) members = [0];
            var minimum = 1.0;
            foreach (var chunk in members.Chunk(shape.Batch))
            {
                var rows = NpuSessions.Fill(chunk.Select(i => probes[i]).ToArray(), shape);
                var vectors = NpuSessions.Embed(session, inputs, output, pooling, rows, shape.Sequence, tokenizer.PadId);
                for (var k = 0; k < chunk.Length; k++)
                {
                    var expected = probes[chunk[k]].Length > shape.Sequence
                        ? NpuSessions.Embed(cpu, inputs, output, pooling, [probes[chunk[k]][..shape.Sequence]], shape.Sequence, tokenizer.PadId)[0]
                        : reference[chunk[k]];
                    minimum = Math.Min(minimum, Cosine(vectors[k], expected));
                }
            }
            var share = NpuSessions.ProviderTimeShare(File.ReadAllText(session.EndProfiling()), request.Provider);
            var full = NpuSessions.Fill([probes[members[0]]], shape);
            var timer = Stopwatch.GetTimestamp();
            for (var r = 0; r < request.Runs; r++) NpuSessions.Embed(session, inputs, output, pooling, full, shape.Sequence, tokenizer.PadId);
            var latency = Stopwatch.GetElapsedTime(timer).TotalMilliseconds / Math.Max(1, request.Runs);
            log($"{shape}: compiled in {compile:0.0} s, {latency:0.0} ms per call, NPU share {share:P0}, min cosine {minimum:0.0000}.");
            shapes.Add(new NpuShapeResult(shape.Batch, shape.Sequence, Math.Round(compile, 1), Math.Round(latency, 2), Math.Round(shape.Batch * 1000.0 / latency, 1),
                share is { } v ? Math.Round(v, 4) : null, Math.Round(minimum, 6)));
        }
        return new NpuPrepareResult { Shapes = shapes, BatchDimension = dimensions.Batch, SequenceDimension = dimensions.Sequence };
    }

    /// <summary>The CPU reference session; fp16 graphs whose layer-norm fusion fails on the CPU (ONNX Runtime 1.24) load with basic optimizations.</summary>
    private static InferenceSession CpuSession(string modelPath)
    {
        OnnxTelemetry.DisableEvents();
        try
        {
            return new InferenceSession(modelPath);
        }
        catch (OnnxRuntimeException)
        {
            using var basic = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_BASIC };
            return new InferenceSession(modelPath, basic);
        }
    }

    /// <summary>
    /// The cosine of two vectors, computed by ContextIndex Engine. 0 for vectors of different size, without values, with only zeros or with a value
    /// that is not finite: the engine answers "not a number" for the last, which no limit would refuse (<see cref="NpuModelPreparationService.MinCosine"/>).
    /// </summary>
    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        var cosine = EmbeddingConsistency.Cosine(a, b);
        return double.IsFinite(cosine) ? cosine : 0;
    }
}

/// <summary>Runs the preparation worker (replaced in tests).</summary>
public interface INpuPreparationRunner
{
    /// <summary>Runs the request; a crash or timeout is returned as an error with the exit code and the end of the worker's output.</summary>
    Task<NpuPrepareResult> RunAsync(NpuPrepareRequest request, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Starts this application again with <see cref="NpuPreparationWorker.Argument"/> (its output goes to <c>worker.log</c> in the work directory).</summary>
public sealed class ProcessNpuPreparationRunner : INpuPreparationRunner
{
    public async Task<NpuPrepareResult> RunAsync(NpuPrepareRequest request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(request.WorkDirectory);
        var requestPath = Path.Combine(request.WorkDirectory, "request.json");
        var resultPath = Path.Combine(request.WorkDirectory, "result.json");
        File.Delete(resultPath);
        await File.WriteAllTextAsync(requestPath, JsonSerializer.Serialize(request, NpuPreparationWorker.Json), cancellationToken);
        var start = StartInfo(requestPath);
        var logPath = Path.Combine(request.WorkDirectory, "worker.log");
        await using var logFile = new StreamWriter(logPath, append: false) { AutoFlush = true };
        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var tail = new Queue<string>();
        void Line(string? line)
        {
            if (line is null) return;
            lock (tail)
            {
                // The vendors' compilers write a lot of debug output; only the log keeps it.
                logFile.WriteLine(line);
                if (line.Contains("[DBG]", StringComparison.Ordinal)) return;
                tail.Enqueue(line.Length > 300 ? line[..300] : line);
                while (tail.Count > 12) tail.Dequeue();
            }
        }
        process.OutputDataReceived += (_, e) => Line(e.Data);
        process.ErrorDataReceived += (_, e) => Line(e.Data);
        if (!process.Start()) return new NpuPrepareResult { Error = "the preparation worker could not be started" };
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or PlatformNotSupportedException) { }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            cancellationToken.ThrowIfCancellationRequested();
            return new NpuPrepareResult { Error = $"the preparation took longer than {timeout.TotalMinutes:0} minutes and was stopped" };
        }
        process.WaitForExit();
        if (File.Exists(resultPath))
            return JsonSerializer.Deserialize<NpuPrepareResult>(await File.ReadAllTextAsync(resultPath, cancellationToken), NpuPreparationWorker.Json)
                   ?? new NpuPrepareResult { Error = "the worker wrote an empty result" };
        string last;
        lock (tail) last = string.Join(" | ", tail);
        return new NpuPrepareResult { Error = $"the NPU compiler ended the preparation process (exit code {process.ExitCode}){(last.Length > 0 ? ": " + last : "")}" };
    }

    /// <summary>This application again: its executable, or <c>dotnet &lt;entry assembly&gt;</c> when it runs on the dotnet host.</summary>
    internal static ProcessStartInfo StartInfo(string requestPath)
    {
        var path = Environment.ProcessPath ?? throw new InvalidOperationException("The path of this process is unknown.");
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(requestPath)!,
        };
        if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()?.Location ?? throw new InvalidOperationException("The entry assembly is unknown."));
        start.ArgumentList.Add(NpuPreparationWorker.Argument);
        start.ArgumentList.Add(requestPath);
        return start;
    }
}

/// <summary>The preparations of this data directory (<c>&lt;data&gt;/npu/models.json</c>; one writer at a time).</summary>
public sealed class NpuModelStore(string dataDirectory)
{
    private readonly Lock gate = new();
    private List<NpuModelPreparation>? cached;

    public string Path => System.IO.Path.Combine(dataDirectory, "npu", "models.json");

    public IReadOnlyList<NpuModelPreparation> All()
    {
        lock (gate) return [.. Load()];
    }

    /// <summary>The latest preparation of a model on a device (any file, provider version or length).</summary>
    public NpuModelPreparation? Latest(string model, string device)
    {
        lock (gate) return Load().LastOrDefault(p => string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase) && p.Device == device);
    }

    /// <summary>Stores a preparation (replacing the earlier one of the model on the device).</summary>
    public void Save(NpuModelPreparation preparation)
    {
        lock (gate)
        {
            var list = Load();
            list.RemoveAll(p => string.Equals(p.Model, preparation.Model, StringComparison.OrdinalIgnoreCase) && p.Device == preparation.Device);
            list.Add(preparation);
            Write(list);
        }
    }

    /// <summary>Removes a model's preparations on every device; returns the removed ones.</summary>
    public IReadOnlyList<NpuModelPreparation> Remove(string model)
    {
        lock (gate)
        {
            var list = Load();
            var removed = list.Where(p => string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase)).ToList();
            if (removed.Count == 0) return [];
            list.RemoveAll(removed.Contains);
            Write(list);
            return removed;
        }
    }

    private List<NpuModelPreparation> Load()
    {
        if (cached is not null) return cached;
        try
        {
            cached = File.Exists(Path) ? JsonSerializer.Deserialize<List<NpuModelPreparation>>(File.ReadAllText(Path), NpuPreparationWorker.Json) ?? [] : [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            cached = [];
        }
        // A preparation that was running when the process ended did not finish.
        for (var i = 0; i < cached.Count; i++)
            if (cached[i].State == NpuPreparationStates.Preparing && !NpuModelPreparationService.IsRunning(cached[i].Model))
                cached[i] = cached[i] with { State = NpuPreparationStates.Failed, Reason = "the preparation was interrupted (ContextIndex stopped)" };
        return cached;
    }

    private void Write(List<NpuModelPreparation> list)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temporary = Path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(list, NpuPreparationWorker.Json));
        File.Move(temporary, Path, overwrite: true);
        cached = list;
    }
}
