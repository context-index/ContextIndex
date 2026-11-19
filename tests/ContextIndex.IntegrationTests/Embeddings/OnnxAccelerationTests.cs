using System.Numerics.Tensors;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.Configuration;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Hardware selection of the local ONNX provider: the GPU (DirectML) is optional and the provider always falls back to the
/// CPU. The selection and fallback tests run everywhere (no model, no GPU needed); the equivalence tests need the models.
/// </summary>
public sealed class OnnxAccelerationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>True when this build contains the DirectML execution provider (Windows build with -p:ContextIndexDirectML=true).</summary>
    private static bool DirectMLBuild => OrtEnv.Instance().GetAvailableProviders().Contains("DmlExecutionProvider");

    [Theory]
    [InlineData(EmbeddingAcceleration.Auto, ModelCatalog.DefaultModelId, false)]
    [InlineData(EmbeddingAcceleration.Auto, ModelCatalog.Fp16ModelId, true)]
    [InlineData(EmbeddingAcceleration.Auto, "custom-model", false)]
    [InlineData(EmbeddingAcceleration.Cpu, ModelCatalog.Fp16ModelId, false)]
    [InlineData(EmbeddingAcceleration.DirectML, ModelCatalog.DefaultModelId, true)]
    [InlineData(EmbeddingAcceleration.DirectML, "custom-model", true)]
    public void Gpu_is_tried_only_where_it_pays_off(EmbeddingAcceleration acceleration, string model, bool expected) =>
        Assert.Equal(expected, OnnxEmbeddingProvider.ShouldTryGpu(acceleration, model));

    [Fact]
    public void DirectML_is_reported_unavailable_without_failing_when_the_build_or_platform_lacks_it()
    {
        using var options = new SessionOptions();
        var reason = OnnxEmbeddingProvider.TryAddDirectML(options, 0);
        if (!OperatingSystem.IsWindows()) Assert.Contains("only available on Windows", reason);
        else if (!DirectMLBuild) Assert.Contains("does not include DirectML", reason);
        else Assert.Null(reason);
    }

    [Fact]
    public void Gpu_batches_group_texts_of_similar_length_within_the_token_budget()
    {
        var lengths = new[] { 12, 512, 300, 17, 512, 64, 290, 5 };
        var batches = OnnxEmbeddingProvider.GpuBatches(lengths);
        Assert.Equal(Enumerable.Range(0, lengths.Length), batches.SelectMany(b => b).Order());
        foreach (var batch in batches)
        {
            var padded = (batch.Max(i => lengths[i]) + 15) / 16 * 16;
            Assert.True(batch.Length == 1 || batch.Length * padded <= 8192, $"batch of {batch.Length} × {padded} tokens");
        }
        Assert.Equal([1, 4], batches[0].Take(2).Order());
    }

    [Fact]
    public void Configuration_binds_the_acceleration_mode()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextIndex:Embeddings:Acceleration"] = "cpu",
            ["ContextIndex:Embeddings:DeviceId"] = "1",
        }).Build();
        var options = configuration.GetSection("ContextIndex").Get<ContextIndexOptions>()!;
        Assert.Equal(EmbeddingAcceleration.Cpu, options.Embeddings.Acceleration);
        Assert.Equal(1, options.Embeddings.DeviceId);
        Assert.Equal(EmbeddingAcceleration.Auto, new ContextIndexOptions().Embeddings.Acceleration);
    }

    /// <summary>Requesting DirectML never breaks embedding: without it the provider runs on the CPU and says why.</summary>
    [Fact]
    public async Task Unavailable_DirectML_falls_back_to_the_CPU()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        Assert.SkipWhen(OperatingSystem.IsWindows() && DirectMLBuild, "This build contains DirectML.");
        using var provider = Provider(dir!, EmbeddingAcceleration.DirectML);
        var vectors = await provider.EmbedAsync(["Bestellungen werden nachts archiviert.", "Orders"], EmbeddingPurpose.Passage, Ct);
        Assert.False(provider.UsesGpu);
        Assert.StartsWith("CPU", provider.ExecutionStatus, StringComparison.Ordinal);
        Assert.Contains("GPU unavailable", provider.ExecutionStatus, StringComparison.Ordinal);
        Assert.All(vectors, v => Assert.InRange(TensorPrimitives.Norm(v), 0.999f, 1.001f));
        var availability = await provider.CheckAvailabilityAsync(Ct);
        Assert.True(availability.Available);
        Assert.Contains("GPU unavailable", availability.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The fp16 model gives the same vectors on the GPU (padded batches) as on the CPU (one text at a time), so its model
    /// key does not depend on the hardware. Needs CONTEXTINDEX_TEST_FP16_MODEL_DIR and a DirectML build with a GPU.
    /// </summary>
    [Fact]
    public async Task Fp16_vectors_are_equivalent_on_GPU_and_CPU()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_FP16_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_FP16_MODEL_DIR to a folder with the fp16 model.");
        using var gpu = Provider(dir!, EmbeddingAcceleration.DirectML);
        using var cpu = Provider(dir!, EmbeddingAcceleration.Cpu);
        var passages = OnnxEmbeddingEquivalenceTests.Passages();
        var onGpu = await gpu.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        Assert.SkipUnless(gpu.UsesGpu, $"No GPU: {gpu.ExecutionStatus}");
        var onCpu = await cpu.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        var cosines = onGpu.Zip(onCpu, (a, b) => TensorPrimitives.CosineSimilarity(a, b)).ToList();
        Assert.True(cosines.Min() > 0.999f, $"minimum cosine {cosines.Min():F5}");
        var query = await gpu.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
        var queryCpu = await cpu.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
        Assert.True(TensorPrimitives.CosineSimilarity(query[0], queryCpu[0]) > 0.999f);
    }

    private static OnnxEmbeddingProvider Provider(string dir, EmbeddingAcceleration acceleration)
    {
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        return new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, OnnxEmbeddingProvider.DefaultParallelism,
            new EmbeddingOptions { Acceleration = acceleration });
    }
}
