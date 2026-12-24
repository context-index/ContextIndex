// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Resources;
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

    internal static bool DefaultOnGpu(EmbeddingGpuBackend backend) =>
        backend is EmbeddingGpuBackend.DirectML or EmbeddingGpuBackend.CoreML ||
        (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) && backend != EmbeddingGpuBackend.WebGPU;

    // The first successful caller starts the comparison after its inference has finished.
    private void ScheduleCalibration(LoadedSessions serving, EmbeddingDevicePlan plan, EmbeddingPurpose purpose, IReadOnlyList<string> inputs)
    {
        lock (this.loadLock)
        {
            if (serving != this.current || serving.CalibrationLifetime is not null) return;
            serving.CalibrationLifetime = new CancellationTokenSource();
            var token = serving.CalibrationLifetime.Token;
            // Sample real indexing chunks when available. Bound the retained sample and use no query text.
            var texts = purpose == EmbeddingPurpose.Passage && inputs.Count >= 16
                ? inputs.Take(64).Select(text => text[..Math.Min(text.Length, 2400)]).ToArray() : CalibrationPassages();
            _ = Task.Run(() => this.CalibrateInBackgroundAsync(serving, plan, texts, token));
        }
    }

    private async Task CalibrateInBackgroundAsync(LoadedSessions serving, EmbeddingDevicePlan plan, string[] texts, CancellationToken lifetime)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), this.clock, lifetime);
                using var quiet = EmbeddingCalibrationActivity.TryStart(lifetime);
                if (quiet is null) continue;
                lock (this.loadLock)
                {
                    if (serving != this.current) return;
                    if (this.planned?.Version != this.planner.Version) continue;
                    serving.Users++;
                }
                try
                {
                    if (serving.Execution.Calibration is { State: "inconclusive" })
                        this.PublishCalibration(serving, plan, EmbeddingCalibration.Pending(plan.Gpu!.Name));
                    var finished = await IndexingCpuBudget.RunDedicatedAsync(
                        () => this.CompareDevices(serving, plan, texts, quiet.Token), "ContextIndex device calibration", quiet.Token);
                    if (finished) return;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    lifetime.ThrowIfCancellationRequested();
                    if (quiet.IsCancellationRequested) continue;
                    this.logger.LogDebug(ex, "Automatic throughput sampling stopped for {Model}", this.profile.Model);
                }
                finally
                {
                    this.ReleaseCalibrationLease(serving);
                }
                if (quiet.IsCancellationRequested) continue;
                if (serving.Execution.Calibration?.State != "inconclusive")
                    this.PublishCalibration(serving, plan, new EmbeddingCalibration(plan.Gpu!.Name, null, null, false));
                await Task.Delay(TimeSpan.FromMinutes(1), this.clock, lifetime);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private void ReleaseCalibrationLease(LoadedSessions sessions)
    {
        lock (this.loadLock)
        {
            sessions.Users--;
            if (sessions.Retired && sessions.Users == 0) sessions.DisposeSessions();
        }
    }

    private bool CompareDevices(LoadedSessions serving, EmbeddingDevicePlan plan, string[] texts, CancellationToken stop)
    {
        using var priority = BackgroundPriority.Enter();
        var modelPath = Path.Combine(this.modelDirectory, ModelCatalog.ModelFileName);
        var alternate = new LoadedSessions(serving.Placement);
        var transferred = false;
        this.loadToken.Value = stop;
        try
        {
            stop.ThrowIfCancellationRequested();
            if (serving.Pool is null)
            {
                if (this.AdmitGpu(plan).Gpu is null) return false;
                alternate.Pool = this.TryLoadPool(modelPath, plan, out _);
                if (alternate.Pool is null) return false;
            }
            var pool = serving.Pool ?? alternate.Pool!;
            var gpu = pool.Replicas[0];
            var key = this.CalibrationKey(plan, gpu);
            var cache = string.IsNullOrWhiteSpace(gpu.Gpu.DriverVersion) ? null : Path.Combine(this.modelDirectory, ".calibration", key + ".json");
            EmbeddingCalibration? result;
            lock (this.loadLock)
                result = cache is not null && this.lastCalibrationKey == key ? this.lastCalibration! with { Cached = true } : null;
            result ??= EmbeddingCalibrationCache.Read(cache);
            var prefix = this.profile.PassagePrefix ?? "";
            var tokens = Math.Clamp(this.profile.MaxInputTokens, 16, this.catalogModel?.MaxTokens ?? 8192);
            if (serving.Cpu is null && result?.SelectGpu != true) this.LoadCpu(alternate, modelPath);
            void Cpu(CancellationToken ct) => this.EmbedOnCpu(serving.Cpu ?? alternate.Cpu!, texts, prefix, tokens,
                EmbeddingPurpose.Passage, this.parallelism, ct, calibration: true);
            void Gpu(CancellationToken ct) => this.EmbedOnGpu(pool, texts, prefix, tokens, EmbeddingPurpose.Passage, ct, calibration: true);
            var limit = TimeSpan.FromSeconds(90);
            result ??= this.options.EngineCalibration ? EngineCalibration.Measure(gpu.Gpu.Name, texts, Cpu, Gpu, limit, stop)
                : EmbeddingCalibration.Measure(gpu.Gpu.Name, texts.Length, Cpu, Gpu, limit, stop);
            stop.ThrowIfCancellationRequested();
            if (!result.Complete)
            {
                this.PublishCalibration(serving, plan, result);
                return false;
            }
            var switchDevice = result.NeedsSwitch(serving.Pool is not null);
            if (switchDevice)
            {
                if (result.SelectGpu && this.AdmitGpu(plan).Gpu is null) return false;
                // A cached rate belongs to a previous session. Warm the new session's product shapes before handing it to callers.
                if (result.Cached)
                {
                    if (result.SelectGpu) Gpu(stop);
                    else Cpu(stop);
                }
                string? reason = result.SelectGpu ? plan.Reason : EmbeddingHardwareReasons.AutoCpu;
                if (!this.ApplyVectorGuard(alternate, modelPath, plan, false, ref reason, trial: true))
                    return false;
                alternate.Execution = this.Describe(alternate, plan, reason, null, false);
            }
            lock (this.loadLock)
            {
                stop.ThrowIfCancellationRequested();
                if (serving != this.current || this.planned?.Version != this.planner.Version) return false;
                if (switchDevice)
                {
                    Volatile.Write(ref this.current, alternate);
                    transferred = true;
                    Retire(serving);
                }
                this.RecordCalibration(switchDevice ? alternate : serving, plan, result, switchDevice);
                if (cache is not null)
                {
                    this.lastCalibrationKey = key;
                    this.lastCalibration = result;
                }
            }
            if (!result.Cached) EmbeddingCalibrationCache.Write(cache, result);
            return true;
        }
        finally
        {
            this.loadToken.Value = default;
            if (!transferred) alternate.DisposeSessions();
        }
    }

    private void PublishCalibration(LoadedSessions sessions, EmbeddingDevicePlan plan, EmbeddingCalibration result)
    {
        lock (this.loadLock)
        {
            if (sessions == this.current && this.planned?.Version == this.planner.Version)
                this.RecordCalibration(sessions, plan, result, switched: false);
        }
    }

    // Called under the same lock that publishes and leases the serving generation.
    private void RecordCalibration(LoadedSessions sessions, EmbeddingDevicePlan plan, EmbeddingCalibration result, bool switched)
    {
        sessions.Execution = sessions.Execution with { Calibration = result };
        Volatile.Write(ref this.execution, sessions.Execution);
        this.SafePlanner(() => this.planner.CalibrationChanged(this.profile, plan, sessions.Execution, switched));
    }

    private string CalibrationKey(EmbeddingDevicePlan placement, EmbeddingGpuReplica candidate)
    {
        var gpu = candidate.Gpu;
        var files = this.catalogModel?.Files.Select(f => f.LocalName) ?? [ModelCatalog.ModelFileName, ModelCatalog.TokenizerFileName];
        var stamps = files.Order(StringComparer.Ordinal).Select(name =>
        {
            var file = new FileInfo(Path.Combine(this.modelDirectory, name));
            return file.Exists ? FormattableString.Invariant($"{name}|{file.Length}|{file.LastWriteTimeUtc.Ticks}") : name;
        });
        return EmbeddingCalibrationCache.Key("warm-paired-v2", this.profile.ModelKey, string.Join("\n", stamps),
            this.profile.MaxInputTokens.ToString(CultureInfo.InvariantCulture), this.profile.PassagePrefix,
            gpu.StableId, gpu.DriverVersion, placement.PlacementKey,
            candidate.Provider, gpu.Backend.ToString(), ProductInfo.Current.Version, typeof(OrtEnv).Assembly.GetName().Version?.ToString(),
            this.parallelism.ToString(CultureInfo.InvariantCulture), Environment.MachineName);
    }

    private static string[] CalibrationPassages()
    {
        const string passage = "The indexer reads source files and splits their contents into passages. Each passage retains its path and line numbers. " +
            "A search request compares the normalized query vector with stored passage vectors, then opens the matching source. " +
            "When a file changes, the indexer updates the affected passages and records the new revision. ";
        const string code = "public async Task IndexDocumentAsync(Document document, CancellationToken token) { " +
            "var chunks = chunker.Split(document.Text); foreach (var chunk in chunks) { token.ThrowIfCancellationRequested(); " +
            "var vector = await embeddings.EmbedAsync(chunk.Text, token); await store.SaveAsync(document.Path, chunk.Line, vector, token); } } ";
        var body = string.Concat(Enumerable.Repeat(passage + code, 8));
        return Enumerable.Range(0, 32).Select(i => body.Substring(i * 47, 320 + i * 46)).ToArray();
    }
}
