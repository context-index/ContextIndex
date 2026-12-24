// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Numerics.Tensors;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The DirectML sessions of ContextIndex Engine compute the vectors of the previous GPU sessions
/// (<c>ContextIndex:Embeddings:EngineGpuInference</c> = <c>false</c>) and refuse a device with the same reason. Needs a Windows build with DirectML,
/// a GPU, and CONTEXTINDEX_TEST_MODELS_ROOT (one sub-folder per model id); skipped elsewhere.
/// </summary>
public sealed class EngineGpuInferenceTests(ITestOutputHelper output)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string? Root(string id) => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT") is { Length: > 0 } root
        && ModelCatalog.Find(id)!.Files.All(f => File.Exists(Path.Join(root, id, f.LocalName))) ? root : null;

    private static bool DirectMlBuild => OperatingSystem.IsWindows() && OrtEnv.Instance().GetAvailableProviders().Contains("DmlExecutionProvider");

    public static TheoryData<string> CatalogModels => [.. ModelCatalog.Models.Select(m => m.Id)];

    [Theory]
    [MemberData(nameof(CatalogModels))]
    public async Task Catalog_models_give_the_previous_vectors_on_every_gpu(string id)
    {
        Assert.SkipUnless(DirectMlBuild, "This build does not contain DirectML.");
        var root = Root(id);
        Assert.SkipWhen(root is null, $"Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with the files of {id}.");
        var model = ModelCatalog.Find(id)!;
        // An integrated GPU can reset the display driver with a large model, which the product does not start there on its own either.
        var gpus = EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), [])
            .Where(g => g.Backend == EmbeddingGpuBackend.DirectML && (!g.ResetRisk || id == ModelCatalog.DefaultModelId)).ToList();
        Assert.SkipWhen(gpus.Count == 0, "No GPU for this model.");

        var profiles = new List<EmbeddingProfile> { ModelCatalog.CreateProfile(model, "full", "full") };
        if (model.MatryoshkaDimensions.Count > 0) profiles.Add(ModelCatalog.CreateProfile(model, "short", "short", model.MatryoshkaDimensions[^1]));
        foreach (var gpu in gpus)
        {
            // DirectML computes int8 and 4-bit models slowly, and an integrated GPU everything: fewer texts and one measured round there.
            var slow = gpu.ResetRisk || id != ModelCatalog.DefaultModelId && model.Precision is not (EmbeddingPrecisions.Fp16 or EmbeddingPrecisions.Fp32);
            var texts = slow && !gpu.ResetRisk ? EmbeddingConsistency.ProbeTexts.Where(t => t.Length < 200).ToList()
                : OnnxEmbeddingEquivalenceTests.Passages().Take(gpu.ResetRisk ? 0 : 48).Concat(EmbeddingConsistency.ProbeTexts).ToList();
            var rounds = slow ? 1 : 3;
            foreach (var profile in profiles)
            {
                var previous = await EmbedAsync(profile, root!, gpu, engine: false, texts, rounds);
                var engine = await EmbedAsync(profile, root!, gpu, engine: true, texts, rounds);
                Assert.Equal(previous.OnGpu, engine.OnGpu);
                Assert.Equal(previous.Status, engine.Status);
                if (!previous.OnGpu)
                {
                    await ReportAsync($"{id} on {gpu.Name}: not on the GPU with either setting: {engine.Status}");
                    continue;
                }
                // The same device computes the same model twice: how much the previous sessions differ from themselves is the yardstick.
                var repeated = await EmbedAsync(profile, root!, gpu, engine: false, texts, rounds);
                var (different, cosine, largest) = Compare(previous.Vectors, engine.Vectors);
                var (own, ownCosine, _) = Compare(previous.Vectors, repeated.Vectors);
                var line = FormattableString.Invariant(
                    $"{id} ({engine.Vectors[0].Length}) on {gpu.Name}: {texts.Count} vectors, {different} differ, min cosine {cosine:F7}, max difference {largest:E1} (previous with itself: {own} differ, {ownCosine:F7}); previous {previous.Seconds:F2} and {repeated.Seconds:F2} s, engine {engine.Seconds:F2} s");
                await ReportAsync(line);
                Assert.True(cosine >= 0.9999, line);
            }
        }
    }

    /// <summary>An adapter that does not exist: the model runs on the CPU, and the status names the reason as before.</summary>
    [Fact]
    public async Task A_refused_device_ends_on_the_cpu_with_the_previous_reason()
    {
        var root = Root(ModelCatalog.DefaultModelId);
        Assert.SkipWhen(root is null, "Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with the default model.");
        var missing = new EmbeddingGpu { StableId = "missing", Name = "Missing GPU", AdapterIndex = 99, Kind = GpuDeviceKind.Discrete, Backend = EmbeddingGpuBackend.DirectML };
        var profile = ModelCatalog.CreateDefaultProfile();
        var texts = new List<string> { "Bestellungen werden nachts archiviert." };
        var previous = await EmbedAsync(profile, root!, missing, engine: false, texts);
        var engine = await EmbedAsync(profile, root!, missing, engine: true, texts);
        await ReportAsync($"adapter 99: {engine.Status}");
        Assert.False(engine.OnGpu);
        Assert.Contains("GPU unavailable", engine.Status, StringComparison.Ordinal);
        Assert.Equal(Reason(previous.Status), Reason(engine.Status));
        Assert.Equal(previous.Vectors[0], engine.Vectors[0]);

        // The text of the DirectML error without its addresses, its thread and its number, which are others at every attempt.
        static string Reason(string status) => Regex.Replace(status, @"\b[0-9A-F]{16}\b|(?<=Exception\()\d+|(?<=tid\()[0-9a-f]+", "#", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void The_engine_computes_on_gpus_unless_it_is_turned_off() => Assert.True(new EmbeddingOptions().EngineGpuInference);

    private async Task ReportAsync(string line)
    {
        output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_RESULTS_FILE") is { Length: > 0 } file) await File.AppendAllTextAsync(file, line + Environment.NewLine, Ct);
    }

    private static (int Different, double Cosine, float Largest) Compare(IReadOnlyList<float[]> a, IReadOnlyList<float[]> b) =>
        (a.Zip(b, (x, y) => x.AsSpan().SequenceEqual(y)).Count(same => !same),
         a.Zip(b, (x, y) => EmbeddingConsistency.Cosine(x, y)).Min(),
         a.Zip(b, (x, y) => x.Zip(y, (p, q) => Math.Abs(p - q)).Max()).Max());

    private sealed record Run(IReadOnlyList<float[]> Vectors, bool OnGpu, string Status, double Seconds);

    private static async Task<Run> EmbedAsync(EmbeddingProfile profile, string root, EmbeddingGpu gpu, bool engine, List<string> texts, int rounds = 1)
    {
        using var provider = new OnnxEmbeddingProvider(profile, root, OnnxEmbeddingProvider.DefaultParallelism,
            new EmbeddingOptions { Acceleration = EmbeddingAcceleration.Auto, EngineGpuInference = engine }, planner: new GpuPlanner(gpu));
        // The load and the first, slower inferences are not part of the time.
        var first = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
        if (provider.UsesGpu) Assert.Equal(engine, provider.OnEngineSessions);
        var seconds = double.MaxValue;
        IReadOnlyList<float[]> vectors = [];
        // A GPU without room for the model leaves the work to the CPU, which is slow for a large one and not what is measured here.
        if (!provider.UsesGpu) return new Run(first, false, provider.ExecutionStatus, 0);
        for (var round = 0; round < rounds; round++)
        {
            var watch = Stopwatch.StartNew();
            vectors = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
            seconds = Math.Min(seconds, watch.Elapsed.TotalSeconds);
        }
        Assert.All(vectors, v => Assert.InRange(TensorPrimitives.Norm(v), 0.999f, 1.001f));
        return new Run(vectors, provider.UsesGpu, provider.ExecutionStatus, seconds);
    }

    private sealed class GpuPlanner(EmbeddingGpu gpu) : IEmbeddingDevicePlanner
    {
        public long Version => 1;

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new EmbeddingDevicePlan
            {
                Choice = $"gpu:{gpu.StableId}", Gpu = gpu,
                Sessions = EmbeddingSessionPolicy.Sessions(gpu, ModelCatalog.Find(profile.Model)!.TotalBytes),
            });
    }
}
