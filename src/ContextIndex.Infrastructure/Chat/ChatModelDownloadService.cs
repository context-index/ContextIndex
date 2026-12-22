// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>What to download: a catalog model, a file of a Hugging Face repository, or a direct Hugging Face file link.</summary>
public sealed record ChatModelDownloadRequest
{
    public string? CatalogId { get; init; }
    /// <summary>"org/name" or https://huggingface.co/org/name (with <see cref="FileName"/>).</summary>
    public string? Repository { get; init; }
    /// <summary>Path of the GGUF file in the repository.</summary>
    public string? FileName { get; init; }
    /// <summary>Branch, tag or commit (default main); resolved to the commit and pinned.</summary>
    public string? Revision { get; init; }
    /// <summary>https://huggingface.co/{org}/{repo}/resolve/{revision}/{file}.gguf</summary>
    public string? Url { get; init; }
    /// <summary>The administrator reviewed and accepted the model's license (required).</summary>
    public bool LicenseAccepted { get; init; }
}

public static class ChatDownloadStates
{
    public const string Downloading = "downloading";
    public const string Verifying = "verifying";
    public const string Completed = "completed";
    public const string Failed = "failed";
    /// <summary>Cancelled by the administrator; the partial file is kept and the download can be resumed.</summary>
    public const string Paused = "paused";
}

