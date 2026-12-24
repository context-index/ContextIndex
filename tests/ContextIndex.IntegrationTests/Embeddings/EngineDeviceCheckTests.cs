// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Embeddings.HuggingFace;
using ContextIndex.IntegrationTests.Embeddings.HuggingFace;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The device check measured by ContextIndex Engine gives the probes and the decisions of the previous measurement
/// (<c>ContextIndex:Embeddings:EngineDeviceCheck</c> = <c>false</c>). The catalog models need CONTEXTINDEX_TEST_MODELS_ROOT (one sub-folder per
/// model id) and use every DirectML GPU of the machine; skipped elsewhere.
/// </summary>
public sealed class EngineDeviceCheckTests(ITestOutputHelper output)
{
    private const string Other = "gpu:test:other";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static EmbeddingProbe Probe(float[][] vectors, string device = EmbeddingDevices.Cpu, string model = "m") => new()
    {
        Model = model, Device = device, Dimensions = vectors[0].Length, Vectors = EmbeddingProbe.Encode(vectors),
    };

    private static float[][] RandomVectors(Random random, int dimensions = 32, int? count = null) =>
        [.. Enumerable.Range(0, count ?? EmbeddingConsistency.ProbeTexts.Count).Select(_ =>
            EmbeddingPoolingMath.Finish([.. Enumerable.Range(0, dimensions).Select(_ => (float)(random.NextDouble() - 0.5))], dimensions))];

    private static float[][] Near(float[][] vectors, Random random, double noise) =>
        [.. vectors.Select(v => EmbeddingPoolingMath.Finish([.. v.Select(x => x + (float)((random.NextDouble() - 0.5) * noise))], v.Length))];

    [Fact]
    public void The_engine_measures_unless_it_is_turned_off() => Assert.True(new EmbeddingOptions().EngineDeviceCheck);

    [Fact]
    public void Probes_are_compared_with_the_same_numbers_as_before()
    {
        var random = new Random(5);
        for (var round = 0; round < 200; round++)
        {
            var a = RandomVectors(random);
            var b = round % 10 == 0 ? a : Near(a, random, Math.Pow(10, -(round % 7)));
            var before = EmbeddingConsistency.Compare(a, b)!.Value;
            var now = EmbeddingConsistency.Compare(Probe(a), Probe(b))!.Value;
            Assert.Equal(before.Min, now.Min);
            Assert.Equal(before.Mean, now.Mean, 1e-15);
            Assert.True(now.Min <= 1);
        }
    }

    /// <summary>The engine refuses such records; the decision about the device stays the one it was.</summary>
    [Fact]
    public void Probes_the_engine_keeps_no_record_of_are_compared_as_before()
    {
        var random = new Random(6);
        var vectors = RandomVectors(random);
        var zero = vectors.ToArray();
        zero[3] = new float[32];
        Assert.Equal(EmbeddingConsistency.Compare(vectors, zero), EmbeddingConsistency.Compare(Probe(vectors), Probe(zero)));
        Assert.Equal(0, EmbeddingConsistency.Compare(Probe(vectors), Probe(zero))!.Value.Min);

        var broken = vectors.ToArray();
        broken[3] = [.. Enumerable.Repeat(float.NaN, 32)];
        Assert.False(EmbeddingConsistency.Compare(Probe(vectors), Probe(broken))!.Value.Min >= EmbeddingConsistency.MinThreshold);

        // Probes with fewer texts, and vectors of another length.
        var (few, near) = (RandomVectors(random, count: 2), RandomVectors(random, count: 2));
        Assert.Equal(EmbeddingConsistency.Compare(few, near), EmbeddingConsistency.Compare(Probe(few), Probe(near)));
        Assert.Null(EmbeddingConsistency.Compare(Probe(vectors), Probe(few)));
        Assert.Null(EmbeddingConsistency.Compare(Probe(vectors), Probe(RandomVectors(random, 16))));
    }

