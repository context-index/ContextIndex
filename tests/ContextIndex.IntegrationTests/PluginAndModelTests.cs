using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests;

public sealed class PluginLoaderTests
{
    private static string? SampleAssembly()
    {
        var root = FindRepositoryRoot();
        return root is null ? null : Directory.EnumerateFiles(Path.Combine(root, "samples", "ContextIndex.Samples.ProtoAnalyzer", "bin"),
            "ContextIndex.Samples.ProtoAnalyzer.dll", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    internal static string? FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.sln"))) return dir.FullName;
        return null;
    }

    [Fact]
    public void Loads_only_enabled_and_hash_approved_plugins()
    {
        var sample = SampleAssembly();
        Assert.SkipWhen(sample is null, "Sample plugin not built.");
        var plugins = Path.Combine(Path.GetTempPath(), "ci-plugins-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(plugins, "proto"));
        File.Copy(sample!, Path.Combine(plugins, "proto", Path.GetFileName(sample!)));
        try
        {
            var hash = PluginLoader.Hash(sample!);

            var disabled = new PluginLoader(new PluginOptions { Enabled = false, ApprovedSha256 = [hash] }, plugins, NullLogger.Instance).Load();
            Assert.Equal("disabled", Assert.Single(disabled.Statuses).State);
            Assert.Empty(disabled.ContentAnalyzers);

            var unapproved = new PluginLoader(new PluginOptions { Enabled = true }, plugins, NullLogger.Instance).Load();
            Assert.Equal("not-approved", Assert.Single(unapproved.Statuses).State);
            Assert.Empty(unapproved.ContentAnalyzers);

            var approved = new PluginLoader(new PluginOptions { Enabled = true, ApprovedSha256 = [hash.ToUpperInvariant()] }, plugins, NullLogger.Instance).Load();
            var status = Assert.Single(approved.Statuses);
            Assert.Equal("loaded", status.State);
            var analyzer = Assert.Single(approved.ContentAnalyzers);
            Assert.Equal("proto", analyzer.Id);
            Assert.Equal("plugin:sample-proto", approved.GetOrigin(analyzer.GetType()));
            Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("api/orders.proto", ".proto", 10, Core.Projects.SourceKind.Code)));
        }
        finally
        {
            try { Directory.Delete(plugins, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

public sealed class TokenizerAndModelTests
{
    [Fact]
    public void Model_download_urls_use_the_configured_mirror()
    {
        var model = ModelCatalog.Models[0];
        var file = model.Files[0];
        Assert.Equal($"{model.Repository}/resolve/{model.Revision}/{file.RemotePath}", ModelCatalog.DownloadUrl(model, file));
        Assert.Equal($"https://mirror.example.org/hf/Xenova/multilingual-e5-small/resolve/{model.Revision}/{file.RemotePath}",
            ModelCatalog.DownloadUrl(model, file, "https://mirror.example.org/hf/"));
    }

    /// <summary>Directory containing tokenizer.json and model.onnx (set CONTEXTINDEX_TEST_MODEL_DIR to run).</summary>
    private static string? ModelDirectory => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");

    [Fact]
    public void Unigram_tokenizer_matches_reference_implementation()
    {
        var dir = ModelDirectory;
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "tokenizer.json")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with tokenizer.json.");
        var tokenizer = UnigramTokenizer.Load(Path.Combine(dir!, "tokenizer.json"));
        var golden = JsonSerializer.Deserialize<List<GoldenCase>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "tokenizer_golden.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.NotEmpty(golden);
        foreach (var item in golden)
            Assert.Equal(item.Ids, tokenizer.Encode(item.Text));
    }

    [Fact]
    public async Task Onnx_model_produces_normalized_multilingual_embeddings()
    {
        var dir = ModelDirectory;
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var models = Path.GetDirectoryName(dir!)!;
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir!);
        using var provider = new OnnxEmbeddingProvider(profile, models);
        Assert.True((await provider.CheckAvailabilityAsync(CancellationToken.None)).Available);
        var vectors = await provider.EmbedAsync(
        [
            "Die Tabelle Bestellungen speichert alle Kundenaufträge.",
            "The orders table stores all customer orders.",
            "La table des commandes contient toutes les commandes des clients.",
            "Der Wetterbericht für morgen meldet Regen in Berlin.",
        ], EmbeddingPurpose.Passage, CancellationToken.None);
        Assert.All(vectors, v => Assert.Equal(384, v.Length));
        Assert.All(vectors, v => Assert.InRange(MathF.Sqrt(v.Sum(x => x * x)), 0.999f, 1.001f));
        static float Dot(float[] a, float[] b) => a.Zip(b, (x, y) => x * y).Sum();
        // Cross-lingual paraphrases are closer to each other than to an unrelated sentence.
        Assert.True(Dot(vectors[0], vectors[1]) > Dot(vectors[0], vectors[3]));
        Assert.True(Dot(vectors[2], vectors[1]) > Dot(vectors[2], vectors[3]));
    }

    private sealed record GoldenCase(string Text, int[] Ids);
}
