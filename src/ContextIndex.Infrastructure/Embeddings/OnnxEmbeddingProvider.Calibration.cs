using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

public sealed partial class OnnxEmbeddingProvider
{
    private string? lastCalibrationKey;
    private EmbeddingCalibration? lastCalibration;

    private bool Calibrates(EmbeddingDevicePlan plan) =>
        ShouldCalibrate(plan, this.options);

    internal static bool ShouldCalibrate(EmbeddingDevicePlan plan, EmbeddingOptions options) =>
        plan.Gpu is not null && plan.Choice == EmbeddingDeviceChoices.Auto &&
        options.Acceleration == EmbeddingAcceleration.Auto && options.DeviceId is null;

    private EmbeddingCalibration Calibrate(LoadedSessions sessions, string path, EmbeddingDevicePlan placement)
    {
        var pool = sessions.Pool!;
        var candidate = pool.Replicas[0];
        var gpu = candidate.Gpu;
        var files = this.catalogModel?.Files.Select(f => f.LocalName) ?? [ModelCatalog.ModelFileName, ModelCatalog.TokenizerFileName];
        var stamps = files.Order(StringComparer.Ordinal).Select(name =>
        {
            var file = new FileInfo(Path.Combine(this.modelDirectory, name));
            return file.Exists ? FormattableString.Invariant($"{name}|{file.Length}|{file.LastWriteTimeUtc.Ticks}") : name;
        });
        var key = EmbeddingCalibrationCache.Key(this.profile.ModelKey, string.Join("\n", stamps),
            this.profile.MaxInputTokens.ToString(CultureInfo.InvariantCulture), this.profile.PassagePrefix,
            gpu.StableId, gpu.DriverVersion, placement.PlacementKey,
            candidate.Provider, gpu.Backend.ToString(), ProductInfo.Current.Version, typeof(OrtEnv).Assembly.GetName().Version?.ToString(),
            this.parallelism.ToString(CultureInfo.InvariantCulture), Environment.MachineName);
        if (this.lastCalibrationKey == key && this.lastCalibration is { } previous)
            return previous with { Cached = true };
        var cache = string.IsNullOrEmpty(gpu.DriverVersion) ? null : Path.Combine(this.modelDirectory, ".calibration", key + ".json");
        if (EmbeddingCalibrationCache.Read(cache) is { } cached) return cached;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(this.loadToken);
        var cpu = CreateCpuSession(path);
        sessions.Cpu = cpu;
        var prefix = this.profile.PassagePrefix ?? "";
        var maxTokens = Math.Clamp(this.profile.MaxInputTokens, 16, this.catalogModel?.MaxTokens ?? 8192);
        var texts = CalibrationPassages();
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        double? cpuRate = null, gpuRate = null;
        var complete = false;
        try
        {
            // Warm each exact shape before comparing it. Complete one paired observation before spending the
            // remaining budget on a second pair. A cancelled second observation never changes the first pair.
            CpuBatch();
            var cpuSeconds = Timed(CpuBatch);
            cpuRate = texts.Length / cpuSeconds;
            GpuBatch();
            var gpuSeconds = Timed(GpuBatch);
            gpuRate = texts.Length / gpuSeconds;
            complete = true;
            var nextCpu = Timed(CpuBatch);
            var nextGpu = Timed(GpuBatch);
            cpuRate = 2 * texts.Length / (cpuSeconds + nextCpu);
            gpuRate = 2 * texts.Length / (gpuSeconds + nextGpu);
        }
        catch (Exception ex) when (ex is OperationCanceledException or OnnxRuntimeException)
        {
            this.loadToken.ThrowIfCancellationRequested();
            if (!deadline.IsCancellationRequested) complete = false;
            this.logger.LogDebug(ex, "Automatic throughput sampling stopped for {Model}", this.profile.Model);
        }
        var result = new EmbeddingCalibration(gpu.Name, cpuRate, gpuRate, complete);
        if (result.SelectGpu)
        {
            ReadMetadata(candidate.Sessions[0]);
            sessions.Cpu = null;
            cpu.Dispose();
        }
        else ReadMetadata(cpu);
        if ((result.Complete || deadline.IsCancellationRequested) && !string.IsNullOrEmpty(gpu.DriverVersion))
        {
            this.lastCalibrationKey = key;
            this.lastCalibration = result;
            EmbeddingCalibrationCache.Write(cache, result);
        }
        return result;

        void CpuBatch()
        {
            ReadMetadata(cpu);
            EmbedOnCpu(cpu, texts, prefix, maxTokens, EmbeddingPurpose.Passage, this.parallelism, deadline.Token, calibration: true);
        }

        void GpuBatch()
        {
            ReadMetadata(candidate.Sessions[0]);
            EmbedOnGpu(pool, texts, prefix, maxTokens, EmbeddingPurpose.Passage, deadline.Token, calibration: true);
        }

        double Timed(Action batch)
        {
            var timer = Stopwatch.StartNew();
            batch();
            deadline.Token.ThrowIfCancellationRequested();
            return timer.Elapsed.TotalSeconds;
        }
    }

    private static string[] CalibrationPassages()
    {
        const string passage = "The indexer reads source files and splits their contents into passages. Each passage retains its path and line numbers. " +
            "A search request compares the normalized query vector with stored passage vectors, then opens the matching source. " +
            "When a file changes, the indexer updates the affected passages and records the new revision. ";
        const string code = "public async Task IndexDocumentAsync(Document document, CancellationToken token) { " +
            "var chunks = chunker.Split(document.Text); foreach (var chunk in chunks) { token.ThrowIfCancellationRequested(); " +
            "var vector = await embeddings.EmbedAsync(chunk.Text, token); await store.SaveAsync(document.Path, chunk.Line, vector, token); } } ";
        var body = string.Concat(Enumerable.Repeat(passage + code, 4));
        return Enumerable.Range(0, 12).Select(i => body.Substring(i * 47, 540 + i * 11)).ToArray();
    }
}