/// <summary>Progress of one model download.</summary>
public sealed record ChatDownloadProgress
{
    public required string ModelId { get; init; }
    public required string DisplayName { get; init; }
    public required string State { get; init; }
    public long BytesReceived { get; init; }
    public long TotalBytes { get; init; }
    public string? Error { get; init; }
    public string? Repository { get; init; }
    public string? FileName { get; init; }
    public string? Revision { get; init; }
    public string? Sha256 { get; init; }
    public bool Resumable { get; init; }
    /// <summary>The previous attempt's partial file was continued with an HTTP range request.</summary>
    public bool Resumed { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Clamp((double)BytesReceived / TotalBytes, 0, 1);
}

/// <summary>A download resolved to pinned metadata (persisted next to the partial file so it can be resumed after a restart).</summary>
public sealed record ResolvedChatDownload
{
    public required string ModelId { get; init; }
    public required string DisplayName { get; init; }
    public required string Source { get; init; }
    public string? CatalogId { get; init; }
    /// <summary>"org/name".</summary>
    public required string Repository { get; init; }
    public required string Revision { get; init; }
    public required string RemotePath { get; init; }
    public required string FileName { get; init; }
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
    public string? Quantization { get; init; }
    public bool UseMirror { get; init; }
    public string? LicenseAcceptedBy { get; init; }
    public DateTimeOffset? LicenseAcceptedAt { get; init; }
    /// <summary>The image projector downloaded with the model (catalog models that read images).</summary>
    public ChatCatalogProjector? Projector { get; init; }
    public long TotalBytes => SizeBytes + (Projector?.SizeBytes ?? 0);
}

/// <summary>
/// Downloads GGUF chat models (administrators only, audited). Security properties:
/// <list type="bullet">
/// <item>Sources: catalog entries (pinned revision and SHA-256), files of Hugging Face repositories and direct Hugging Face file links; the
/// revision is resolved to a commit and the SHA-256 taken from the Hugging Face LFS metadata (files without one are refused). Only single
/// <c>.gguf</c> files; nothing from a repository is ever executed.</item>
/// <item>HTTPS only; redirects followed manually (at most 5) and every hop must be on <see cref="ChatOptions.AllowedDownloadHosts"/>; connections to
/// non-public addresses are refused after DNS resolution; the access token goes to huggingface.co only. A configured mirror serves catalog
/// models only.</item>
/// <item>Names are validated (no path traversal); the license must be accepted; size limits, free disk space, the announced size and the
/// streamed size are checked; the SHA-256 (and the GGUF header) is verified before the file is moved into place atomically.</item>
/// <item>Cancelling keeps the partial file; a later start resumes it with an HTTP range request when the server supports it (else restarts).</item>
/// </list>
/// </summary>
public sealed class ChatModelDownloadService(
    IHttpClientFactory httpClientFactory,
    HuggingFaceClient huggingFace,
    ChatModelStore store,
    ContextIndexOptions options,
    ChatModelRuntime runtime,
    IServiceScopeFactory scopes,
    ILogger<ChatModelDownloadService> logger,
    IAiModelNotifications? notifications = null)
{
    public const string MirrorHttpClientName = "chat-mirror";
    private const int MaxRedirects = 5;
    private const int MaxConcurrentDownloads = 2;
    private const string StagingFolder = ".downloads";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<string, ChatDownloadProgress> progress = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> running = new(StringComparer.Ordinal);

    public event Action<ChatDownloadProgress>? Changed;

    private ChatOptions Chat => options.Chat;
    private string StagingRoot => Path.Combine(store.ModelsDirectory, StagingFolder);

    /// <summary>Downloads in this process plus paused partial downloads found on disk.</summary>
    public IReadOnlyList<ChatDownloadProgress> List()
    {
        var result = new Dictionary<string, ChatDownloadProgress>(progress, StringComparer.Ordinal);
        if (Directory.Exists(StagingRoot))
        {
            foreach (var directory in Directory.EnumerateDirectories(StagingRoot))
            {
                var id = Path.GetFileName(directory);
                if (result.ContainsKey(id) || ReadResolved(directory) is not { } resolved) continue;
                var partial = new FileInfo(Path.Combine(directory, resolved.FileName + ".partial"));
                result[id] = new ChatDownloadProgress
                {
                    ModelId = id, DisplayName = resolved.DisplayName, State = ChatDownloadStates.Paused, BytesReceived = PartialBytes(directory, resolved),
                    TotalBytes = resolved.TotalBytes, Repository = resolved.Repository, FileName = resolved.FileName, Revision = resolved.Revision,
                    Sha256 = resolved.Sha256, Resumable = true, StartedAt = partial.Exists ? partial.CreationTimeUtc : DateTimeOffset.UtcNow,
                    UpdatedAt = partial.Exists ? partial.LastWriteTimeUtc : DateTimeOffset.UtcNow,
                };
            }
        }
        return result.Values.OrderByDescending(p => p.UpdatedAt).ToList();
    }

    public ChatDownloadProgress? Get(string modelId) => List().FirstOrDefault(p => p.ModelId == modelId);

    /// <summary>Resolves the request to pinned metadata (network access to the Hugging Face API for non-catalog sources).</summary>
    public async Task<ResolvedChatDownload> ResolveAsync(ChatModelDownloadRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.CatalogId))
        {
            var model = ChatModelCatalog.Find(request.CatalogId, Chat.AdditionalCatalog)
                        ?? throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ChatModelUnknown, request.CatalogId));
            HuggingFaceClient.ValidateRemotePath(model.FileName);
            if (!HuggingFaceClient.CommitPattern().IsMatch(model.Revision) || !HuggingFaceClient.Sha256Pattern().IsMatch(model.Sha256))
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelUnknown, request.CatalogId));
            return new ResolvedChatDownload
            {
                ModelId = ChatModelCatalog.SafeId(model.Id), DisplayName = model.DisplayName, Source = ChatModelSources.Catalog, CatalogId = model.Id,
                Repository = model.RepositoryId, Revision = model.Revision, RemotePath = model.FileName, FileName = Path.GetFileName(model.FileName),
                Sha256 = model.Sha256.ToLowerInvariant(), SizeBytes = model.SizeBytes, License = model.License, LicenseUrl = model.LicenseUrl,
                Quantization = model.Quantization, UseMirror = !string.IsNullOrWhiteSpace(Chat.DownloadBaseUrl), Projector = Checked(model.Projector),
            };
        }
        if (!string.IsNullOrWhiteSpace(Chat.DownloadBaseUrl)) throw new InvalidOperationException(ServiceMessages.ChatDownloadMirrorCatalogOnly);
        string repository, path;
        string? revision;
        if (!string.IsNullOrWhiteSpace(request.Url)) (repository, revision, path) = HuggingFaceClient.ParseFileUrl(request.Url);
        else
        {
            repository = HuggingFaceClient.NormalizeRepository(request.Repository);
            path = (request.FileName ?? "").Trim().TrimStart('/');
            HuggingFaceClient.ValidateRemotePath(path);
            revision = request.Revision;
        }
        if (HuggingFaceClient.FileProblem(path) is { } problem) throw new ArgumentException(problem);
        var info = await huggingFace.GetRepositoryAsync(repository, revision, cancellationToken);
        if (!info.HasAccess) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadGated, repository));
        var file = info.Files.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.Ordinal))
                   ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadFileNotFound, path));
        if (file.Sha256 is null) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadNoChecksum, path));
        var name = Path.GetFileName(path);
        var catalog = ChatModelCatalog.Models.Concat(Chat.AdditionalCatalog)
            .FirstOrDefault(m => string.Equals(m.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase));
        return new ResolvedChatDownload
        {
            ModelId = catalog is not null ? ChatModelCatalog.SafeId(catalog.Id) : ChatModelCatalog.SafeId(repository.Split('/')[1] + "-" + Path.GetFileNameWithoutExtension(name)),
            DisplayName = catalog?.DisplayName ?? $"{repository.Split('/')[1]} ({file.Quantization ?? name})",
            Source = catalog is not null ? ChatModelSources.Catalog : ChatModelSources.HuggingFace, CatalogId = catalog?.Id,
            Repository = repository, Revision = info.Commit, RemotePath = path, FileName = name, Sha256 = file.Sha256, SizeBytes = file.SizeBytes,
            License = catalog?.License ?? info.License ?? "unknown (see the model card)", LicenseUrl = catalog?.LicenseUrl ?? $"https://huggingface.co/{repository}",
            Quantization = file.Quantization,
            // The projector is pinned to the catalog's revision: only when the file was asked for at that revision.
            Projector = catalog is not null && string.Equals(catalog.Revision, info.Commit, StringComparison.OrdinalIgnoreCase) ? Checked(catalog.Projector) : null,
        };
    }

    /// <summary>An (operator) catalog entry's projector: a safe path, a full checksum, a projector's file name.</summary>
    private static ChatCatalogProjector? Checked(ChatCatalogProjector? projector)
    {
        if (projector is null) return null;
        HuggingFaceClient.ValidateRemotePath(projector.FileName);
        if (!HuggingFaceClient.Sha256Pattern().IsMatch(projector.Sha256) || !ModelVision.IsProjectorFile(projector.FileName)
            || projector.FileName != Path.GetFileName(projector.FileName) || projector.SizeBytes <= 0)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelUnknown, projector.FileName));
        return projector with { Sha256 = projector.Sha256.ToLowerInvariant() };
    }

    private static long PartialBytes(string staging, ResolvedChatDownload resolved) =>
        new[] { resolved.FileName, resolved.Projector?.FileName }.OfType<string>().Select(name => new FileInfo(Path.Combine(staging, name + ".partial")))
            .Sum(f => f.Exists ? f.Length : 0);

    /// <summary>Starts (or resumes) a download in the background. The license must have been accepted (audited).</summary>
    public async Task<ChatDownloadProgress> StartAsync(ChatModelDownloadRequest request, string actor, string? actorId, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(request, cancellationToken);
        if (!request.LicenseAccepted)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelLicenseNotAccepted, resolved.DisplayName, resolved.License));
        resolved = resolved with { LicenseAcceptedBy = actor, LicenseAcceptedAt = DateTimeOffset.UtcNow };
        if (resolved.SizeBytes <= 0 || resolved.TotalBytes > Chat.MaxDownloadBytes)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadTooLarge, resolved.TotalBytes, Chat.MaxDownloadBytes));
        if (running.Count >= MaxConcurrentDownloads && !running.ContainsKey(resolved.ModelId))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRunning, string.Join(", ", running.Keys)));
        var cts = new CancellationTokenSource();
        if (!running.TryAdd(resolved.ModelId, cts))
        {
            cts.Dispose();
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRunning, resolved.DisplayName));
        }
        await AuditAsync(actor, actorId, "chat.model-license-accepted", resolved.ModelId, $"{resolved.DisplayName}: {resolved.License} ({resolved.LicenseUrl})", true);
        await AuditAsync(actor, actorId, "chat.model-download-started", resolved.ModelId,
            $"{resolved.Repository}@{resolved.Revision[..12]}/{resolved.RemotePath} ({resolved.SizeBytes} bytes, sha256 {resolved.Sha256}){(resolved.Projector is { } p ? $", {p.FileName} ({p.SizeBytes} bytes, sha256 {p.Sha256})" : "")}", true);
        Set(new ChatDownloadProgress
        {
            ModelId = resolved.ModelId, DisplayName = resolved.DisplayName, State = ChatDownloadStates.Downloading, TotalBytes = resolved.TotalBytes,
            Repository = resolved.Repository, FileName = resolved.FileName, Revision = resolved.Revision, Sha256 = resolved.Sha256, StartedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });
        _ = Task.Run(() => RunAsync(resolved, actor, actorId, cts), CancellationToken.None);
        return progress[resolved.ModelId];
    }

    /// <summary>Cancels a running download (keeping the partial file for a resume) or, with <paramref name="discard"/>, removes it.</summary>
    public async Task<bool> CancelAsync(string modelId, bool discard, string actor, string? actorId)
    {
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
        if (found) await AuditAsync(actor, actorId, discard ? "chat.model-download-discarded" : "chat.model-download-cancelled", modelId, null, true);
        return found;
    }

    internal bool IsRunning(string modelId) => running.ContainsKey(modelId);

    /// <summary>Runs one download to completion (also used directly by tests).</summary>
    internal async Task RunAsync(ResolvedChatDownload resolved, string actor, string? actorId, CancellationTokenSource cts)
    {
        var staging = StagingDirectory(resolved.ModelId);
        var partial = Path.Combine(staging, resolved.FileName + ".partial");
        if (!progress.TryGetValue(resolved.ModelId, out var initial) || initial.State != ChatDownloadStates.Downloading)
            Set(new ChatDownloadProgress
            {
                ModelId = resolved.ModelId, DisplayName = resolved.DisplayName, State = ChatDownloadStates.Downloading, TotalBytes = resolved.TotalBytes,
                Repository = resolved.Repository, FileName = resolved.FileName, Revision = resolved.Revision, Sha256 = resolved.Sha256,
                StartedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
            });
        try
        {
            Directory.CreateDirectory(staging);
            var previous = ReadResolved(staging);
            if (previous is not null && (previous.Sha256 != resolved.Sha256 || previous.FileName != resolved.FileName))
            {
                // A different file under the same id: the old partial data is worthless.
                if (File.Exists(Path.Combine(staging, previous.FileName + ".partial"))) File.Delete(Path.Combine(staging, previous.FileName + ".partial"));
            }
            await File.WriteAllTextAsync(Path.Combine(staging, "download.json"), JsonSerializer.Serialize(resolved, Json), CancellationToken.None);
            EnsureFreeSpace(store.ModelsDirectory, Math.Max(0, resolved.TotalBytes - PartialBytes(staging, resolved)));
            var hash = await FetchAsync(resolved, partial, 0, cts.Token);
            string? projectorPartial = null;
            if (resolved.Projector is { } projector)
            {
                projectorPartial = Path.Combine(staging, projector.FileName + ".partial");
                await FetchAsync(resolved with { FileName = projector.FileName, RemotePath = projector.FileName, Sha256 = projector.Sha256, SizeBytes = projector.SizeBytes },
                    projectorPartial, resolved.SizeBytes, cts.Token);
            }
            await InstallAsync(resolved, staging, partial, projectorPartial);
            // Audited before the state is published: whoever sees "completed" (the page, a test) finds the audit entry as well.
            await AuditAsync(actor, actorId, "chat.model-installed", resolved.ModelId, $"{resolved.FileName} sha256 {hash}", true);
            Set(progress[resolved.ModelId] with { State = ChatDownloadStates.Completed, BytesReceived = resolved.TotalBytes, Resumable = false, UpdatedAt = DateTimeOffset.UtcNow }, cts);
            logger.LogInformation("Chat model {Model} installed ({Bytes} bytes, sha256 {Hash})", resolved.ModelId, resolved.SizeBytes, hash);
            ContextIndex.Core.Diagnostics.ProductMetrics.ModelDownload("chat", success: true);
            await NotifyAsync(n => n.DownloadFinishedAsync(resolved.DisplayName, resolved.TotalBytes, actorId, CancellationToken.None), resolved.ModelId);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            var bytes = PartialBytes(staging, resolved);
            Set(progress[resolved.ModelId] with { State = ChatDownloadStates.Paused, BytesReceived = bytes, Resumable = true, UpdatedAt = DateTimeOffset.UtcNow }, cts);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or TimeoutException
                                       or InvalidOperationException or TaskCanceledException)
        {
            var bytes = PartialBytes(staging, resolved);
            logger.LogWarning("Chat model download {Model} failed: {Error}", resolved.ModelId, ex.Message);
            ContextIndex.Core.Diagnostics.ProductMetrics.ModelDownload("chat", success: false);
            await AuditAsync(actor, actorId, "chat.model-download-failed", resolved.ModelId, ex.Message, false);
            Set(progress[resolved.ModelId] with
            {
                State = ChatDownloadStates.Failed, Error = ex.Message, BytesReceived = bytes, Resumable = bytes > 0, UpdatedAt = DateTimeOffset.UtcNow,
            }, cts);
            // Our own messages (HTTP status, checksum, not a GGUF file) are safe to send; file system errors may name local paths.
            var reason = ex is HttpRequestException or InvalidDataException or TimeoutException or TaskCanceledException ? ex.Message
                : "The file could not be written or moved into place; see the server log.";
            await NotifyAsync(n => n.DownloadFailedAsync(resolved.DisplayName, ChatModelRuntime.UserSafe(reason), actorId, CancellationToken.None), resolved.ModelId);
        }
        finally
        {
            running.TryRemove(KeyValuePair.Create(resolved.ModelId, cts)); // only its own entry: a retry may already run
            cts.Dispose();
        }
    }

    /// <summary>One file of a download (resumed when partly there) with its checksum and GGUF header verified; <paramref name="before"/>: bytes of
    /// the files already fetched, for the progress.</summary>
    private async Task<string> FetchAsync(ResolvedChatDownload file, string partial, long before, CancellationToken cancellationToken)
    {
        var existing = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        if (existing > file.SizeBytes)
        {
            File.Delete(partial);
            existing = 0;
        }
        var hash = await DownloadAsync(file, partial, existing, before, cancellationToken);
        Set(progress[file.ModelId] with { State = ChatDownloadStates.Verifying, BytesReceived = before + file.SizeBytes, UpdatedAt = DateTimeOffset.UtcNow });
        var error = !string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase)
            ? ServiceMessages.Format(ServiceMessages.ChatDownloadChecksumMismatch, file.FileName, file.Sha256, hash)
            : await HasGgufHeaderAsync(partial) ? null : ServiceMessages.ChatDownloadNotGgufContent;
        if (error is not null)
        {
            File.Delete(partial);
            throw new InvalidDataException(error);
        }
        Set(progress[file.ModelId] with { State = ChatDownloadStates.Downloading });
        return hash;
    }

    private async Task<string> DownloadAsync(ResolvedChatDownload resolved, string partial, long existing, long before, CancellationToken cancellationToken)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        if (existing > 0)
        {
            await using var current = new FileStream(partial, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await current.ReadAsync(buffer, cancellationToken)) > 0) sha.AppendData(buffer, 0, read);
        }
        // Already complete (a resume after the model file, during the projector): nothing to request.
        if (existing == resolved.SizeBytes) return Convert.ToHexStringLower(sha.GetHashAndReset());
        using var response = await SendAsync(resolved, existing, cancellationToken);
        var resumed = false;
        if (existing > 0 && response.StatusCode == HttpStatusCode.PartialContent)
        {
            var range = response.Content.Headers.ContentRange;
            if (range is null || range.From != existing || (range.Length is { } total && total != resolved.SizeBytes))
                throw new InvalidDataException("The server answered the range request with an unexpected range.");
            resumed = true;
        }
        else if (existing > 0)
        {
            // No range support (200): start over.
            sha.GetHashAndReset();
            existing = 0;
        }
        var expectedLength = resolved.SizeBytes - existing;
        if (response.Content.Headers.ContentLength is { } length && length != expectedLength)
            throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadSizeMismatch, resolved.FileName, length + existing, resolved.SizeBytes));
        Set(progress[resolved.ModelId] with { BytesReceived = before + existing, Resumed = resumed, UpdatedAt = DateTimeOffset.UtcNow });
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using (var file = new FileStream(partial, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
        {
            var buffer = new byte[1 << 16];
            var total = existing;
            var lastReport = DateTimeOffset.UtcNow;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > resolved.SizeBytes)
                    throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadSizeMismatch, resolved.FileName, total, resolved.SizeBytes));
                sha.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                if (DateTimeOffset.UtcNow - lastReport > TimeSpan.FromMilliseconds(250))
                {
                    lastReport = DateTimeOffset.UtcNow;
                    Set(progress[resolved.ModelId] with { BytesReceived = before + total, UpdatedAt = lastReport });
                }
            }
            await file.FlushAsync(cancellationToken);
            if (total != resolved.SizeBytes)
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadSizeMismatch, resolved.FileName, total, resolved.SizeBytes));
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>GET with manual redirects: every hop HTTPS on an allowed host (the mirror: its own host); the token only to huggingface.co.</summary>
    private async Task<HttpResponseMessage> SendAsync(ResolvedChatDownload resolved, long offset, CancellationToken cancellationToken)
    {
        var mirror = resolved.UseMirror && !string.IsNullOrWhiteSpace(Chat.DownloadBaseUrl) ? new Uri(Chat.DownloadBaseUrl.Trim().TrimEnd('/') + "/") : null;
        var first = mirror is not null
            ? new Uri(mirror, $"{resolved.Repository}/resolve/{resolved.Revision}/{EscapePath(resolved.RemotePath)}")
            : new Uri(HuggingFaceClient.BaseUri, $"{resolved.Repository}/resolve/{resolved.Revision}/{EscapePath(resolved.RemotePath)}");
        var client = httpClientFactory.CreateClient(mirror is not null ? MirrorHttpClientName : HuggingFaceClient.HttpClientName);
        client.Timeout = Timeout.InfiniteTimeSpan;
        var current = first;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!IsAllowed(current, mirror))
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadHostNotAllowed, SafeHost(current),
                    mirror is not null ? mirror.Host : string.Join(", ", Chat.EffectiveDownloadHosts)));
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd("ContextIndex-ModelDownload/1");
            if (offset > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, null);
            if (mirror is null) await huggingFace.AuthorizeAsync(request, cancellationToken);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            // Hugging Face announces the LFS object id of the file it redirects to: a cheap early integrity check.
            if (response.Headers.TryGetValues("X-Linked-ETag", out var etags) && etags.FirstOrDefault()?.Trim('"', ' ') is { Length: 64 } linked
                && !string.Equals(linked, resolved.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                response.Dispose();
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadChecksumMismatch, resolved.FileName, resolved.Sha256, linked));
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
                return await SendAsync(resolved, 0, cancellationToken);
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

    internal bool IsAllowed(Uri uri, Uri? mirror)
    {
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (mirror is not null)
        {
            if (!string.Equals(uri.Host, mirror.Host, StringComparison.OrdinalIgnoreCase) || uri.Port != mirror.Port) return false;
            return uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
        }
        return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && HostAllowed(uri.IdnHost, Chat.EffectiveDownloadHosts);
    }

    /// <summary>Exact host names, or "*.example.org" for every subdomain of example.org.</summary>
    public static bool HostAllowed(string host, IEnumerable<string> allowed) => allowed.Any(entry =>
    {
        var value = entry.Trim();
        if (value.StartsWith("*.", StringComparison.Ordinal))
            return host.EndsWith(value[1..], StringComparison.OrdinalIgnoreCase) && host.Length > value.Length - 1;
        return string.Equals(host, value, StringComparison.OrdinalIgnoreCase);
    });

    private async Task InstallAsync(ResolvedChatDownload resolved, string staging, string partial, string? projectorPartial)
    {
        var target = store.DirectoryFor(resolved.ModelId);
        var install = Path.Combine(staging, "install");
        if (Directory.Exists(install)) Directory.Delete(install, recursive: true);
        Directory.CreateDirectory(install);
        File.Move(partial, Path.Combine(install, resolved.FileName));
        if (projectorPartial is not null) File.Move(projectorPartial, Path.Combine(install, resolved.Projector!.FileName));
        var manifest = new ChatModelManifest
        {
            Id = resolved.ModelId, DisplayName = resolved.DisplayName, FileName = resolved.FileName, SizeBytes = resolved.SizeBytes, Source = resolved.Source,
            CatalogId = resolved.CatalogId, Repository = "https://huggingface.co/" + resolved.Repository, Revision = resolved.Revision, Sha256 = resolved.Sha256,
            License = resolved.License, LicenseUrl = resolved.LicenseUrl, LicenseAcceptedBy = resolved.LicenseAcceptedBy, LicenseAcceptedAt = resolved.LicenseAcceptedAt,
            InstalledAt = DateTimeOffset.UtcNow, Quantization = resolved.Quantization,
        };
        await File.WriteAllTextAsync(Path.Combine(install, ChatModelStore.ManifestFileName), JsonSerializer.Serialize(manifest, ChatModelStore.Json));
        if (Directory.Exists(target))
        {
            // Re-installation: the runtime must release the old file first (its running answers may finish, at most a minute).
            await ReleaseAsync(new ContextIndex.Modules.Chat.ChatModelRef("local", resolved.ModelId), "re-installation");
            var old = target + ".old-" + Guid.NewGuid().ToString("N")[..8];
            Directory.Move(target, old);
            Directory.Move(install, target);
            TryDeleteDirectory(old);
        }
        else Directory.Move(install, target);
        TryDeleteDirectory(staging);
    }

    /// <summary>Removes an installed model (unloading it first). False when it is not installed.</summary>
    public async Task<bool> DeleteModelAsync(string modelId, string actor, string? actorId)
    {
        var model = store.Find(modelId);
        if (model is null) return false;
        var reference = new ContextIndex.Modules.Chat.ChatModelRef("local", model.Id);
        if (runtime.IsBusy(reference)) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelInUse, model.DisplayName));
        if (runtime.IsLoaded(reference)) await ReleaseAsync(reference, actor);
        // The model's own folder (manual installations may use any plain folder name).
        var directory = Path.GetDirectoryName(model.FilePath)!;
        if (!string.Equals(Path.GetDirectoryName(directory), Path.GetFullPath(store.ModelsDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid model folder.");
        TryDeleteDirectory(directory);
        if (Directory.Exists(directory)) throw new IOException($"The folder of '{model.Id}' could not be removed completely; it is probably still in use.");
        progress.TryRemove(model.Id, out _);
        await AuditAsync(actor, actorId, "chat.model-deleted", model.Id, model.FileName, true);
        return true;
    }

    /// <summary>Unloads a model whose file is replaced or removed: its running answers may finish (at most a minute), then they are stopped.</summary>
    private async Task ReleaseAsync(ContextIndex.Modules.Chat.ChatModelRef model, string actor)
    {
        if (!runtime.IsLoaded(model)) return;
        try
        {
            var result = await runtime.EjectAsync(model, force: false, actor, null);
            for (var i = 0; i < 600 && !result.Unloaded && runtime.IsLoaded(model); i++) await Task.Delay(100);
            if (runtime.IsLoaded(model)) await runtime.EjectAsync(model, force: true, actor, null);
        }
        catch (InvalidOperationException)
        {
            // Not loaded (any more).
        }
    }

    /// <summary>
    /// Verifies a model (computes the SHA-256). A manually copied file that matches a catalog checksum gets a manifest and becomes a verified
    /// catalog installation.
    /// </summary>
    public async Task<(bool Valid, string Message)> VerifyAsync(string modelId, string actor, string? actorId, CancellationToken cancellationToken)
    {
        var model = store.Find(modelId) ?? throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ChatModelUnknown, modelId));
        string hash;
        await using (var stream = new FileStream(model.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        var catalog = ChatModelCatalog.Models.Concat(Chat.AdditionalCatalog).FirstOrDefault(m => string.Equals(m.Sha256, hash, StringComparison.OrdinalIgnoreCase));
        bool valid;
        string message;
        if (model.Sha256 is { } expected && model.Source != ChatModelSources.Manual)
        {
            valid = string.Equals(expected, hash, StringComparison.OrdinalIgnoreCase);
            message = valid ? $"SHA-256 verified: {hash}." : $"Checksum mismatch: expected {expected}, found {hash}. Delete the model and download it again.";
            if (valid && catalog?.Projector is { } projector && model.ProjectorFileName == projector.FileName)
            {
                await using var stream = new FileStream(Path.Combine(Path.GetDirectoryName(model.FilePath)!, projector.FileName), FileMode.Open, FileAccess.Read,
                    FileShare.Read, 1 << 16, useAsync: true);
                var found = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
                valid = string.Equals(projector.Sha256, found, StringComparison.OrdinalIgnoreCase);
                if (!valid) message = $"Checksum mismatch of the image projector: expected {projector.Sha256}, found {found}. Delete the model and download it again.";
            }
        }
        else if (catalog is not null)
        {
            valid = true;
            message = $"The file matches the catalog model {catalog.DisplayName} (SHA-256 {hash}).";
            var manifest = new ChatModelManifest
            {
                Id = model.Id, DisplayName = catalog.DisplayName, FileName = model.FileName, SizeBytes = model.SizeBytes, Source = ChatModelSources.Catalog,
                CatalogId = catalog.Id, Repository = catalog.Repository, Revision = catalog.Revision, Sha256 = hash, License = catalog.License, LicenseUrl = catalog.LicenseUrl,
                InstalledAt = model.InstalledAt, Quantization = catalog.Quantization, LicenseAcceptedBy = actor, LicenseAcceptedAt = DateTimeOffset.UtcNow,
            };
            await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(model.FilePath)!, ChatModelStore.ManifestFileName),
                JsonSerializer.Serialize(manifest, ChatModelStore.Json), cancellationToken);
        }
        else
        {
            valid = await HasGgufHeaderAsync(model.FilePath);
            message = valid
                ? $"Not a catalog file (SHA-256 {hash}): the GGUF header is valid, but the file cannot be verified against a known checksum."
                : "The file is not a GGUF model.";
        }
        await AuditAsync(actor, actorId, "chat.model-verified", model.Id, message, valid);
        return (valid, message);
    }

    internal static async Task<bool> HasGgufHeaderAsync(string path)
    {
        var header = new byte[4];
        await using var stream = File.OpenRead(path);
        return await stream.ReadAsync(header) == 4 && header is [(byte)'G', (byte)'G', (byte)'U', (byte)'F'];
    }

    private string StagingDirectory(string modelId) => Path.Combine(StagingRoot, ChatModelCatalog.SafeId(modelId));

    private static ResolvedChatDownload? ReadResolved(string staging)
    {
        var file = Path.Combine(staging, "download.json");
        if (!File.Exists(file)) return null;
        try
        {
            var resolved = JsonSerializer.Deserialize<ResolvedChatDownload>(File.ReadAllText(file), Json);
            return resolved is not null && ChatModelStore.IsPlainName(resolved.FileName) ? resolved : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    private static string EscapePath(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private static string SafeHost(Uri uri) => uri.Scheme + "://" + uri.Host;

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
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 4) logger.LogWarning(ex, "Could not delete {Directory}", directory);
                else Thread.Sleep(100 * (attempt + 1));
            }
        }
    }

    /// <summary>With <paramref name="ended"/>, the run leaves the running set before anyone hears its final state: a retry is accepted at once.</summary>
    private void Set(ChatDownloadProgress value, CancellationTokenSource? ended = null)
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
                    Actor = actor, ActorId = actorId, Action = action, Target = "chat-model:" + target,
                    Details = details is { Length: > 1900 } ? details[..1900] : details, Success = success,
                }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }

    /// <summary>A download notification (finished, failed); a failing notification never fails the download (it is logged).</summary>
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
