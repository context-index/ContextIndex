// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using EngineModels = ContextIndex.Engine.Models;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The installer of ContextIndex Engine in the models directory of the product (docs/design/ENGINE-ADOPTION.md, slice 5): both installers and
/// both layouts share one folder, and nothing that is installed is damaged by an installation, an interruption or a switch between them.
/// The models are the catalog's ids with small files, served by a local mirror.
/// </summary>
public sealed class EngineModelInstallerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Weights = Bytes(300_000, 1);
    private static readonly byte[] Tokenizer = Bytes(5_000, 2);

    private static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static ModelFile FileOf(string remote, string local, byte[] content) => new(remote, local, Convert.ToHexStringLower(SHA256.HashData(content)), content.Length);

    /// <summary>A catalog model with small files.</summary>
    private static CatalogModel Small(string id, byte[]? weights = null) => ModelCatalog.Find(id)! with
    {
        Files = [FileOf("onnx/model.onnx", ModelCatalog.ModelFileName, weights ?? Weights), FileOf("tokenizer.json", ModelCatalog.TokenizerFileName, Tokenizer)],
    };

    /// <summary>A mirror with range requests. <see cref="CutAfter"/> ends the next answer for the weights after so many bytes.</summary>
    private sealed class Mirror : IAsyncDisposable
    {
        private LocalHttpServer server = null!;

        public byte[] Weights { get; set; } = EngineModelInstallerTests.Weights;
        public int? CutAfter { get; set; }
        public string BaseUrl => server.BaseUrl;
        public IReadOnlyList<(string File, string? Range)> Requests =>
            [.. server.Requests.Select(r => (r.PathAndQuery[(r.PathAndQuery.LastIndexOf('/') + 1)..], r.Headers.GetValueOrDefault("Range")))];

        public static async Task<Mirror> StartAsync()
        {
            var mirror = new Mirror();
            mirror.server = await LocalHttpServer.StartAsync(mirror.AnswerAsync);
            return mirror;
        }

        private async Task AnswerAsync(HttpContext context)
        {
            var weights = context.Request.Path.Value!.EndsWith("/onnx/model.onnx", StringComparison.Ordinal);
            var content = weights ? Weights : Tokenizer;
            var from = 0;
            if (context.Request.GetTypedHeaders().Range?.Ranges.Single().From is { } start)
            {
                from = (int)start;
                context.Response.StatusCode = StatusCodes.Status206PartialContent;
                context.Response.Headers.ContentRange = $"bytes {from}-{content.Length - 1}/{content.Length}";
            }
            var end = content.Length;
            if (weights && CutAfter is { } cut)
            {
                CutAfter = null;
                end = Math.Min(end, from + cut);
            }
            // No Content-Length: a cut answer ends early without an error of the connection.
            await context.Response.Body.WriteAsync(content.AsMemory(from, end - from));
        }

        public ValueTask DisposeAsync() => server.DisposeAsync();
    }

    private static string Models(TestEnvironment env) => env.Services.GetRequiredService<IDataPaths>().ModelsDirectory;

    private static string FolderOf(TestEnvironment env, CatalogModel model) => Path.Join(Models(env), ModelCatalog.SafeDirectoryName(model.Id));

    private static ModelDownloadService Downloads(TestEnvironment env, Mirror mirror, bool engine = true) => new(
        env.Services.GetRequiredService<IHttpClientFactory>(), env.Services.GetRequiredService<IDataPaths>(), env.Services.GetRequiredService<IEmbeddingService>(),
        new ContextIndexOptions { Models = new ModelOptions { DownloadBaseUrl = mirror.BaseUrl, EngineInstaller = engine } },
        NullLogger<ModelDownloadService>.Instance);

    /// <summary>Every file below a folder with its content hash and time, without the engine's lock files (they stay and are empty).</summary>
    private static Dictionary<string, (string Hash, DateTime Written)> Snapshot(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(".lock", StringComparison.Ordinal))
            .ToDictionary(path => Path.GetRelativePath(folder, path).Replace('\\', '/'),
                path => (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), File.GetLastWriteTimeUtc(path)), StringComparer.Ordinal);

    private static void AssertInstalled(TestEnvironment env, CatalogModel model, byte[] weights)
    {
        Assert.Equal(weights, File.ReadAllBytes(Path.Join(FolderOf(env, model), ModelCatalog.ModelFileName)));
        Assert.Equal(Tokenizer, File.ReadAllBytes(Path.Join(FolderOf(env, model), ModelCatalog.TokenizerFileName)));
    }

    /// <summary>Nothing is left of an installation in the engine's working folders.</summary>
    private static void AssertNoLeftovers(TestEnvironment env)
    {
        foreach (var name in new[] { ".engine-staging", ".replaced", ".engine-downloads" })
        {
            var folder = Path.Join(Models(env), name);
            Assert.True(!Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any(), $"{name} is not empty.");
        }
    }

    [Fact]
    public void Every_catalog_model_has_the_same_folder_and_the_same_pinned_files_in_both_layouts()
    {
        // The constructor checks every manifest: ids, file names, checksums, sizes, repository and commit.
        var engine = new EngineModels.ModelCatalog(ModelCatalog.Models.Select(EngineModelInstaller.ManifestOf));
        Assert.Equal(ModelCatalog.Models.Count, engine.Models.Count);
        foreach (var model in ModelCatalog.Models)
        {
            var manifest = engine.Find(model.Id)!;
            Assert.Equal(ModelCatalog.SafeDirectoryName(model.Id), manifest.Id);
            Assert.Equal(model.TotalBytes, manifest.TotalBytes);
            Assert.Equal(model.Files.Select(f => (f.LocalName, f.RemotePath, f.Sha256)), manifest.Files.Select(f => (f.Path, f.RemotePath!, f.Sha256)));
            Assert.Equal(model.Repository, "https://huggingface.co/" + manifest.Repository);
            Assert.Equal(model.RequiresLicenseAcceptance, manifest.Licence.RequiresAcceptance);
        }
    }

    [Fact]
    public async Task A_model_installed_by_the_previous_installer_is_adopted_without_a_download()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        await Downloads(env, mirror, engine: false).DownloadAsync(model, Ct);
        AssertInstalled(env, model, Weights);
        // A file the administrator put next to the model.
        await File.WriteAllTextAsync(Path.Join(FolderOf(env, model), "notes.txt"), "keep me", Ct);
        var before = Snapshot(FolderOf(env, model));
        Assert.DoesNotContain("model.json", before.Keys);
        var requests = mirror.Requests.Count;

        await Downloads(env, mirror).DownloadAsync(model, Ct);

        Assert.Equal(requests, mirror.Requests.Count);
        var after = Snapshot(FolderOf(env, model));
        Assert.True(after.Remove("model.json"));
        Assert.Equal(before, after);
        AssertNoLeftovers(env);
    }

    [Fact]
    public async Task The_other_models_and_downloads_in_the_folder_are_not_touched()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        void Write(string path, string text)
        {
            var full = Path.Join(Models(env), path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        // A catalog model of an earlier version (other files than the catalog pins now), a model from Hugging Face, its paused download, a
        // custom model with a name the engine would not accept, and a file of the administrator.
        Write($"{ModelCatalog.BgeM3Id}/model.onnx", "older weights");
        Write("hf-tiny-int8-12345678/model.onnx", "weights");
        Write("hf-tiny-int8-12345678/contextindex-hf.json", "{}");
        Write(".hf-downloads/hf-other-fp32-87654321/model.onnx.partial", "half");
        Write("My Model/model.onnx", "custom");
        Write("readme.txt", "ours");
        var before = Snapshot(Models(env));

        EngineModelInstaller.Recover(Models(env));
        Assert.Equal(before, Snapshot(Models(env)));
        var model = Small(ModelCatalog.DefaultModelId);
        await Downloads(env, mirror).DownloadAsync(model, Ct);
        EngineModelInstaller.Recover(Models(env));

        AssertInstalled(env, model, Weights);
        Assert.Equal(before, Snapshot(Models(env)).Where(f => !f.Key.StartsWith(model.Id + "/", StringComparison.Ordinal)).ToDictionary());
    }

    [Fact]
    public async Task An_interrupted_update_keeps_the_installed_model_and_the_next_download_continues()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        await Downloads(env, mirror, engine: false).DownloadAsync(model, Ct);
        var before = Snapshot(FolderOf(env, model));

        // A new version of the catalog pins other weights; the connection ends in the middle.
        mirror.Weights = Bytes(400_000, 3);
        var update = Small(model.Id, mirror.Weights);
        mirror.CutAfter = 150_000;
        var downloads = Downloads(env, mirror);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => downloads.DownloadAsync(update, Ct));
        Assert.Contains("onnx/model.onnx was interrupted", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, Snapshot(FolderOf(env, model)));
        Assert.True(downloads.GetState(model.Id).Installed);

        // A restart in between keeps the partial download.
        EngineModelInstaller.Recover(Models(env));
        await Downloads(env, mirror).DownloadAsync(update, Ct);
        AssertInstalled(env, update, mirror.Weights);
        // The tokenizer was intact, so only the rest of the weights was requested.
        Assert.Equal(("model.onnx", "bytes=150000-"), mirror.Requests[^1]);
        AssertNoLeftovers(env);
    }

    [Fact]
    public async Task A_cancelled_download_installs_nothing_and_can_be_continued()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var downloads = Downloads(env, mirror);
        // Cancelled near the end of the weights, before the tokenizer is downloaded.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => downloads.DownloadAsync(model, cancellation.Token,
            new CallbackProgress(fraction => { if (fraction > 0.97) cancellation.Cancel(); })));
        Assert.False(downloads.GetState(model.Id).Installed);
        Assert.False(Directory.Exists(FolderOf(env, model)));

        var requests = mirror.Requests.Count;
        await downloads.DownloadAsync(model, Ct);
        AssertInstalled(env, model, Weights);
        Assert.DoesNotContain(mirror.Requests.Skip(requests), r => r is { File: "model.onnx", Range: null });
        AssertNoLeftovers(env);
    }

    private sealed class CallbackProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    [Fact]
    public async Task Only_the_damaged_file_of_a_model_is_downloaded_again()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        await Downloads(env, mirror).DownloadAsync(model, Ct);
        await File.WriteAllTextAsync(Path.Join(FolderOf(env, model), ModelCatalog.TokenizerFileName), "damaged", Ct);
        var requests = mirror.Requests.Count;

        await Downloads(env, mirror).DownloadAsync(model, Ct);
        AssertInstalled(env, model, Weights);
        Assert.Equal(("tokenizer.json", null), Assert.Single(mirror.Requests.Skip(requests)));
    }

    [Fact]
    public async Task A_damaged_model_of_the_previous_installer_is_repaired()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        await Downloads(env, mirror, engine: false).DownloadAsync(model, Ct);
        await File.WriteAllTextAsync(Path.Join(FolderOf(env, model), ModelCatalog.TokenizerFileName), "damaged", Ct);
        var requests = mirror.Requests.Count;

        await Downloads(env, mirror).DownloadAsync(model, Ct);
        AssertInstalled(env, model, Weights);
        Assert.Equal(("tokenizer.json", null), Assert.Single(mirror.Requests.Skip(requests)));
        AssertNoLeftovers(env);
    }

    [Fact]
    public async Task Another_version_that_another_application_installed_is_not_replaced()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var theirs = Small(ModelCatalog.DefaultModelId);
        var source = Directory.CreateTempSubdirectory("contextindex-model-source-").FullName;
        try
        {
            await File.WriteAllBytesAsync(Path.Join(source, ModelCatalog.ModelFileName), Weights, Ct);
            await File.WriteAllBytesAsync(Path.Join(source, ModelCatalog.TokenizerFileName), Tokenizer, Ct);
            var other = await EngineModels.ModelInstaller.OpenAsync(new EngineModels.ModelInstallerOptions
            {
                ModelsFolder = Models(env), Application = "Another App", Catalog = new EngineModels.ModelCatalog([EngineModelInstaller.ManifestOf(theirs)]),
            }, Ct);
            await other.InstallFromDirectoryAsync(source, EngineModelInstaller.ManifestOf(theirs), null, Ct);
        }
        finally
        {
            TestPaths.TryDeleteDirectory(source);
        }
        var before = Snapshot(FolderOf(env, theirs));

        mirror.Weights = Bytes(400_000, 3);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => Downloads(env, mirror).DownloadAsync(Small(theirs.Id, mirror.Weights), Ct));
        Assert.Contains("files of another application", error.Message, StringComparison.Ordinal);
        Assert.Empty(mirror.Requests);
        Assert.Equal(before, Snapshot(FolderOf(env, theirs)));
    }

    [Fact]
    public async Task A_model_whose_replacement_was_cut_off_is_put_back_when_the_host_starts()
    {
        var data = Directory.CreateTempSubdirectory("contextindex-models-").FullName;
        try
        {
            // The process died between the two renames: the old version is set aside, the new one is not in place yet.
            var model = Small(ModelCatalog.DefaultModelId);
            var replaced = Path.Join(data, "models", ".replaced", model.Id);
            var staging = Path.Join(data, "models", ".engine-staging", model.Id);
            Directory.CreateDirectory(replaced);
            Directory.CreateDirectory(staging);
            await File.WriteAllBytesAsync(Path.Join(replaced, ModelCatalog.ModelFileName), Weights, Ct);
            await File.WriteAllBytesAsync(Path.Join(replaced, ModelCatalog.TokenizerFileName), Tokenizer, Ct);
            await File.WriteAllTextAsync(Path.Join(staging, ModelCatalog.ModelFileName), "new", Ct);
            var before = Snapshot(replaced);

            await using var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:DataDirectory"] = data });

            Assert.True(env.Services.GetRequiredService<ModelDownloadService>().GetState(model.Id).Installed);
            Assert.Equal(before, Snapshot(FolderOf(env, model)));
            AssertNoLeftovers(env);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            TestPaths.TryDeleteDirectory(data);
        }
    }

    [Fact]
    public async Task Switching_back_to_the_previous_installer_and_forward_again_keeps_the_model_usable()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        await Downloads(env, mirror).DownloadAsync(model, Ct);
        Assert.True(File.Exists(Path.Join(FolderOf(env, model), "model.json")));

        await Downloads(env, mirror, engine: false).DownloadAsync(model, Ct);
        AssertInstalled(env, model, Weights);
        Assert.False(File.Exists(Path.Join(FolderOf(env, model), "model.json")));

        var requests = mirror.Requests.Count;
        var downloads = Downloads(env, mirror);
        await downloads.DownloadAsync(model, Ct);
        Assert.Equal(requests, mirror.Requests.Count);
        AssertInstalled(env, model, Weights);
        Assert.True(downloads.Delete(model.Id));
        Assert.False(Directory.Exists(FolderOf(env, model)));
        Assert.False(downloads.GetState(model.Id).Installed);
    }

    [Fact]
    public async Task Leftovers_of_the_previous_installer_are_removed()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.DefaultModelId);
        var stale = FolderOf(env, model) + ".download-0123abcd";
        Directory.CreateDirectory(stale);
        await File.WriteAllTextAsync(Path.Join(stale, ModelCatalog.ModelFileName), "half", Ct);
        await Downloads(env, mirror).DownloadAsync(model, Ct);
        Assert.False(Directory.Exists(stale));
        AssertInstalled(env, model, Weights);
    }

    [Fact]
    public async Task The_accepted_license_is_recorded_with_the_model()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var mirror = await Mirror.StartAsync();
        var model = Small(ModelCatalog.EmbeddingGemmaId);
        var downloads = Downloads(env, mirror);
        await Assert.ThrowsAsync<ModelLicenseNotAcceptedException>(() => downloads.DownloadAsync(model, Ct));
        Assert.Empty(mirror.Requests);
        await downloads.DownloadAsync(model, Ct, licenseAccepted: true);
        using var record = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Join(FolderOf(env, model), "model.json"), Ct));
        Assert.True(record.RootElement.GetProperty("licenceAccepted").GetBoolean());
        Assert.Equal("Gemma Terms of Use", record.RootElement.GetProperty("model").GetProperty("licence").GetProperty("name").GetString());
    }

    /// <summary>The engine checks the name of a redirect's host; that it resolves to public addresses only is checked here as well.</summary>
    [Fact]
    public async Task An_allowed_host_that_resolves_to_this_computer_is_refused()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var redirecting = await LocalHttpServer.StartAsync(context =>
        {
            context.Response.Redirect("https://localhost/model.onnx");
            return Task.CompletedTask;
        });
        var downloads = new ModelDownloadService(env.Services.GetRequiredService<IHttpClientFactory>(), env.Services.GetRequiredService<IDataPaths>(),
            env.Services.GetRequiredService<IEmbeddingService>(), new ContextIndexOptions
            {
                Models = new ModelOptions { DownloadBaseUrl = redirecting.BaseUrl },
                Chat = new ChatOptions { AllowedDownloadHosts = ["localhost"] },
            }, NullLogger<ModelDownloadService>.Instance);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => downloads.DownloadAsync(Small(ModelCatalog.DefaultModelId), Ct));
        Assert.Contains("does not resolve to public addresses only", error.Message, StringComparison.Ordinal);
        Assert.Single(redirecting.Requests);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("https://artifacts.example.org/huggingface", true)]
    [InlineData("http://127.0.0.1:8080/hf/", true)]
    [InlineData("http://localhost:8080", true)]
    // Served by the previous installer, as before.
    [InlineData("http://artifacts.example.org/huggingface", false)]
    [InlineData("https://user:pass@artifacts.example.org", false)]
    [InlineData("not a url", false)]
    public void Mirrors_the_engine_does_not_accept_are_left_to_the_previous_installer(string? mirror, bool supported) =>
        Assert.Equal(supported, EngineModelInstaller.Supports(mirror));

    [Fact]
    public void The_engine_installer_is_the_default() => Assert.True(new ContextIndexOptions().Models.EngineInstaller);
}
