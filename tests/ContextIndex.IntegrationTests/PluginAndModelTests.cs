// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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

    internal static PluginRuntime Runtime(string plugins, bool enabled, params string[] approved) =>
        new(new PluginOptions { Enabled = enabled, ApprovedSha256 = [.. approved] }, plugins, plugins + "-native", NullLogger.Instance, isDevelopment: true);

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

            var disabled = Runtime(plugins, enabled: false, hash);
            disabled.LoadAtStartup(() => throw new InvalidOperationException("The database is not read when plugin loading is disabled."));
            Assert.Empty(disabled.Describe());
            Assert.Empty(disabled.Current.Plugins);

            var unapproved = Runtime(plugins, enabled: true);
            unapproved.LoadAtStartup(() => []);
            Assert.Empty(unapproved.Describe());
            Assert.Empty(unapproved.Current.Plugins);

            var approved = Runtime(plugins, enabled: true, hash.ToUpperInvariant());
            approved.LoadAtStartup(() => []);
            var status = Assert.Single(approved.Describe());
            Assert.Equal(PluginRuntimeState.Active, status.State);
            Assert.Equal("sample-proto", status.PluginId);
            Assert.Equal(["content-analyzer:proto"], status.Contributions);
            var contribution = Assert.Single(approved.Current.Plugins);
            Assert.Equal("plugin:sample-proto", contribution.Origin);
            var analyzer = Assert.Single(contribution.ContentAnalyzers);
            Assert.Equal("proto", analyzer.Id);
            Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("api/orders.proto", ".proto", 10, Core.Projects.SourceKind.Code)));
        }
        finally
        {
            try { Directory.Delete(plugins, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void A_plugin_built_for_the_previous_dotnet_major_loads_in_the_host()
    {
        // The plugin SDK also targets net10.0 (docs/PLUGINS.md, "Target frameworks"); the sample builds for both frameworks.
        var root = FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository not found.");
        var sample = Directory.EnumerateFiles(Path.Combine(root!, "samples", "ContextIndex.Samples.ProtoAnalyzer", "bin"),
                "ContextIndex.Samples.ProtoAnalyzer.dll", SearchOption.AllDirectories)
            .Where(p => Path.GetFileName(Path.GetDirectoryName(p)) == "net10.0").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        Assert.SkipWhen(sample is null, "The net10.0 build of the sample plugin is missing (build the solution or the integration tests).");
        using (var stream = File.OpenRead(sample!))
        using (var pe = new System.Reflection.PortableExecutable.PEReader(stream))
        {
            var reader = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            var runtime = reader.AssemblyReferences.Select(reader.GetAssemblyReference).Single(r => reader.GetString(r.Name) == "System.Runtime");
            Assert.Equal(10, runtime.Version.Major);
        }
        var plugins = Path.Combine(Path.GetTempPath(), "ci-plugins-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(plugins, "proto"));
        File.Copy(sample!, Path.Combine(plugins, "proto", Path.GetFileName(sample!)));
        try
        {
            var runtime = Runtime(plugins, enabled: true, PluginLoader.Hash(sample!));
            runtime.LoadAtStartup(() => []);
            var status = Assert.Single(runtime.Describe());
            Assert.Equal(PluginRuntimeState.Active, status.State);
            var analyzer = Assert.Single(Assert.Single(runtime.Current.Plugins).ContentAnalyzers);
            Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("api/orders.proto", ".proto", 10, Core.Projects.SourceKind.Code)));
        }
        finally
        {
            try { Directory.Delete(plugins, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void Plugin_metadata_is_read_without_running_plugin_code()
    {
        var sample = SampleAssembly();
        Assert.SkipWhen(sample is null, "Sample plugin not built.");
        var metadata = PluginMetadataReader.TryRead(File.ReadAllBytes(sample!));
        Assert.NotNull(metadata);
        Assert.Equal("ContextIndex.Samples.ProtoAnalyzer", metadata.AssemblyName);
        var entry = Assert.Single(metadata.EntryPoints);
        Assert.Equal("ContextIndex.Samples.ProtoAnalyzer.ProtoPlugin", entry.TypeName);
        Assert.Equal("sample-proto", entry.Id);
        Assert.Equal("Protocol Buffers (sample plugin)", entry.DisplayName);
        Assert.Equal("1.0.0", entry.Version);
        // Native or non-.NET files have no metadata.
        Assert.Null(PluginMetadataReader.TryRead([0x4D, 0x5A, 0x00, 0x01]));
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

/// <summary>Plugins are loaded from the verified bytes and their dependencies need approval too.</summary>
public sealed class PluginIntegrityTests
{
    private static string? SampleAssembly()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        return root is null ? null : Directory.EnumerateFiles(Path.Combine(root, "samples", "ContextIndex.Samples.ProtoAnalyzer", "bin"),
            "ContextIndex.Samples.ProtoAnalyzer.dll", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    [Fact]
    public void Approved_plugins_are_loaded_from_the_hashed_bytes_and_a_swapped_file_is_rejected()
    {
        var sample = SampleAssembly();
        Assert.SkipWhen(sample is null, "Sample plugin not built.");
        var plugins = Path.Combine(Path.GetTempPath(), "ci-plugins-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(plugins, "proto"));
        var target = Path.Combine(plugins, "proto", Path.GetFileName(sample!));
        File.Copy(sample!, target);
        try
        {
            var hash = PluginLoader.Hash(sample!);
            var loaded = PluginLoaderTests.Runtime(plugins, enabled: true, hash);
            loaded.LoadAtStartup(() => []);
            var analyzer = Assert.Single(Assert.Single(loaded.Current.Plugins).ContentAnalyzers);
            // Loaded from memory (the verified bytes), not from the path that could be swapped after the check.
            Assert.Equal("", analyzer.GetType().Assembly.Location);
            // Its own load context, not collectible: collecting one corrupts the process on .NET 10.0.15 and 11.0.0 (docs/PLUGIN-LOAD-CONTEXTS.md).
            var context = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(analyzer.GetType().Assembly)!;
            Assert.NotSame(System.Runtime.Loader.AssemblyLoadContext.Default, context);
            Assert.False(context.IsCollectible);

            // A swapped file (different bytes) is never loaded under the old approval.
            var bytes = File.ReadAllBytes(sample!);
            bytes[^1] ^= 0xFF;
            File.WriteAllBytes(target, bytes);
            var swapped = PluginLoaderTests.Runtime(plugins, enabled: true, hash);
            swapped.LoadAtStartup(() => []);
            Assert.Empty(swapped.Describe());
            Assert.Empty(swapped.Current.Plugins);
        }
        finally
        {
            try { Directory.Delete(plugins, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void Dependencies_next_to_a_plugin_need_their_own_approval()
    {
        var sample = SampleAssembly();
        Assert.SkipWhen(sample is null, "Sample plugin not built.");
        var directory = Path.Combine(Path.GetTempPath(), "ci-plugin-deps-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(directory);
        // The "dependency" is an assembly the host does not provide.
        File.Copy(sample!, Path.Combine(directory, Path.GetFileName(sample!)));
        var pluginPath = Path.Combine(directory, "Some.Plugin.dll");
        File.Copy(sample!, pluginPath);
        var native = Path.Combine(directory, "native");
        try
        {
            var dependency = new System.Reflection.AssemblyName("ContextIndex.Samples.ProtoAnalyzer");
            var unapproved = new PluginLoader.PluginLoadContext(pluginPath, directory, new HashSet<string>(), native, NullLogger.Instance);
            Assert.ThrowsAny<FileNotFoundException>(() => unapproved.LoadFromAssemblyName(dependency));
            Assert.Contains(Path.GetFileName(sample!), unapproved.RejectedDependencies);

            var approved = new PluginLoader.PluginLoadContext(pluginPath, directory, new HashSet<string> { PluginLoader.Hash(sample!) }, native, NullLogger.Instance);
            var assembly = approved.LoadFromAssemblyName(dependency);
            Assert.Equal("", assembly.Location);

            // Dependencies outside the plugins directory are never loaded, even with an approved hash.
            var outside = new PluginLoader.PluginLoadContext(pluginPath, Path.Combine(directory, "elsewhere"), new HashSet<string> { PluginLoader.Hash(sample!) }, native,
                NullLogger.Instance);
            Assert.ThrowsAny<FileNotFoundException>(() => outside.LoadFromAssemblyName(dependency));
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