    [Theory]
    [InlineData(EmbeddingFallbackPolicies.Pause)]
    [InlineData(EmbeddingFallbackPolicies.ContinueAndMark)]
    [InlineData(EmbeddingFallbackPolicies.SwitchSpace)]
    public async Task The_provider_stores_the_same_probe_and_decides_the_same(string policy)
    {
        using var folder = new TemporaryFolder();
        var profile = SmallModel(folder.Path);
        var (engine, engineProbe) = await DecideAsync(folder.Path, profile, policy, engine: true, sameVectors: false);
        var (previous, previousProbe) = await DecideAsync(folder.Path, profile, policy, engine: false, sameVectors: false);
        Assert.Equal(previousProbe.Vectors, engineProbe.Vectors);
        Assert.Null(engineProbe.BatchMinCosine);
        Assert.Equal(EmbeddingConsistency.ProbeTexts.Count, engineProbe.Decode().Length);
        Assert.Equal(EmbeddingGuardReasons.Inconsistent, engine.Reason);
        Assert.Equal(previous with { Since = engine.Since }, engine);

        // A space with the vectors of this device: consistent with both.
        var (matching, _) = await DecideAsync(folder.Path, profile, policy, engine: true, sameVectors: true, engineProbe);
        Assert.Equal(EmbeddingGuardAction.Proceed, matching.Action);
        Assert.Equal(EmbeddingGuardReasons.Consistent, matching.Reason);
        Assert.Equal(1, matching.MinCosine!.Value, 1e-9);
    }

    [Fact]
    public void Texts_alone_and_in_batches_give_the_numbers_of_the_previous_measurement()
    {
        using var folder = new TemporaryFolder();
        var profile = SmallModel(folder.Path);
        using var session = Open(folder.Path, profile, out var tokenizer);
        var texts = EmbeddingConsistency.ProbeTexts;
        var ids = texts.Select(t => tokenizer.Encode(t, 48)).ToArray();
        var alone = Array.ConvertAll(ids, i => EmbeddingPoolingMath.Finish(session.Pooled(i, Ct), 8));
        var batched = new float[ids.Length][];
        foreach (var batch in OnnxEmbeddingProvider.GpuBatches([.. ids.Select(i => i.Length)], 128))
        {
            var padded = batch.Length == 1 ? ids[batch[0]].Length : (batch.Max(i => ids[i].Length) + 15) / 16 * 16;
            var vectors = session.Pooled([.. batch.Select(i => ids[i])], padded, Ct);
            for (var k = 0; k < batch.Length; k++) batched[batch[k]] = EmbeddingPoolingMath.Finish(vectors[k], 8);
        }

        var check = EngineDeviceCheck.AloneAndBatched(session, texts, 48, 128, Ct)!.Value;
        Assert.Equal(EmbeddingProbe.Encode(alone), EmbeddingProbe.Encode(check.Vectors));
        Assert.Equal(EmbeddingConsistency.Compare(alone, batched)!.Value.Min, check.BatchMinCosine!.Value, 1e-7);
        Assert.Equal(EmbeddingProbe.Encode(alone), EmbeddingProbe.Encode(EngineDeviceCheck.Alone(session, texts, 48, 4, Ct)!));
        // Batches of one text say nothing about batches.
        Assert.Null(EngineDeviceCheck.AloneAndBatched(session, texts, 48, 1, Ct)!.Value.BatchMinCosine);
    }

    [Fact]
    public void A_text_without_a_usable_vector_gives_no_check_and_a_stopped_check_ends()
    {
        using var folder = new TemporaryFolder();
        var profile = SmallModel(folder.Path);
        using var session = Open(folder.Path, profile, out _, tokenizer => new WithoutTokens(tokenizer, "x"));
        Assert.Null(EngineDeviceCheck.Alone(session, EmbeddingConsistency.ProbeTexts, 48, 4, Ct));
        Assert.Null(EngineDeviceCheck.AloneAndBatched(session, EmbeddingConsistency.ProbeTexts, 48, 128, Ct));
        Assert.NotNull(EngineDeviceCheck.Alone(session, ["order"], 48, 1, Ct));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => EngineDeviceCheck.Alone(session, ["order"], 48, 1, stop.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => EngineDeviceCheck.AloneAndBatched(session, ["order"], 48, 128, stop.Token));
    }

