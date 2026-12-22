// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Events;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>What to download: one ONNX file of a Hugging Face repository (with its external weights and the tokenizer).</summary>
public sealed record HfEmbeddingDownloadRequest
{
    /// <summary>"org/name" or https://huggingface.co/org/name.</summary>
    public string Repository { get; init; } = "";
    /// <summary>Branch, tag or commit (default main); resolved to the commit and pinned.</summary>
    public string? Revision { get; init; }
    /// <summary>Path of the ONNX file in the repository (<c>onnx/model_quantized.onnx</c>).</summary>
    public string File { get; init; } = "";
    /// <summary>The administrator read and accepted the license (required unless it is a standard permissive license).</summary>
    public bool LicenseAccepted { get; init; }
}

public static class HfEmbeddingDownloadStates
{
    public const string Downloading = "downloading";
    public const string Verifying = "verifying";
    /// <summary>The files are installed; the trial inference runs.</summary>
    public const string Testing = "testing";
    public const string Completed = "completed";
    public const string Failed = "failed";
    /// <summary>Cancelled by the administrator; verified files and the partial file are kept and the download can be resumed.</summary>
    public const string Paused = "paused";
}

/// <summary>Progress of one embedding model download.</summary>
public sealed record HfEmbeddingDownloadProgress
{
    public required string ModelId { get; init; }
    public required string DisplayName { get; init; }
    public required string State { get; init; }
    public string Repository { get; init; } = "";
    public string Revision { get; init; } = "";
    public string File { get; init; } = "";
    public long BytesReceived { get; init; }
    public long TotalBytes { get; init; }
    public string? Error { get; init; }
    public bool Resumable { get; init; }
    /// <summary>The previous attempt's partial data was continued with an HTTP range request.</summary>
    public bool Resumed { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Clamp((double)BytesReceived / TotalBytes, 0, 1);
}

/// <summary>A file of a resolved download.</summary>
public sealed record HfDownloadFile(string RemotePath, string LocalName, long SizeBytes, string? Sha256, string? GitSha1);

/// <summary>A download resolved to pinned metadata (persisted next to the partial files so it can be resumed after a restart).</summary>
public sealed record ResolvedHfEmbeddingDownload
{
    public required string ModelId { get; init; }
    public required string DisplayName { get; init; }
    public required string Repository { get; init; }
    public required string Revision { get; init; }
    public required string OnnxPath { get; init; }
    public required string Precision { get; init; }
    public required IReadOnlyList<HfDownloadFile> Files { get; init; }
    public string License { get; init; } = "unknown";
    public string LicenseUrl { get; init; } = "";
    public bool Permissive { get; init; }
    public EmbeddingPooling Pooling { get; init; }
    public int Dimensions { get; init; }
    public int MaxTokens { get; init; } = 512;
    public string QueryPrefix { get; init; } = "";
    public string PassagePrefix { get; init; } = "";
    public string? TokenizerType { get; init; }
    public string Languages { get; init; } = "";
    public bool PreferGpu { get; init; }
    public string? LicenseAcceptedBy { get; init; }
    public DateTimeOffset? LicenseAcceptedAt { get; init; }
    public long TotalBytes => Files.Sum(f => f.SizeBytes);
}

/// <summary>
/// Downloads embedding models from Hugging Face (administrators only, audited) after the compatibility check, and installs them so that they
/// behave like catalog models. Security properties, as for catalog and chat model downloads:
/// <list type="bullet">
/// <item>Only files of the checked ONNX export: the model, its external weights and <c>tokenizer.json</c>, pinned to the resolved commit;
/// nothing from a repository is ever executed. Names are validated; files land in the model's own folder of the models directory.</item>
/// <item>Every file is verified before it is used: SHA-256 from the Hugging Face LFS metadata, or the git blob SHA-1 for small files outside
/// LFS (the commit pins it); the announced and streamed sizes are checked; the model is installed atomically.</item>
/// <item>HTTPS to the allowed download hosts (default Hugging Face and its CDN) on public addresses only, redirects checked hop by hop, the
/// access token only to huggingface.co; with a configured mirror (<c>ContextIndex:Models:DownloadBaseUrl</c>) the files come from the mirror
/// and every hop must stay on it, as for catalog models.</item>
/// <item>A license that is not a standard permissive one must be accepted (audited). Cancelling keeps verified files and the partial file;
/// starting again resumes with an HTTP range request. After the installation a trial inference (one short text) must succeed, else the
/// model is removed again.</item>
/// </list>
/// </summary>
public sealed class HfEmbeddingDownloadService(
    IHttpClientFactory httpClientFactory,
    HfEmbeddingClient client,
    HuggingFaceClient huggingFace,
    IDataPaths paths,
    ContextIndexOptions options,
    IEmbeddingService embeddings,
    IServiceScopeFactory scopes,
    ILogger<HfEmbeddingDownloadService> logger,
    FeatureUsageCounters? featureUsage = null,
    IDomainEventPublisher? events = null,
    IAiModelNotifications? notifications = null)
{
    public const string StagingFolder = ".hf-downloads";
    /// <summary>The resolved download in its staging folder: the folder is a paused (resumable) download while it is there.</summary>
    private const string MarkerFile = "download.json";
    /// <summary>Feature usage keys (allow-listed in feature-usage-keys.json): searches and repository checks, no names.</summary>
    public const string SearchFeature = "huggingface.embedding-search";
    private const int MaxRedirects = 5;
    private const int MaxConcurrentDownloads = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private readonly ConcurrentDictionary<string, HfEmbeddingDownloadProgress> progress = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> running = new(StringComparer.Ordinal);
    /// <summary>Orders the start of a download (its staging folder and marker) against the removal of a stale staging folder.</summary>
    private readonly Lock stagingLock = new();

    public event Action<HfEmbeddingDownloadProgress>? Changed;

    private string StagingRoot => Path.Combine(paths.ModelsDirectory, StagingFolder);

    /// <summary>The installed models (manifests), by name.</summary>
    public IReadOnlyList<HfEmbeddingManifest> Installed() => HfEmbeddingModels.Manifests;

    /// <summary>Searches the Hub (counted as a feature use, without the query).</summary>
    public Task<HfEmbeddingSearchResult> SearchAsync(HfEmbeddingSearchRequest request, CancellationToken cancellationToken)
    {
        featureUsage?.Count(FeatureUsageKeys.Feature, SearchFeature);
        return client.SearchAsync(request, cancellationToken);
    }

    /// <summary>The repository's details and, for <paramref name="file"/> (default: the recommended export), the compatibility check.</summary>
    public async Task<(HfEmbeddingRepository Repository, HfCompatibility? Check)> CheckAsync(string repository, string? revision, string? file, CancellationToken cancellationToken)
    {
        var details = await client.GetRepositoryAsync(repository, revision, cancellationToken);
        // A gated repository without access lists no files: nothing to check (the details say why).
        if (!details.HasAccess) return (details, null);
        var variant = file is { Length: > 0 }
            ? details.Variants.FirstOrDefault(v => string.Equals(v.Path, file, StringComparison.Ordinal))
              ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadFileNotFound, file))
            : Recommend(details.Variants, Machine());
        if (variant is null) return (details, null);
        var onnx = variant.Problem is null ? await client.InspectOnnxAsync(details, variant, cancellationToken) : null;
        return (details, HfEmbeddingCompatibility.Evaluate(details, variant, onnx, Machine(), OnnxEmbeddingProvider.DefaultParallelism));
    }

    public HfMachine Machine() => HfMachine.Current(paths.ModelsDirectory, options.Chat.MaxDownloadBytes);

    /// <summary>
    /// The export to suggest on this machine: int8 for the CPU (the generic one, else one quantized for an instruction set this CPU has:
    /// AVX-512 VNNI, AVX-512, AVX2, ARM64), then fp32, then 4-bit, int8 for an instruction set this CPU lacks, fp16; files that cannot be used
    /// come last.
    /// </summary>
    public static HfOnnxVariant? Recommend(IEnumerable<HfOnnxVariant> variants, HfMachine machine)
    {
        bool Has(string isa) => isa switch
        {
            "avx512_vnni" => machine.Avx512 && machine.Vnni,
            "avx512" => machine.Avx512,
            "avx2" => machine.Avx2,
            "arm64" => machine.Architecture == System.Runtime.InteropServices.Architecture.Arm64,
            _ => false,
        };
        int Rank(HfOnnxVariant v) => (v.Precision, v.Optimization) switch
        {
            ("int8" or "uint8", null) => 0,
            ("int8" or "uint8", "avx512_vnni" or "arm64") when Has(v.Optimization!) => 1,
            ("int8" or "uint8", "avx512") when Has("avx512") => 2,
            ("int8" or "uint8", "avx2") when Has("avx2") => 3,
            ("fp32", null) => 4,
            ("fp32", _) => 5,
            ("q4" or "bnb4", _) => 6,
            ("int8" or "uint8", _) => 7,
            ("fp16", null) => 8,
            _ => 9,
        };
        return variants.Where(v => v.Problem is null).OrderBy(Rank).ThenBy(v => v.TotalBytes).FirstOrDefault()
               ?? variants.FirstOrDefault();
    }

    /// <summary>Downloads in this process plus paused partial downloads found on disk.</summary>
    public IReadOnlyList<HfEmbeddingDownloadProgress> List()
    {
        var result = new Dictionary<string, HfEmbeddingDownloadProgress>(progress, StringComparer.Ordinal);
        try
        {
            if (Directory.Exists(StagingRoot))
                foreach (var directory in Directory.EnumerateDirectories(StagingRoot))
                {
                    var id = Path.GetFileName(directory);
                    if (RemoveIfLeftOver(id, directory) || result.ContainsKey(id) || ReadResolved(directory) is not { } resolved) continue;
                    result[id] = new HfEmbeddingDownloadProgress
                    {
                        ModelId = id, DisplayName = resolved.DisplayName, State = HfEmbeddingDownloadStates.Paused, Repository = resolved.Repository,
                        Revision = resolved.Revision, File = resolved.OnnxPath, BytesReceived = StagedBytes(directory, resolved), TotalBytes = resolved.TotalBytes,
                        Resumable = true, StartedAt = Directory.GetCreationTimeUtc(directory), UpdatedAt = Directory.GetLastWriteTimeUtc(directory),
                    };
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "Paused embedding model downloads could not be listed");
        }
        return result.Values.OrderByDescending(p => p.UpdatedAt).ToList();
    }

    public HfEmbeddingDownloadProgress? Get(string modelId) => List().FirstOrDefault(p => p.ModelId == modelId);

    /// <summary>Resolves a request to pinned metadata after the compatibility check (refused when the file cannot run here).</summary>
    public async Task<(ResolvedHfEmbeddingDownload Resolved, HfCompatibility Check)> ResolveAsync(HfEmbeddingDownloadRequest request, CancellationToken cancellationToken)
    {
        var path = (request.File ?? "").Trim().TrimStart('/');
        if (!HfEmbeddingNames.IsModelFile(path)) throw new ArgumentException(ServiceMessages.HfEmbeddingNotOnnxFile);
        var (repository, check) = await CheckAsync(request.Repository, request.Revision, path, cancellationToken);
        if (!repository.HasAccess) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadGated, repository.Id));
        if (check is null || !check.Compatible)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.HfEmbeddingIncompatible, $"{repository.Id}/{path}",
                string.Join(" ", check?.BlockingReasons ?? [])));
        var variant = repository.Variants.First(v => v.Path == path);
        var folder = path.Contains('/') ? path[..(path.LastIndexOf('/') + 1)] : "";
        var files = new List<HfDownloadFile> { new(variant.Path, ModelCatalog.ModelFileName, variant.SizeBytes, variant.Sha256, variant.GitSha1) };
        files.AddRange(variant.ExternalData.Select(f => new HfDownloadFile(f.Path, f.Path[folder.Length..], f.SizeBytes, f.Sha256, f.GitSha1)));
        var tokenizer = repository.Tokenizer!;
        files.Add(new HfDownloadFile(tokenizer.Path, ModelCatalog.TokenizerFileName, tokenizer.SizeBytes, tokenizer.Sha256, tokenizer.GitSha1));
        if (files.Select(f => f.LocalName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count || files.Any(f => !HfEmbeddingManifest.IsPlainFileName(f.LocalName)))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadInvalidName, path));
        var id = HfEmbeddingModels.ModelId(repository.Id, path, repository.Commit, variant.Precision);
        var name = repository.Id[(repository.Id.IndexOf('/') + 1)..];
        var display = $"{name} ({variant.Precision}{(variant.Optimization is { } o ? " " + o : "")}{(check.Dimensions is { } d ? $", {d} dimensions" : "")})";
        var languages = repository.Multilingual ? "multilingual" : string.Join(", ", repository.Languages.Take(8));
        return (new ResolvedHfEmbeddingDownload
        {
            ModelId = id, DisplayName = display.Length > 100 ? display[..100] : display, Repository = repository.Id, Revision = repository.Commit, OnnxPath = path,
            Precision = variant.Precision, Files = files, License = repository.License ?? "unknown", LicenseUrl = $"https://huggingface.co/{repository.Id}",
            Permissive = repository.Permissive, Pooling = check.Pooling, Dimensions = check.Dimensions ?? 0, MaxTokens = check.MaxTokens,
            QueryPrefix = Prefix(repository.QueryPrefix), PassagePrefix = Prefix(repository.PassagePrefix), TokenizerType = repository.TokenizerType,
            Languages = languages, PreferGpu = check.Device == "gpu",
        }, check);
    }

    /// <summary>Profiles store prefixes of at most 256 characters (prompts of the Hub are read up to 200).</summary>
    private static string Prefix(string? value) => value is { Length: > 0 and <= 256 } ? value : "";

    /// <summary>Starts (or resumes) a download in the background. A license that is not standard permissive must be accepted (audited).</summary>
    public async Task<HfEmbeddingDownloadProgress> StartAsync(HfEmbeddingDownloadRequest request, string actor, string? actorId, CancellationToken cancellationToken)
    {
        var (resolved, _) = await ResolveAsync(request, cancellationToken);
        if (!resolved.Permissive && !request.LicenseAccepted)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelLicenseNotAccepted, resolved.DisplayName, resolved.License));
        if (!resolved.Permissive) resolved = resolved with { LicenseAcceptedBy = actor, LicenseAcceptedAt = DateTimeOffset.UtcNow };
        if (running.Count >= MaxConcurrentDownloads && !running.ContainsKey(resolved.ModelId))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRunning, string.Join(", ", running.Keys)));
        var cts = new CancellationTokenSource();
        if (!running.TryAdd(resolved.ModelId, cts))
        {
            cts.Dispose();
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRunning, resolved.DisplayName));
        }
        if (!resolved.Permissive)
            await AuditAsync(actor, actorId, "model.hf-license-accepted", resolved.ModelId, $"{resolved.Repository}: {resolved.License} ({resolved.LicenseUrl})", true);
        await AuditAsync(actor, actorId, "model.hf-download-started", resolved.ModelId,
            $"{resolved.Repository}@{resolved.Revision[..12]}/{resolved.OnnxPath} ({resolved.TotalBytes} bytes, {resolved.Files.Count} files)", true);
        Set(Initial(resolved));
        _ = Task.Run(() => RunAsync(resolved, actor, actorId, cts), CancellationToken.None);
        return progress[resolved.ModelId];
    }

    private static HfEmbeddingDownloadProgress Initial(ResolvedHfEmbeddingDownload resolved) => new()
    {
        ModelId = resolved.ModelId, DisplayName = resolved.DisplayName, State = HfEmbeddingDownloadStates.Downloading, Repository = resolved.Repository,
        Revision = resolved.Revision, File = resolved.OnnxPath, TotalBytes = resolved.TotalBytes, StartedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    /// <summary>Cancels a running download (keeping its data for a resume) or, with <paramref name="discard"/>, removes the partial data.</summary>
    public async Task<bool> CancelAsync(string modelId, bool discard, string actor, string? actorId)
    {
        if (!HfEmbeddingModels.IsValidId(modelId)) return false;
        var found = false;
        if (running.TryGetValue(modelId, out var cts))
        {
            found = true;
            await cts.CancelAsync();
            for (var i = 0; i < 100 && running.ContainsKey(modelId); i++) await Task.Delay(50);
        }
        var staging = StagingDirectory(modelId);
        if (discard && Directory.Exists(staging))
        {
            found = true;
            TryDeleteDirectory(staging);
            progress.TryRemove(modelId, out _);
        }
        if (found) await AuditAsync(actor, actorId, discard ? "model.hf-download-discarded" : "model.hf-download-cancelled", modelId, null, true);
        return found;
    }

    internal bool IsRunning(string modelId) => running.ContainsKey(modelId);

    /// <summary>Runs one download to completion (also used directly by tests).</summary>
    internal async Task RunAsync(ResolvedHfEmbeddingDownload resolved, string actor, string? actorId, CancellationTokenSource cts)
    {
        var staging = StagingDirectory(resolved.ModelId);
        if (!progress.TryGetValue(resolved.ModelId, out var initial) || initial.State != HfEmbeddingDownloadStates.Downloading) Set(Initial(resolved));
        try
        {
            lock (stagingLock)
            {
                Directory.CreateDirectory(staging);
                var previous = ReadResolved(staging);
                if (previous is not null && (previous.Revision != resolved.Revision || previous.OnnxPath != resolved.OnnxPath))
                    foreach (var file in Directory.EnumerateFiles(staging)) File.Delete(file);
                File.WriteAllText(Path.Combine(staging, MarkerFile), JsonSerializer.Serialize(resolved, Json));
            }
            EnsureFreeSpace(paths.ModelsDirectory, resolved.TotalBytes - StagedBytes(staging, resolved));
            long done = 0;
            var resumedAny = false;
            foreach (var file in resolved.Files)
            {
                var final = Path.Combine(staging, file.LocalName);
                if (File.Exists(final) && new FileInfo(final).Length == file.SizeBytes)
                {
                    // Verified in an earlier attempt (renamed only after the check).
                    done += file.SizeBytes;
                    continue;
                }
                var (_, resumed) = await DownloadFileAsync(resolved, file, Path.Combine(staging, file.LocalName + ".partial"), done, cts.Token);
                resumedAny |= resumed;
                File.Move(Path.Combine(staging, file.LocalName + ".partial"), final, overwrite: true);
                done += file.SizeBytes;
            }
            Set(progress[resolved.ModelId] with { State = HfEmbeddingDownloadStates.Testing, BytesReceived = resolved.TotalBytes, Resumed = resumedAny, UpdatedAt = DateTimeOffset.UtcNow });
            var manifest = await InstallAsync(resolved, staging);
            var test = await SmokeTestAsync(manifest);
            if (!test.Ok)
            {
                // The files are verified but the model does not run here: removed again (disk space), the reason is reported.
                Uninstall(manifest.Id);
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.HfEmbeddingTrialFailed, test.Error ?? "unknown error"));
            }
            await AuditAsync(actor, actorId, "model.hf-installed", resolved.ModelId,
                $"{resolved.Repository}@{resolved.Revision}/{resolved.OnnxPath}: {resolved.TotalBytes} bytes, checksums verified, trial inference {test.Dimensions} dimensions ({test.Execution})", true);
            Set(progress[resolved.ModelId] with { State = HfEmbeddingDownloadStates.Completed, BytesReceived = resolved.TotalBytes, Resumable = false, UpdatedAt = DateTimeOffset.UtcNow }, cts);
            logger.LogInformation("Embedding model {Model} installed from Hugging Face ({Repository}@{Revision}/{File})", resolved.ModelId, resolved.Repository, resolved.Revision, resolved.OnnxPath);
            ContextIndex.Core.Diagnostics.ProductMetrics.ModelDownload("embedding", success: true);
            if (events is not null) await events.PublishAsync(new ModelInstalled(resolved.ModelId), CancellationToken.None);
            await NotifyAsync(n => n.EmbeddingDownloadFinishedAsync(resolved.DisplayName, resolved.TotalBytes, actorId, CancellationToken.None), resolved.ModelId);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Set(progress[resolved.ModelId] with
            {
                State = HfEmbeddingDownloadStates.Paused, BytesReceived = StagedBytes(staging, resolved), Resumable = true, UpdatedAt = DateTimeOffset.UtcNow,
            }, cts);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or TimeoutException
                                       or InvalidOperationException or TaskCanceledException or JsonException)
        {
            var bytes = Directory.Exists(staging) ? StagedBytes(staging, resolved) : 0;
            logger.LogWarning("Embedding model download {Model} failed: {Error}", resolved.ModelId, ex.Message);
            ContextIndex.Core.Diagnostics.ProductMetrics.ModelDownload("embedding", success: false);
            await AuditAsync(actor, actorId, "model.hf-download-failed", resolved.ModelId, ex.Message, false);
            Set(progress[resolved.ModelId] with { State = HfEmbeddingDownloadStates.Failed, Error = ex.Message, BytesReceived = bytes, Resumable = bytes > 0, UpdatedAt = DateTimeOffset.UtcNow }, cts);
            // Our own messages (HTTP status, checksum, size, trial inference) are safe to send; file system errors may name local paths.
            var reason = ex is HttpRequestException or InvalidDataException or TimeoutException or TaskCanceledException ? ex.Message
                : "The files could not be written or moved into place; see the server log.";
            await NotifyAsync(n => n.EmbeddingDownloadFailedAsync(resolved.DisplayName, reason, actorId, CancellationToken.None), resolved.ModelId);
        }
        finally
        {
            running.TryRemove(KeyValuePair.Create(resolved.ModelId, cts)); // only its own entry: a retry may already run
            cts.Dispose();
        }
    }

    /// <summary>Downloads one file (resuming a partial one) and verifies size and checksum. Returns its SHA-256.</summary>
    private async Task<(string Sha256, bool Resumed)> DownloadFileAsync(ResolvedHfEmbeddingDownload resolved, HfDownloadFile file, string partial, long before,
        CancellationToken cancellationToken)
    {
        var existing = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        if (existing > file.SizeBytes)
        {
            File.Delete(partial);
            existing = 0;
        }
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // Small files outside LFS are identified by their git blob SHA-1: SHA-1 of "blob <size>\0" followed by the content.
        using var sha1 = file.GitSha1 is not null ? IncrementalHash.CreateHash(HashAlgorithmName.SHA1) : null;
        sha1?.AppendData(Encoding.ASCII.GetBytes($"blob {file.SizeBytes}\0"));
        if (existing > 0)
        {
            await using var current = new FileStream(partial, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await current.ReadAsync(buffer, cancellationToken)) > 0)
            {
                sha256.AppendData(buffer, 0, read);
                sha1?.AppendData(buffer, 0, read);
            }
        }
        using var response = await SendAsync(resolved, file, existing, cancellationToken);
        var resumed = false;
        if (existing > 0 && response.StatusCode == HttpStatusCode.PartialContent)
        {
            var range = response.Content.Headers.ContentRange;
            if (range is null || range.From != existing || (range.Length is { } total && total != file.SizeBytes))
                throw new InvalidDataException("The server answered the range request with an unexpected range.");
            resumed = true;
        }
        else if (existing > 0)
        {
            // No range support (200): start over.
            sha256.GetHashAndReset();
            if (sha1 is not null)
            {
                sha1.GetHashAndReset();
                sha1.AppendData(Encoding.ASCII.GetBytes($"blob {file.SizeBytes}\0"));
            }
            existing = 0;
        }
        if (response.Content.Headers.ContentLength is { } length && length != file.SizeBytes - existing)
            throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadSizeMismatch, file.RemotePath, length + existing, file.SizeBytes));
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using (var target = new FileStream(partial, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
        {
            var buffer = new byte[1 << 16];
            var total = existing;
            var lastReport = DateTimeOffset.MinValue;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > file.SizeBytes)
                    throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadSizeMismatch, file.RemotePath, total, file.SizeBytes));
                sha256.AppendData(buffer, 0, read);
                sha1?.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                if (DateTimeOffset.UtcNow - lastReport > TimeSpan.FromMilliseconds(250))
                {
                    lastReport = DateTimeOffset.UtcNow;
                    Set(progress[resolved.ModelId] with { BytesReceived = before + total, Resumed = progress[resolved.ModelId].Resumed || resumed, UpdatedAt = lastReport });
                }
            }
            await target.FlushAsync(cancellationToken);
            if (total != file.SizeBytes)
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadSizeMismatch, file.RemotePath, total, file.SizeBytes));
        }
        Set(progress[resolved.ModelId] with { State = HfEmbeddingDownloadStates.Verifying, BytesReceived = before + file.SizeBytes, UpdatedAt = DateTimeOffset.UtcNow });
        var hash = Convert.ToHexStringLower(sha256.GetHashAndReset());
        var expected = file.Sha256;
        var actual = hash;
        if (expected is null && sha1 is not null)
        {
            expected = file.GitSha1;
            actual = Convert.ToHexStringLower(sha1.GetHashAndReset());
        }
        if (expected is null || !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(partial);
            throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadChecksumMismatch, file.RemotePath, expected ?? "?", actual));
        }
        Set(progress[resolved.ModelId] with { State = HfEmbeddingDownloadStates.Downloading, UpdatedAt = DateTimeOffset.UtcNow });
        return (hash, resumed);
    }

    /// <summary>GET with manual redirects: every hop HTTPS on an allowed host (a mirror: its own host); the token only to huggingface.co.</summary>
    private async Task<HttpResponseMessage> SendAsync(ResolvedHfEmbeddingDownload resolved, HfDownloadFile file, long offset, CancellationToken cancellationToken)
    {
        var mirror = string.IsNullOrWhiteSpace(options.Models.DownloadBaseUrl) ? null : new Uri(options.Models.DownloadBaseUrl.Trim().TrimEnd('/') + "/");
        var relative = $"{resolved.Repository}/resolve/{resolved.Revision}/{string.Join('/', file.RemotePath.Split('/').Select(Uri.EscapeDataString))}";
        var first = new Uri(mirror ?? HuggingFaceClient.BaseUri, relative);
        var http = httpClientFactory.CreateClient(mirror is not null ? "models" : HuggingFaceClient.HttpClientName);
        http.Timeout = Timeout.InfiniteTimeSpan;
        var current = first;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!IsAllowed(current, first, mirror is not null))
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadHostNotAllowed, current.Scheme + "://" + current.Host,
                    mirror is not null ? mirror.Host : string.Join(", ", options.Chat.EffectiveDownloadHosts)));
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd("ContextIndex-ModelDownload/1");
            if (offset > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, null);
            if (mirror is null) await huggingFace.AuthorizeAsync(request, cancellationToken);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            // Hugging Face announces the LFS object id of the file it redirects to: a cheap early integrity check.
            if (file.Sha256 is not null && response.Headers.TryGetValues("X-Linked-ETag", out var etags) && etags.FirstOrDefault()?.Trim('"', ' ') is { Length: 64 } linked
                && !string.Equals(linked, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                response.Dispose();
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadChecksumMismatch, file.RemotePath, file.Sha256, linked));
            }
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null) throw new InvalidDataException("A redirect without a target.");
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }
            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
            {
                response.Dispose();
                return await SendAsync(resolved, file, 0, cancellationToken);
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                response.Dispose();
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadGated, resolved.Repository));
            }
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                response.Dispose();
                throw new HttpRequestException(ServiceMessages.Format(ServiceMessages.ChatDownloadFailed, $"HTTP {code}"));
            }
            return response;
        }
        throw new InvalidDataException("Too many redirects.");
    }

    /// <summary>A mirror: its own host and port only (HTTP only for loopback). Else the first host, or HTTPS on the default port of an allowed host.</summary>
    internal bool IsAllowed(Uri uri, Uri first, bool mirror)
    {
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (mirror)
            return string.Equals(uri.Host, first.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == first.Port
                   && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));
        if (uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, first.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == first.Port) return true;
        return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && ChatModelDownloadService.HostAllowed(uri.IdnHost, options.Chat.EffectiveDownloadHosts);
    }

    /// <summary>Moves the verified files into the model's folder with its manifest (atomically) and registers the model.</summary>
    private Task<HfEmbeddingManifest> InstallAsync(ResolvedHfEmbeddingDownload resolved, string staging)
    {
        var target = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(resolved.ModelId));
        var install = target + ".install-" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(install);
        var manifestFiles = new List<HfEmbeddingManifestFile>();
        foreach (var file in resolved.Files)
        {
            var path = Path.Combine(install, file.LocalName);
            File.Move(Path.Combine(staging, file.LocalName), path);
            manifestFiles.Add(new HfEmbeddingManifestFile
            {
                RemotePath = file.RemotePath, LocalName = file.LocalName, SizeBytes = file.SizeBytes, GitSha1 = file.Sha256 is null ? file.GitSha1 : null,
                Sha256 = file.Sha256 ?? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))),
            });
        }
        var manifest = new HfEmbeddingManifest
        {
            Id = resolved.ModelId, DisplayName = resolved.DisplayName, Repository = resolved.Repository, Revision = resolved.Revision, OnnxPath = resolved.OnnxPath,
            Precision = resolved.Precision, Files = manifestFiles, TokenizerType = resolved.TokenizerType, Pooling = resolved.Pooling, Dimensions = resolved.Dimensions,
            MaxTokens = resolved.MaxTokens, QueryPrefix = resolved.QueryPrefix, PassagePrefix = resolved.PassagePrefix, License = resolved.License,
            LicenseUrl = resolved.LicenseUrl, LicensePermissive = resolved.Permissive, LicenseAcceptedBy = resolved.LicenseAcceptedBy,
            LicenseAcceptedAt = resolved.LicenseAcceptedAt, Languages = resolved.Languages, PreferGpu = resolved.PreferGpu, InstalledAt = DateTimeOffset.UtcNow,
        };
        manifest.Write(install);
        if (Directory.Exists(target))
        {
            // Re-installation of the same commit and file: the cached sessions release the old files first.
            embeddings.Invalidate();
            var old = target + ".old-" + Guid.NewGuid().ToString("N")[..8];
            Directory.Move(target, old);
            Directory.Move(install, target);
            TryDeleteDirectory(old);
        }
        else Directory.Move(install, target);
        RemoveStaging(staging);
        HfEmbeddingModels.Register(manifest);
        embeddings.Invalidate();
        return Task.FromResult(manifest);
    }

    /// <summary>One short text through tokenizer, model and pooling on the CPU; records the vector size (and fills it in when it was unknown).</summary>
    internal async Task<HfEmbeddingSmokeTest> SmokeTestAsync(HfEmbeddingManifest manifest)
    {
        HfEmbeddingSmokeTest result;
        var model = manifest.ToCatalogModel();
        var profile = ModelCatalog.CreateProfile(model, "hf-trial", manifest.DisplayName);
        profile.Dimensions = manifest.Dimensions;
        try
        {
            using var provider = new OnnxEmbeddingProvider(profile, paths.ModelsDirectory, 1, new EmbeddingOptions { Acceleration = EmbeddingAcceleration.Cpu }, logger);
            var vectors = await Task.Run(() => provider.EmbedAsync(["ContextIndex trial: the order was cancelled / Bestellung storniert."], EmbeddingPurpose.Query, CancellationToken.None));
            var dimensions = vectors.Count == 1 ? vectors[0].Length : 0;
            result = dimensions > 0 && vectors[0].All(float.IsFinite)
                ? new HfEmbeddingSmokeTest(true, dimensions, null, provider.ExecutionStatus, DateTimeOffset.UtcNow)
                : new HfEmbeddingSmokeTest(false, dimensions, "the model returned no usable vector", provider.ExecutionStatus, DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException
                                       or JsonException or ArgumentException or IndexOutOfRangeException or KeyNotFoundException)
        {
            result = new HfEmbeddingSmokeTest(false, 0, (ex.InnerException ?? ex).Message, null, DateTimeOffset.UtcNow);
        }
        var directory = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(manifest.Id));
        var updated = manifest with { SmokeTest = result, Dimensions = manifest.Dimensions == 0 && result.Ok ? result.Dimensions : manifest.Dimensions };
        if (result.Ok && updated.Dimensions != manifest.Dimensions)
        {
            var name = updated.DisplayName.Contains("dimensions", StringComparison.Ordinal) ? updated.DisplayName : updated.DisplayName.TrimEnd(')') + $", {updated.Dimensions} dimensions)";
            updated = updated with { DisplayName = name.Length > 100 ? name[..100] : name };
        }
        if (Directory.Exists(directory))
        {
            updated.Write(directory);
            HfEmbeddingModels.Register(updated);
        }
        embeddings.Invalidate();
        return result;
    }

    /// <summary>Removes an installed model (its cached sessions first). False when it is not installed. Audited.</summary>
    public async Task<bool> DeleteAsync(string modelId, string actor, string? actorId)
    {
        if (!HfEmbeddingModels.IsValidId(modelId)) return false;
        // A download that just finished leaves the running set right after its final state: wait for it briefly.
        for (var i = 0; i < 80 && running.ContainsKey(modelId) && progress.GetValueOrDefault(modelId)?.State is HfEmbeddingDownloadStates.Completed
                 or HfEmbeddingDownloadStates.Failed or HfEmbeddingDownloadStates.Paused; i++)
            await Task.Delay(25);
        if (running.ContainsKey(modelId)) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRunning, modelId));
        var manifest = HfEmbeddingModels.FindManifest(modelId);
        var removed = Uninstall(modelId);
        if (removed)
            await AuditAsync(actor, actorId, "model.hf-deleted", modelId, manifest is null ? null : $"{manifest.Repository}@{manifest.Revision[..12]}/{manifest.OnnxPath}", true);
        progress.TryRemove(modelId, out _);
        return removed;
    }

    private bool Uninstall(string modelId)
    {
        var directory = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(modelId));
        embeddings.Invalidate();
        HfEmbeddingModels.Remove(modelId);
        if (!Directory.Exists(directory)) return false;
        TryDeleteDirectory(directory);
        if (Directory.Exists(directory)) throw new IOException($"The folder of '{modelId}' could not be removed completely; it is probably still in use.");
        logger.LogInformation("Embedding model {Model} removed", LogText.OneLine(modelId));
        return true;
    }

    private string StagingDirectory(string modelId) => Path.Combine(StagingRoot, ModelCatalog.SafeDirectoryName(modelId));

    private static long StagedBytes(string staging, ResolvedHfEmbeddingDownload resolved)
    {
        long bytes = 0;
        foreach (var file in resolved.Files)
        {
            var final = new FileInfo(Path.Combine(staging, file.LocalName));
            var partial = new FileInfo(Path.Combine(staging, file.LocalName + ".partial"));
            bytes += final.Exists ? final.Length : partial.Exists ? partial.Length : 0;
        }
        return bytes;
    }

    private static ResolvedHfEmbeddingDownload? ReadResolved(string staging)
    {
        var file = Path.Combine(staging, MarkerFile);
        if (!File.Exists(file)) return null;
        try
        {
            var resolved = JsonSerializer.Deserialize<ResolvedHfEmbeddingDownload>(File.ReadAllText(file), Json);
            return resolved is not null && HfEmbeddingModels.IsValidId(resolved.ModelId) && resolved.Files.All(f => HfEmbeddingManifest.IsPlainFileName(f.LocalName))
                ? resolved
                : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static void EnsureFreeSpace(string directory, long bytes)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!);
            var needed = bytes + 512L * 1024 * 1024;
            if (drive.IsReady && drive.AvailableFreeSpace < needed)
                throw new IOException(ServiceMessages.Format(ServiceMessages.ChatDownloadDiskSpace, needed / (1024 * 1024), drive.AvailableFreeSpace / (1024 * 1024)));
        }
        catch (ArgumentException)
        {
            // Unknown drive: a full disk is reported by the write.
        }
    }

    private void TryDeleteDirectory(string directory)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 9) logger.LogWarning(ex, "Could not delete {Directory}", directory);
                else Thread.Sleep(100 * (attempt + 1));
            }
        }
    }

    /// <summary>
    /// Removes the staging folder of an installed download: its marker first, so that a folder another process still holds open (a virus
    /// scanner reading a file that was just written, for longer than the retries wait) is never taken for a paused download; what is left
    /// is removed by the next <see cref="List"/>.
    /// </summary>
    private void RemoveStaging(string staging)
    {
        try
        {
            File.Delete(Path.Combine(staging, MarkerFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder is removed below, or by the next listing.
        }
        TryDeleteDirectory(staging);
    }

    /// <summary>
    /// Removes a staging folder without a marker that no download uses: what remained of an installed download whose folder could not be
    /// removed at once. True when it was such a folder (removed or not).
    /// </summary>
    private bool RemoveIfLeftOver(string id, string directory)
    {
        lock (stagingLock)
        {
            if (running.ContainsKey(id) || File.Exists(Path.Combine(directory, MarkerFile))) return false;
            try
            {
                Directory.Delete(directory, recursive: true);
                logger.LogInformation("Removed the left-over staging folder of {Model}", id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug(ex, "The left-over staging folder {Directory} is still in use", directory);
            }
            return true;
        }
    }

    /// <summary>With <paramref name="ended"/>, the run leaves the running set before anyone hears its final state: a retry is accepted at once.</summary>
    private void Set(HfEmbeddingDownloadProgress value, CancellationTokenSource? ended = null)
    {
        progress[value.ModelId] = value;
        if (ended is not null) running.TryRemove(KeyValuePair.Create(value.ModelId, ended));
        Changed?.Invoke(value);
    }

    private async Task AuditAsync(string actor, string? actorId, string action, string target, string? details, bool success)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = action, Target = target, Details = details is { Length: > 1900 } ? details[..1900] : details, Success = success,
                }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }

    private async Task NotifyAsync(Func<IAiModelNotifications, Task> send, string modelId)
    {
        if (notifications is null) return;
        try { await send(notifications); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The download notification for {Model} failed", modelId);
        }
    }
}
