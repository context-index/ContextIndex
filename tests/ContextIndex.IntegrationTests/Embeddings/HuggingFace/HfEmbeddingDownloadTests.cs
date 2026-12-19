// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Embeddings.HuggingFace;

/// <summary>
/// Embedding models from Hugging Face end to end against a simulated Hub (no real network): search, repository check (ONNX graph read with
/// range requests), download with checksums (SHA-256 and git SHA-1), redirects and host allow-list, cancel and resume, license acceptance,
/// installation with the trial inference in ONNX Runtime, use in an embedding profile, survival of a restart, removal, audit and the anonymous
/// usage statistics (classes only).
/// </summary>
public sealed class HfEmbeddingDownloadTests : IAsyncLifetime
{
    private readonly HfEmbeddingFactory factory = new();
    private HfEmbeddingDownloadService Downloads => factory.Downloads;
    private static readonly HfEmbeddingDownloadRequest Request = new() { Repository = FakeEmbeddingHub.Repository, File = "onnx/model.onnx" };

    public async ValueTask InitializeAsync() => await factory.EnsureAdminAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (var manifest in HfEmbeddingModels.Manifests.Where(m => m.Repository == FakeEmbeddingHub.Repository)) HfEmbeddingModels.Remove(manifest.Id);
        await factory.DisposeAsync();
    }

    private string StagingDirectory(string modelId) =>
        Path.Combine(factory.Services.GetRequiredService<IDataPaths>().ModelsDirectory, HfEmbeddingDownloadService.StagingFolder, modelId);

    /// <summary>
    /// Whether the staging folder of an installed download is gone: at once, or by the next listings when another process (a virus scanner
    /// reading a file that was just written) held it open while the download finished.
    /// </summary>
    private async Task<bool> StagingRemovedAsync(string modelId)
    {
        for (var i = 0; i < 200 && Directory.Exists(StagingDirectory(modelId)); i++)
        {
            _ = Downloads.List();
            await Task.Delay(50);
        }
        return !Directory.Exists(StagingDirectory(modelId));
    }

    private async Task<List<string>> AuditAsync(string target)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.Where(a => a.Target == target).Select(a => a.Action).ToListAsync();
    }

    [Fact]
    public async Task Search_merges_both_embedding_pipelines_and_counts_only_while_statistics_are_on()
    {
        var counters = factory.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Enabled = false;
        counters.Clear();
        var result = await Downloads.SearchAsync(new HfEmbeddingSearchRequest { Query = "minilm-l6" }, CancellationToken.None);
        Assert.Contains(result.Hits, h => h.Id == "sentence-transformers/all-MiniLM-L6-v2");
        Assert.Contains(result.Hits, h => h.Id == "Xenova/all-MiniLM-L6-v2");
        Assert.Equal(result.Hits.OrderByDescending(h => h.Downloads).Select(h => h.Id), result.Hits.Select(h => h.Id));
        Assert.Empty(counters.Snapshot());
        // Both requests carry the ONNX filter and one of the two pipelines; the query is never counted, only the use.
        var searches = factory.Hub.Requests.Where(r => r.RequestUri!.AbsolutePath == "/api/models").Select(r => r.RequestUri!.Query).ToList();
        Assert.Contains(searches, q => q.Contains("pipeline_tag=feature-extraction", StringComparison.Ordinal) && q.Contains("filter=onnx", StringComparison.Ordinal));
        Assert.Contains(searches, q => q.Contains("pipeline_tag=sentence-similarity", StringComparison.Ordinal));

        await Downloads.SearchAsync(new HfEmbeddingSearchRequest { Query = "include-unusable", ShowUnusable = true }, CancellationToken.None);
        var expanded = factory.Hub.Requests.Select(r => r.RequestUri!.Query).Where(q => q.Contains("include-unusable", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, expanded.Length);
        Assert.All(expanded, q => Assert.DoesNotContain("filter=onnx", q, StringComparison.Ordinal));

        counters.Enabled = true;
        try
        {
            var permissive = await Downloads.SearchAsync(new HfEmbeddingSearchRequest { Query = "minilm-l6", PermissiveOnly = true, Sort = "likes" }, CancellationToken.None);
            Assert.All(permissive.Hits, h => Assert.True(h.Permissive));
            Assert.Equal(1, counters.Snapshot()["feature:" + HfEmbeddingDownloadService.SearchFeature]);
            Assert.DoesNotContain(counters.Snapshot().Keys, k => k.Contains("minilm", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            counters.Enabled = false;
            counters.Clear();
        }
    }

    [Fact]
    public async Task The_check_reads_the_sentence_transformers_configuration_and_the_onnx_graph()
    {
        var (repository, check) = await Downloads.CheckAsync(FakeEmbeddingHub.Repository, null, "onnx/model.onnx", CancellationToken.None);
        Assert.Equal(FakeEmbeddingHub.Commit, repository.Commit);
        Assert.Equal(["mean"], repository.PoolingModes);
        Assert.True(repository.Normalize);
        Assert.Equal(8, repository.Dimensions);
        Assert.Equal(128, repository.MaxSequenceLength);
        Assert.Equal("query: ", repository.QueryPrefix);
        Assert.Equal("passage: ", repository.PassagePrefix);
        Assert.Equal("WordPiece", repository.TokenizerType);
        Assert.Equal(["onnx/model.onnx", "onnx/model_ext.onnx", "onnx/model_logits.onnx"], repository.Variants.Select(v => v.Path).Order(StringComparer.Ordinal));
        Assert.Equal(["onnx/model_ext.onnx_data"], repository.Variants.Single(v => v.Path == "onnx/model_ext.onnx").ExternalData.Select(f => f.Path));
        Assert.NotNull(check);
        Assert.True(check.Compatible, string.Join(" | ", check.BlockingReasons));
        Assert.True(check.Onnx!.Complete);
        Assert.Equal(["input_ids", "attention_mask"], check.Onnx.Inputs!.Select(i => i.Name));
        Assert.Equal(EmbeddingPooling.Mean, check.Pooling);
        // The tokenizer type came from a range request, not the whole file.
        Assert.Contains(factory.Hub.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/tokenizer.json", StringComparison.Ordinal) && r.Headers.Range is not null);

        var (_, logits) = await Downloads.CheckAsync(FakeEmbeddingHub.Repository, null, "onnx/model_logits.onnx", CancellationToken.None);
        Assert.False(logits!.Compatible);
        Assert.Contains(logits.BlockingReasons, r => r.Contains("logits", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_onnx_conversion_without_sentence_transformers_files_uses_those_of_its_base_model()
    {
        var (repository, check) = await Downloads.CheckAsync(FakeEmbeddingHub.ExportRepository, null, "onnx/model.onnx", CancellationToken.None);
        Assert.Equal(FakeEmbeddingHub.Repository, repository.BaseModel);
        Assert.Equal(["mean"], repository.PoolingModes);
        Assert.Equal($"{FakeEmbeddingHub.Repository}: 1_Pooling/config.json", repository.PoolingSource);
        Assert.Equal(128, repository.MaxSequenceLength);
        Assert.Equal("query: ", repository.QueryPrefix);
        Assert.Contains(FakeEmbeddingHub.Repository, Assert.Single(check!.Checks, c => c.Code == "pooling").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(check.Checks, c => c.Code == "pooling-none");
        // It declares no license: the base model's as a hint, the acceptance is still required.
        Assert.Null(repository.License);
        Assert.Equal("mit", repository.BaseModelLicense);
        Assert.Equal(HfCheckLevel.Warning, Assert.Single(check.Checks, c => c.Code == "license-base").Level);
    }

    [Fact]
    public async Task An_incompatible_file_is_refused_before_anything_is_downloaded()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Downloads.StartAsync(Request with { File = "onnx/model_logits.onnx" }, "admin", null, CancellationToken.None));
        Assert.Contains("cannot run with the built-in ONNX provider", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Hub.Requests, r => r.RequestUri!.Host == FakeEmbeddingHub.Cdn && r.Headers.Range is null);
        await Assert.ThrowsAsync<ArgumentException>(() => Downloads.StartAsync(Request with { File = "../../etc/model.onnx" }, "admin", null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => Downloads.StartAsync(Request with { File = "onnx/model.onnx_data" }, "admin", null, CancellationToken.None));
    }

    [Fact]
    public async Task A_model_is_downloaded_verified_installed_tested_and_usable_in_a_profile()
    {
        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        Assert.Equal(HfEmbeddingFactory.ModelId("onnx/model.onnx"), started.ModelId);
        var done = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
        Assert.True(done.State == HfEmbeddingDownloadStates.Completed, done.Error);

        // Installed like a catalog model: files, manifest with pinned commit and checksums, the trial inference, the registry.
        var paths = factory.Services.GetRequiredService<IDataPaths>();
        var folder = Path.Combine(paths.ModelsDirectory, started.ModelId);
        Assert.Equal(FakeEmbeddingHub.Model, await File.ReadAllBytesAsync(Path.Combine(folder, "model.onnx")));
        Assert.Equal(FakeEmbeddingHub.Tokenizer, await File.ReadAllBytesAsync(Path.Combine(folder, "tokenizer.json")));
        var manifest = HfEmbeddingManifest.TryRead(folder)!;
        Assert.Equal(FakeEmbeddingHub.Commit, manifest.Revision);
        Assert.Equal("onnx/model.onnx", manifest.OnnxPath);
        Assert.Equal(FakeEmbeddingHub.Sha256(FakeEmbeddingHub.Model), manifest.Files.Single(f => f.LocalName == "model.onnx").Sha256);
        Assert.Equal(FakeEmbeddingHub.GitSha1(FakeEmbeddingHub.Tokenizer), manifest.Files.Single(f => f.LocalName == "tokenizer.json").GitSha1);
        Assert.True(manifest.SmokeTest!.Ok, manifest.SmokeTest.Error);
        Assert.Equal(8, manifest.SmokeTest.Dimensions);
        Assert.Equal(EmbeddingPooling.Mean, manifest.Pooling);
        Assert.Equal("query: ", manifest.QueryPrefix);
        Assert.True(await StagingRemovedAsync(started.ModelId), "staging folder removed");
        var model = ModelCatalog.Find(started.ModelId)!;
        Assert.Equal(8, model.Dimensions);
        Assert.Contains(ModelCatalog.Available, m => m.Id == started.ModelId);
        Assert.False(ModelCatalog.IsBuiltIn(started.ModelId));
        var downloads = factory.Services.GetRequiredService<ModelDownloadService>();
        Assert.True(downloads.GetState(started.ModelId).Installed);
        Assert.True((await downloads.VerifyAsync(started.ModelId, CancellationToken.None)).Valid);

        // A profile with the model: the model key names the model id (repository + file) and the pinned commit; it embeds.
        var profile = ModelCatalog.CreateProfile(model, "hf-tiny", model.DisplayName);
        Assert.Equal($"onnx:{started.ModelId}@{FakeEmbeddingHub.Commit[..12]}", profile.ModelKey);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(profile);
            var embeddings = scope.ServiceProvider.GetRequiredService<IEmbeddingService>();
            embeddings.Invalidate();
            var provider = (await embeddings.GetProviderAsync("hf-tiny", CancellationToken.None))!;
            Assert.True((await provider.CheckAvailabilityAsync(CancellationToken.None)).Available);
            var vectors = await provider.EmbedAsync(["the order was cancelled", "bestellung storniert"], EmbeddingPurpose.Passage, CancellationToken.None);
            Assert.All(vectors, v => Assert.Equal(8, v.Length));
            Assert.InRange(Math.Sqrt(vectors[0].Sum(x => x * x)), 0.999, 1.001);
            Assert.Contains(await scope.ServiceProvider.GetRequiredService<ProjectEmbeddingService>().GetChoicesAsync(true, CancellationToken.None),
                c => c.Model == started.ModelId);
        }

        // Audited; counted only as a class.
        var audit = await AuditAsync(started.ModelId);
        Assert.Contains("model.hf-download-started", audit);
        Assert.Contains("model.hf-installed", audit);
        Assert.DoesNotContain("model.hf-license-accepted", audit);
        using (var scope = factory.Services.CreateScope())
        {
            var hours = await new UsageSourceReader(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>())
                .ReadAsync(DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(1), CancellationToken.None);
            var keys = hours.Values.SelectMany(h => h.Values.Keys).ToList();
            Assert.Contains("embedding.model_downloads{source=huggingface}", keys);
            Assert.DoesNotContain(keys, k => k.Contains("tiny", StringComparison.Ordinal) || k.Contains("acme", StringComparison.Ordinal));
        }

        // A restart reads the model from its manifest; removal is audited and unregisters it.
        HfEmbeddingModels.Remove(started.ModelId);
        Assert.Null(ModelCatalog.Find(started.ModelId));
        Assert.True(HfEmbeddingModels.Load(paths.ModelsDirectory) >= 1);
        Assert.NotNull(ModelCatalog.Find(started.ModelId));
        Assert.True(await Downloads.DeleteAsync(started.ModelId, "admin", null));
        Assert.False(Directory.Exists(folder));
        Assert.Null(ModelCatalog.Find(started.ModelId));
        Assert.Contains("model.hf-deleted", await AuditAsync(started.ModelId));
        Assert.False(await Downloads.DeleteAsync(started.ModelId, "admin", null));
    }

    [Fact]
    public async Task A_staging_folder_held_open_by_another_process_is_never_a_paused_download_and_is_removed_later()
    {
        // Windows holds the directory entry until the scanner closes its handle. Unix can unlink an open file.
        var modelId = HfEmbeddingFactory.ModelId("onnx/model.onnx");
        var staging = StagingDirectory(modelId);
        Directory.CreateDirectory(staging);
        var held = new FileStream(Path.Combine(staging, "scanner.tmp"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            var done = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
            Assert.True(done.State == HfEmbeddingDownloadStates.Completed, done.Error);
            Assert.NotNull(ModelCatalog.Find(modelId));
            Assert.Equal(OperatingSystem.IsWindows(), Directory.Exists(staging));
            Assert.False(File.Exists(Path.Combine(staging, "download.json")), "the marker of a resumable download is gone");
            if (!OperatingSystem.IsWindows())
            {
                // Recreate the markerless residue so the subsequent listing exercises recovery on Unix too.
                Directory.CreateDirectory(staging);
                await File.WriteAllTextAsync(Path.Combine(staging, "scanner.tmp"), "residue", TestContext.Current.CancellationToken);
            }

            // Without its progress in memory (as after a restart) the remaining folder is not listed as a paused download.
            Assert.True(await Downloads.DeleteAsync(modelId, "admin", null));
            Assert.Null(Downloads.Get(modelId));
            Assert.Equal(OperatingSystem.IsWindows(), Directory.Exists(staging));
        }
        finally
        {
            await held.DisposeAsync();
        }
        Assert.True(await StagingRemovedAsync(modelId), "left-over staging folder removed by a later listing");
        Assert.Null(Downloads.Get(modelId));
    }

    [Fact]
    public async Task External_weights_are_downloaded_next_to_the_model_and_loaded()
    {
        var started = await Downloads.StartAsync(Request with { File = "onnx/model_ext.onnx" }, "admin", null, CancellationToken.None);
        var done = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
        Assert.True(done.State == HfEmbeddingDownloadStates.Completed, done.Error);
        var manifest = HfEmbeddingModels.FindManifest(started.ModelId)!;
        Assert.Equal(["model.onnx", "model_ext.onnx_data", "tokenizer.json"], manifest.Files.Select(f => f.LocalName).Order(StringComparer.Ordinal));
        Assert.True(manifest.SmokeTest!.Ok, manifest.SmokeTest.Error);
        await Downloads.DeleteAsync(started.ModelId, "admin", null);
    }

    [Fact]
    public async Task A_download_can_be_retried_as_soon_as_its_failure_is_announced()
    {
        var stillRunning = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Downloads.Changed += p => { if (p.State == HfEmbeddingDownloadStates.Failed) stillRunning.TrySetResult(Downloads.IsRunning(p.ModelId)); };
        factory.Hub.CorruptModel = true;
        try
        {
            await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            Assert.False(await stillRunning.Task.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            factory.Hub.CorruptModel = false;
        }
        var retry = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        var done = await factory.WaitAsync(retry.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
        Assert.Equal(HfEmbeddingDownloadStates.Completed, done.State);
    }

    [Fact]
    public async Task A_checksum_mismatch_discards_the_file_and_installs_nothing()
    {
        factory.Hub.CorruptModel = true;
        try
        {
            var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            var failed = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Failed, HfEmbeddingDownloadStates.Completed);
            Assert.Equal(HfEmbeddingDownloadStates.Failed, failed.State);
            Assert.Contains("Checksum mismatch", failed.Error, StringComparison.Ordinal);
            Assert.Null(ModelCatalog.Find(started.ModelId));
            Assert.Contains("model.hf-download-failed", await AuditAsync(started.ModelId));
        }
        finally
        {
            factory.Hub.CorruptModel = false;
        }
    }

    [Fact]
    public async Task A_model_that_fails_the_trial_inference_is_removed_again()
    {
        factory.Hub.DeclaredDimensions = 16;
        try
        {
            var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            var failed = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Failed, HfEmbeddingDownloadStates.Completed);
            Assert.Equal(HfEmbeddingDownloadStates.Failed, failed.State);
            Assert.Contains("trial inference failed", failed.Error, StringComparison.Ordinal);
            Assert.Contains("16", failed.Error, StringComparison.Ordinal);
            Assert.Null(ModelCatalog.Find(started.ModelId));
            Assert.False(Directory.Exists(Path.Combine(factory.Services.GetRequiredService<IDataPaths>().ModelsDirectory, started.ModelId)));
        }
        finally
        {
            factory.Hub.DeclaredDimensions = 8;
        }
    }

    [Theory]
    [InlineData("https://evil.example/blob/")]
    [InlineData("http://us.aws.cdn.hf.co/blob/")]
    [InlineData("https://huggingface.co.evil.example/blob/")]
    [InlineData("https://us.aws.cdn.hf.co:8443/blob/")]
    public async Task Redirects_outside_the_allow_list_are_refused(string target)
    {
        factory.Hub.CdnBase = target;
        try
        {
            // The check itself already follows the redirect for the ONNX range request: refused there.
            await Assert.ThrowsAnyAsync<Exception>(() => Downloads.StartAsync(Request, "admin", null, CancellationToken.None));
            Assert.DoesNotContain(factory.Hub.Requests, r => r.RequestUri!.Host.Contains("evil", StringComparison.Ordinal) || r.RequestUri!.Port == 8443
                                                            || r.RequestUri!.Scheme == "http");
        }
        finally
        {
            factory.Hub.CdnBase = "https://" + FakeEmbeddingHub.Cdn + "/xet-bridge-us/";
        }
    }

    [Fact]
    public async Task A_cancelled_download_keeps_its_data_and_resumes_with_a_range_request()
    {
        factory.Hub.StopAfter = 4000;
        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        await factory.Hub.StopReached.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await Task.Delay(300);
        Assert.True(await Downloads.CancelAsync(started.ModelId, discard: false, "admin", null));
        var paused = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Paused);
        Assert.True(paused.Resumable);
        Assert.True(paused.BytesReceived >= 4000);
        Assert.Null(ModelCatalog.Find(started.ModelId));
        Assert.Contains("model.hf-download-cancelled", await AuditAsync(started.ModelId));

        factory.Hub.ResetStop();
        var before = factory.Hub.Requests.Count;
        var resumed = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        var done = await factory.WaitAsync(resumed.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
        Assert.True(done.State == HfEmbeddingDownloadStates.Completed, done.Error);
        Assert.True(done.Resumed);
        var range = factory.Hub.Requests.Skip(before).Last(r => r.RequestUri!.Host == FakeEmbeddingHub.Cdn && r.Headers.Range?.Ranges.Single().To is null)
            .Headers.Range!.Ranges.Single();
        Assert.Equal(4000, range.From);
        await Downloads.DeleteAsync(resumed.ModelId, "admin", null);
    }

    [Fact]
    public async Task Discarding_removes_the_partial_download()
    {
        factory.Hub.StopAfter = 3000;
        var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
        await factory.Hub.StopReached.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.True(await Downloads.CancelAsync(started.ModelId, discard: true, "admin", null));
        factory.Hub.ResetStop();
        Assert.False(Directory.Exists(Path.Combine(factory.Services.GetRequiredService<IDataPaths>().ModelsDirectory, HfEmbeddingDownloadService.StagingFolder, started.ModelId)));
        Assert.Contains("model.hf-download-discarded", await AuditAsync(started.ModelId));
    }

    [Fact]
    public async Task A_license_that_is_not_permissive_must_be_accepted_and_the_acceptance_is_audited()
    {
        factory.Hub.License = "cc-by-nc-4.0";
        try
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Downloads.StartAsync(Request, "admin", null, CancellationToken.None));
            Assert.Contains("license", refused.Message, StringComparison.OrdinalIgnoreCase);
            var started = await Downloads.StartAsync(Request with { LicenseAccepted = true }, "admin", null, CancellationToken.None);
            var done = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
            Assert.True(done.State == HfEmbeddingDownloadStates.Completed, done.Error);
            Assert.Contains("model.hf-license-accepted", await AuditAsync(started.ModelId));
            var manifest = HfEmbeddingModels.FindManifest(started.ModelId)!;
            Assert.Equal("admin", manifest.LicenseAcceptedBy);
            Assert.True(ModelCatalog.Find(started.ModelId)!.RequiresLicenseAcceptance);
            await Downloads.DeleteAsync(started.ModelId, "admin", null);
        }
        finally
        {
            factory.Hub.License = "mit";
        }
    }

    [Fact]
    public async Task Gated_repositories_need_the_access_token_that_only_goes_to_huggingface()
    {
        factory.Hub.Gated = true;
        try
        {
            var gated = await Assert.ThrowsAsync<InvalidOperationException>(() => Downloads.StartAsync(Request, "admin", null, CancellationToken.None));
            Assert.Contains("gated", gated.Message, StringComparison.Ordinal);
            var secrets = factory.Services.GetRequiredService<ContextIndex.Modules.Chat.IChatSecretStore>();
            await secrets.SetAsync(ContextIndex.Modules.Chat.ChatSecrets.HuggingFaceToken, "hf_testtoken1234567890abcdef", "admin", null);
            var started = await Downloads.StartAsync(Request, "admin", null, CancellationToken.None);
            var done = await factory.WaitAsync(started.ModelId, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
            Assert.True(done.State == HfEmbeddingDownloadStates.Completed, done.Error);
            Assert.All(factory.Hub.Requests.Where(r => r.RequestUri!.Host != "huggingface.co"), r => Assert.Null(r.Headers.Authorization));
            await secrets.SetAsync(ContextIndex.Modules.Chat.ChatSecrets.HuggingFaceToken, null, "admin", null);
            await Downloads.DeleteAsync(started.ModelId, "admin", null);
        }
        finally
        {
            factory.Hub.Gated = false;
        }
    }

    [Fact]
    public void The_built_in_catalog_download_refuses_models_from_hugging_face()
    {
        var downloads = factory.Services.GetRequiredService<ModelDownloadService>();
        Assert.Throws<ArgumentException>(() => downloads.StartDownload("hf-anything-12345678"));
    }

    [Fact]
    public async Task The_http_api_searches_checks_downloads_and_deletes_as_an_administrator()
    {
        using var client = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var search = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/models/huggingface/search?q=minilm-l6&permissiveOnly=true");
        Assert.True(search.GetProperty("hits").GetArrayLength() > 0);
        var check = await client.GetFromJsonAsync<JsonElement>($"/api/v1/admin/models/huggingface/repository?repository={FakeEmbeddingHub.Repository}&file=onnx/model_logits.onnx");
        Assert.False(check.GetProperty("check").GetProperty("compatible").GetBoolean());

        var refused = await client.PostAsJsonAsync("/api/v1/admin/models/huggingface/downloads", Request with { File = "onnx/model_logits.onnx" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var accepted = await client.PostAsJsonAsync("/api/v1/admin/models/huggingface/downloads", Request);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var id = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("modelId").GetString()!;
        await factory.WaitAsync(id, HfEmbeddingDownloadStates.Completed, HfEmbeddingDownloadStates.Failed);
        var installed = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/models/huggingface/installed");
        Assert.Contains(installed.EnumerateArray(), m => m.GetProperty("id").GetString() == id);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/admin/models/huggingface/installed/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/v1/admin/models/huggingface/installed/{id}")).StatusCode);
        Assert.Contains("model.hf-deleted", await AuditAsync(id));

        // Not for other users.
        await factory.CreateUserAsync("reader", "Reader");
        using var reader = await factory.LoginAsync("reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/models/huggingface/search?q=x")).StatusCode);
    }
}