    public static TheoryData<string> CatalogModels => [.. ModelCatalog.Models.Select(m => m.Id)];

    /// <summary>Every shipped model on the CPU and on the GPUs: previous, engine and previous measurement on the same loaded sessions.</summary>
    [Theory]
    [MemberData(nameof(CatalogModels))]
    public async Task Catalog_models_give_the_same_probes_on_every_device(string id)
    {
        var model = ModelCatalog.Find(id)!;
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        Assert.SkipWhen(string.IsNullOrEmpty(root) || !model.Files.All(f => File.Exists(Path.Join(root, id, f.LocalName))), $"Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with the files of {id}.");
        var devices = new List<EmbeddingGpu?> { null };
        // An integrated GPU can reset the display driver with a large model, which the product does not start there on its own either.
        if (OperatingSystem.IsWindows() && OrtEnv.Instance().GetAvailableProviders().Contains("DmlExecutionProvider"))
            devices.AddRange(EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), [])
                .Where(g => g.Backend == EmbeddingGpuBackend.DirectML && (!g.ResetRisk || id == ModelCatalog.DefaultModelId)));
        foreach (var gpu in devices)
        {
            var options = new EmbeddingOptions { Acceleration = gpu is null ? EmbeddingAcceleration.Cpu : EmbeddingAcceleration.Auto };
            var planner = new Planner(gpu, new EmbeddingVectorGuard(new EmbeddingVectorSpaceStore()));
            using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(model, "full", "full"), root!, OnnxEmbeddingProvider.DefaultParallelism, options, planner: planner);
            await provider.EmbedAsync(["warm-up"], EmbeddingPurpose.Query, Ct);
            if (provider.UsesGpu != gpu is not null)
            {
                await ReportAsync($"{id} on {gpu?.Name}: not on the GPU: {provider.ExecutionStatus}");
                continue;
            }
            var (previous, previousTime) = Measure(engine: false);
            var (engine, engineTime) = Measure(engine: true);
            var (repeated, repeatedTime) = Measure(engine: false);
            var different = previous.Decode().Zip(engine.Decode(), (a, b) => !a.AsSpan().SequenceEqual(b)).Count(d => d);
            var own = previous.Decode().Zip(repeated.Decode(), (a, b) => !a.AsSpan().SequenceEqual(b)).Count(d => d);
            var line = FormattableString.Invariant(
                $"{id} on {gpu?.Name ?? "CPU"}: {different} of {engine.Decode().Length} probes differ (previous with itself: {own}); batch {previous.BatchMinCosine:F9} / {engine.BatchMinCosine:F9} / {repeated.BatchMinCosine:F9}; previous {previousTime:F2} and {repeatedTime:F2} s, engine {engineTime:F2} s");
            await ReportAsync(line);
            Assert.True(different <= own, line);
            Assert.Equal(previous.BatchIndependent, engine.BatchIndependent);
            Assert.Equal(previous.BatchMinCosine ?? 1, engine.BatchMinCosine ?? 1, 1e-6);

            (EmbeddingProbe, double) Measure(bool engine)
            {
                options.EngineDeviceCheck = engine;
                var watch = Stopwatch.StartNew();
                Assert.NotNull(provider.SpotCheck());
                return (planner.Guard!.Probe(provider.Model, gpu is null ? EmbeddingDevices.Cpu : EmbeddingDevices.Of(gpu))!, watch.Elapsed.TotalSeconds);
            }
        }
    }

    private async Task ReportAsync(string line)
    {
        output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_RESULTS_FILE") is { Length: > 0 } file) await File.AppendAllTextAsync(file, line + Environment.NewLine, Ct);
    }

    /// <summary>Loads the model on the CPU with a space another device made, whose vectors are the ones of this device or not.</summary>
    private static async Task<(EmbeddingGuardState State, EmbeddingProbe Probe)> DecideAsync(string root, EmbeddingProfile profile, string policy, bool engine,
        bool sameVectors, EmbeddingProbe? own = null)
    {
        var guard = new EmbeddingVectorGuard(new EmbeddingVectorSpaceStore(), () => new EmbeddingHardwareSettings { FallbackPolicy = policy });
        guard.Establish(profile, Other, "Other GPU", EmbeddingVectorSpaceOrigins.Established);
        guard.Record(Probe(sameVectors ? own!.Decode() : RandomVectors(new Random(3), 8), Other, profile.Model));
        using var provider = new OnnxEmbeddingProvider(profile, root, 2, new EmbeddingOptions { Acceleration = EmbeddingAcceleration.Cpu, EngineDeviceCheck = engine },
            planner: new Planner(null, guard));
        // Queries always run; passages may be paused.
        await provider.EmbedAsync(["order"], EmbeddingPurpose.Query, Ct);
        return (provider.GuardState!, guard.Probe(profile.Model, EmbeddingDevices.Cpu)!);
    }

    /// <summary>A generated model with its tokenizer and manifest, as an installation from Hugging Face leaves it.</summary>
    private static EmbeddingProfile SmallModel(string root)
    {
        const string id = "hf-tiny-device-check";
        var directory = Directory.CreateDirectory(Path.Join(root, id)).FullName;
        File.WriteAllBytes(Path.Join(directory, ModelCatalog.ModelFileName), TinyOnnx.Build().Model);
        File.WriteAllBytes(Path.Join(directory, ModelCatalog.TokenizerFileName), FakeEmbeddingHub.Tokenizer);
        var manifest = new HfEmbeddingManifest
        {
            Id = id, DisplayName = "Tiny", Repository = FakeEmbeddingHub.Repository, Revision = FakeEmbeddingHub.Commit, OnnxPath = "onnx/model.onnx",
            Files = [], Pooling = EmbeddingPooling.Mean, Dimensions = 8, MaxTokens = 48,
        };
        manifest.Write(directory);
        var profile = ModelCatalog.CreateProfile(manifest.ToCatalogModel(), "tiny", "Tiny");
        profile.Dimensions = 8;
        return profile;
    }

    private static LocalEmbeddingSession Open(string root, EmbeddingProfile profile, out IEmbeddingTokenizer tokenizer, Func<IEmbeddingTokenizer, IEmbeddingTokenizer>? wrap = null)
    {
        var directory = Path.Join(root, profile.Model);
        tokenizer = EmbeddingTokenizer.Load(Path.Join(directory, ModelCatalog.TokenizerFileName));
        if (wrap is not null) tokenizer = wrap(tokenizer);
        return LocalEmbeddingSession.OpenCpu(HfEmbeddingManifest.TryRead(directory)!.ToCatalogModel(), directory, tokenizer, Ct);
    }

    /// <summary>Has no token for one text.</summary>
    private sealed class WithoutTokens(IEmbeddingTokenizer tokenizer, string empty) : IEmbeddingTokenizer
    {
        public int PadId => tokenizer.PadId;

        public int[] Encode(string text, int maxTokens) => text == empty ? [] : tokenizer.Encode(text, maxTokens);
    }

    private sealed class Planner(EmbeddingGpu? gpu, EmbeddingVectorGuard guard) : IEmbeddingDevicePlanner
    {
        public long Version => 1;

        public EmbeddingVectorGuard? Guard => guard;

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) => ValueTask.FromResult(new EmbeddingDevicePlan
        {
            Choice = gpu is null ? EmbeddingDeviceChoices.Cpu : EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu, Sessions = 1,
        });
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("ci-engine-device-check-").FullName;

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (IOException) { /* a virus scanner may still read a file; the system cleans its temporary folder */ }
        }
    }
}
