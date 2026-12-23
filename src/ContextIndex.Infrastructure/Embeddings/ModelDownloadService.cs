// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;
using ContextIndex.Core.Events;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

public sealed record ModelInstallState(string ModelId, bool Installed, bool Downloading, double Progress, string? Error, long InstalledBytes);

/// <summary>The model's license must be accepted explicitly before it is downloaded (<see cref="CatalogModel.RequiresLicenseAcceptance"/>).</summary>
public sealed class ModelLicenseNotAcceptedException(CatalogModel model)
    : InvalidOperationException($"Downloading '{model.Id}' requires accepting its license ({model.License}: {model.LicenseUrl}).")
{
    public CatalogModel Model { get; } = model;
}

/// <summary>
/// Downloads catalog models into the data directory with SHA-256 verification and atomic placement.
/// This is the only component that contacts the network for models, and only when an administrator requests it.
/// Redirects are followed here (at most 5): a hop to another host than the configured repository or mirror must be HTTPS on the default
/// port, on the allowed download hosts (<c>ContextIndex:Chat:AllowedDownloadHosts</c>, default Hugging Face and its CDN) and resolve to
/// public addresses only.
/// The files are installed by the installer of ContextIndex Engine (<see cref="EngineModelInstaller"/>); the previous installer stays for one
/// release behind <c>ContextIndex:Models:EngineInstaller</c> = <c>false</c>, and serves mirrors the engine does not accept.
/// After a successful download it publishes <see cref="ModelInstalled"/> (the server then queues embedding of pending chunks).
/// </summary>
public sealed class ModelDownloadService(IHttpClientFactory httpClientFactory, IDataPaths paths, IEmbeddingService embeddings, ContextIndexOptions options,
    ILogger<ModelDownloadService> logger, IDomainEventPublisher? events = null, IAiModelNotifications? notifications = null,
    Microsoft.Extensions.DependencyInjection.IServiceScopeFactory? scopes = null)
{
    private readonly ConcurrentDictionary<string, ModelInstallState> active = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, DateTimeOffset> updated = new(StringComparer.OrdinalIgnoreCase);
    private long announced;

    /// <summary>A download of this process started, moved on or ended, or its model was deleted (the top bar).</summary>
    public event Action? Changed;

    /// <summary>The downloads of this process, running and ended, with the time of their last change.</summary>
    public IReadOnlyList<(ModelInstallState State, DateTimeOffset UpdatedAt)> Recent() =>
        active.Select(p => (p.Value, updated.GetValueOrDefault(p.Key))).ToList();

    private void Set(ModelInstallState state)
    {
        active[state.ModelId] = state;
        var now = DateTimeOffset.UtcNow;
        updated[state.ModelId] = now;
        // Called for every 64 KB: progress is announced four times a second at most, the start and the end always.
        if (state.Downloading && state.Progress > 0 && now.UtcTicks - Interlocked.Read(ref announced) < TimeSpan.TicksPerMillisecond * 250) return;
        Interlocked.Exchange(ref announced, now.UtcTicks);
        Announce();
    }

    private void Announce()
    {
        try { Changed?.Invoke(); }
        catch (Exception ex) { logger.LogDebug(ex, "A download listener failed"); }
    }

    public ModelInstallState GetState(string modelId)
    {
        if (active.TryGetValue(modelId, out var state) && state.Downloading) return state;
        var model = ModelCatalog.Find(modelId);
        var dir = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(modelId));
        var files = model?.Files.Select(f => new FileInfo(Path.Combine(dir, f.LocalName))).ToList()
                    ?? [new FileInfo(Path.Combine(dir, ModelCatalog.ModelFileName)), new FileInfo(Path.Combine(dir, ModelCatalog.TokenizerFileName))];
        var installed = files.All(f => f.Exists);
        var error = active.TryGetValue(modelId, out var last) ? last.Error : null;
        return new ModelInstallState(modelId, installed, false, installed ? 1 : 0, error, files.Where(f => f.Exists).Sum(f => f.Length));
    }

    /// <summary>
    /// Starts a background download. Returns immediately; false when a download of the model is already running.
    /// </summary>
    /// <param name="modelId">Catalog model id.</param>
    /// <param name="licenseAccepted">The administrator accepted the model's license (required for models with <see cref="CatalogModel.RequiresLicenseAcceptance"/>).</param>
    /// <exception cref="ModelLicenseNotAcceptedException">The license must be accepted first.</exception>
    public bool StartDownload(string modelId, bool licenseAccepted = false)
    {
        // Models from Hugging Face are (re)installed by HfEmbeddingDownloadService (checked, with their manifest), never here.
        var model = (ModelCatalog.IsBuiltIn(modelId) ? ModelCatalog.Find(modelId) : null) ?? throw new ArgumentException($"Unknown model '{modelId}'.");
        if (model.RequiresLicenseAcceptance && !licenseAccepted) throw new ModelLicenseNotAcceptedException(model);
        if (active.TryGetValue(model.Id, out var state) && state.Downloading) return false;
        Set(new ModelInstallState(model.Id, false, true, 0, null, 0));
        _ = Task.Run(async () =>
        {
            try { await DownloadAsync(model, CancellationToken.None, licenseAccepted: true); }
            catch (Exception ex) { ContextIndex.Core.Diagnostics.ProductMetrics.ModelDownload("embedding", success: false); logger.LogError(ex, "Model download for {Model} failed", model.Id); }
        });
        return true;
    }

    /// <exception cref="ModelLicenseNotAcceptedException">The model's license must be accepted first.</exception>
    public async Task DownloadAsync(CatalogModel model, CancellationToken cancellationToken, IProgress<double>? progress = null, bool licenseAccepted = false)
    {
        if (!ModelCatalog.IsBuiltIn(model.Id)) throw new ArgumentException($"'{model.Id}' is not a built-in model; models from Hugging Face are installed by their own download.");
        if (model.RequiresLicenseAcceptance && !licenseAccepted) throw new ModelLicenseNotAcceptedException(model);
        var target = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
        // Leftovers of earlier failed attempts of the previous installer (see DeleteStagingAsync) are removed first.
        foreach (var stale in Directory.EnumerateDirectories(paths.ModelsDirectory, Path.GetFileName(target) + ".download-*"))
            await DeleteStagingAsync(stale, attempts: 1);
        void Report(long done)
        {
            var fraction = Math.Min(0.99, (double)done / Math.Max(1, model.TotalBytes));
            progress?.Report(fraction);
            Set(new ModelInstallState(model.Id, false, true, fraction, null, done));
        }
        try
        {
            using var client = httpClientFactory.CreateClient("models");
            var mirror = options.Models.DownloadBaseUrl;
            if (options.Models.EngineInstaller && EngineModelInstaller.Supports(mirror))
            {
                logger.LogInformation("Installing {Model} from {Url}", model.Id, ModelCatalog.DownloadUrl(model, model.Files[0], mirror));
                await EngineModelInstaller.InstallAsync(model, paths.ModelsDirectory, client, mirror, options.Chat.EffectiveDownloadHosts, EnsureRedirectAllowedAsync,
                    Report, cancellationToken);
            }
            else await InstallWithPreviousInstallerAsync(model, target, client, Report, cancellationToken);
            // Each outcome is audited before its state is published: whoever sees it (the page, a test) finds the audit entry as well.
            await AuditAsync("model.download-completed", model.Id, true, $"{model.TotalBytes / 1024 / 1024} MB, checksums verified");
            Set(new ModelInstallState(model.Id, true, false, 1, null, model.TotalBytes));
            embeddings.Invalidate();
            progress?.Report(1);
            logger.LogInformation("Model {Model} installed in {Directory}", model.Id, target);
            ContextIndex.Core.Diagnostics.ProductMetrics.ModelDownload("embedding", success: true);
        }
        catch (Exception ex)
        {
            await AuditAsync("model.download-failed", model.Id, false, cancellationToken.IsCancellationRequested ? "cancelled"
                : ex is InvalidDataException or HttpRequestException ? ex.Message : ex.GetType().Name);
            Set(new ModelInstallState(model.Id, false, false, 0, ex.Message, 0));
            if (notifications is not null && !cancellationToken.IsCancellationRequested)
                // Local I/O errors can name server paths: only checksum/size and HTTP errors are passed on as the reason.
                await notifications.EmbeddingDownloadFailedAsync(model.Id, ex is InvalidDataException or HttpRequestException ? ex.Message : "The download failed; see the server log.",
                    null, CancellationToken.None);
            throw;
        }
        if (events is not null) await events.PublishAsync(new ModelInstalled(model.Id), CancellationToken.None);
        if (notifications is not null) await notifications.EmbeddingDownloadFinishedAsync(model.Id, model.TotalBytes, null, CancellationToken.None);
    }

    /// <summary>The installer before ContextIndex Engine: every file is downloaded again, nothing is kept after a failure. Removed in the next release.</summary>
    private async Task InstallWithPreviousInstallerAsync(CatalogModel model, string target, HttpClient client, Action<long> report, CancellationToken cancellationToken)
    {
        var staging = target + ".download-" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(staging);
        long done = 0;
        try
        {
            foreach (var file in model.Files)
            {
                var url = ModelCatalog.DownloadUrl(model, file, options.Models.DownloadBaseUrl);
                logger.LogInformation("Downloading {Url}", url);
                using var response = await GetFollowingCheckedRedirectsAsync(client, new Uri(url), cancellationToken);
                response.EnsureSuccessStatusCode();
                // Never write more than the catalog size (plus a small margin) before the checksum is verified.
                var maxBytes = file.SizeBytes + Math.Max(64 * 1024, file.SizeBytes / 100);
                if (response.Content.Headers.ContentLength is { } length && length > maxBytes)
                    throw new InvalidDataException($"{file.RemotePath} is larger than expected ({length} > {maxBytes} bytes).");
                long fileBytes = 0;
                var path = Path.Combine(staging, file.LocalName);
                await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
                await using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
                {
                    var buffer = new byte[1 << 16];
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        fileBytes += read;
                        if (fileBytes > maxBytes) throw new InvalidDataException($"{file.RemotePath} is larger than expected (> {maxBytes} bytes).");
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        done += read;
                        report(done);
                    }
                }
                var hash = await HashAsync(path, cancellationToken);
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Checksum mismatch for {file.RemotePath}: expected {file.Sha256}, got {hash}.");
            }
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            Directory.Move(staging, target);
        }
        catch
        {
            await DeleteStagingAsync(staging);
            throw;
        }
    }

    /// <summary>Audits the end of a download (the actor is whoever started it: the administrator, or the CLI user).</summary>
    private async Task AuditAsync(string action, string modelId, bool success, string details)
    {
        if (scopes is null) return;
        try
        {
            using var scope = scopes.CreateScope();
            if (Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<ContextIndex.Core.Auditing.IAuditLog>(scope.ServiceProvider) is { } audit)
                await audit.WriteAsync(new ContextIndex.Core.Auditing.AuditEvent { Action = action, Target = modelId, Success = success, Details = details }, CancellationToken.None);
        }
        catch (Exception ex) { logger.LogWarning(ex, "Audit entry {Action} could not be written", action); }
    }

    private const int MaxRedirects = 5;

    private async Task<HttpResponseMessage> GetFollowingCheckedRedirectsAsync(HttpClient client, Uri first, CancellationToken cancellationToken)
    {
        var current = first;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (hop > 0) await EnsureRedirectAllowedAsync(current, first, cancellationToken);
            var response = await client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location is null) throw new InvalidDataException("A redirect without a target.");
            current = location.IsAbsoluteUri ? location : new Uri(current, location);
        }
        throw new InvalidDataException("Too many redirects.");
    }

    /// <summary>The configured repository or mirror itself (same scheme, host and port), or an allowed public HTTPS download host.</summary>
    internal async Task EnsureRedirectAllowedAsync(Uri target, Uri first, CancellationToken cancellationToken)
    {
        var host = target.IsAbsoluteUri ? target.Host : "?";
        if (!target.IsAbsoluteUri || !string.IsNullOrEmpty(target.UserInfo)) throw new InvalidDataException($"Refusing to follow a redirect to {host}.");
        if (string.Equals(target.Scheme, first.Scheme, StringComparison.OrdinalIgnoreCase) && string.Equals(target.Host, first.Host, StringComparison.OrdinalIgnoreCase)
            && target.Port == first.Port)
            return;
        if (target.Scheme != Uri.UriSchemeHttps || !target.IsDefaultPort || !Chat.ChatModelDownloadService.HostAllowed(target.IdnHost, options.Chat.EffectiveDownloadHosts))
            throw new InvalidDataException($"Refusing to follow a redirect to {host}: only HTTPS from {string.Join(", ", options.Chat.EffectiveDownloadHosts)} is allowed.");
        var name = target.IdnHost.Trim('[', ']');
        var addresses = System.Net.IPAddress.TryParse(name, out var literal) ? [literal] : await System.Net.Dns.GetHostAddressesAsync(name, cancellationToken);
        if (addresses.Length == 0 || !addresses.All(ContextIndex.Core.Security.NetworkAddresses.IsPublic))
            throw new InvalidDataException($"Refusing to follow a redirect to {host}: it does not resolve to public addresses only.");
    }

    /// <summary>
    /// Removes an installed model's folder. Vectors computed with it stay in the database (they are removed by maintenance once
    /// no profile uses the model); profiles that use it stop embedding until the model is installed again.
    /// </summary>
    /// <returns>False when nothing was installed.</returns>
    /// <exception cref="InvalidOperationException">A download of the model is running.</exception>
    public bool Delete(string modelId)
    {
        var model = ModelCatalog.Find(modelId) ?? throw new ArgumentException($"Unknown model '{modelId}'.");
        if (active.TryGetValue(model.Id, out var state) && state.Downloading)
            throw new InvalidOperationException($"A download of '{model.Id}' is running.");
        var directory = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
        // The cached sessions keep the files open (memory-mapped on some platforms): release them first.
        embeddings.Invalidate();
        if (!Directory.Exists(directory)) return false;
        Directory.Delete(directory, recursive: true);
        active.TryRemove(model.Id, out _);
        Announce();
        HfEmbeddingModels.Remove(model.Id);
        logger.LogInformation("Model {Model} deleted from {Directory}", model.Id, directory);
        return true;
    }

    /// <summary>
    /// Removes the unverified partial download. On Windows a freshly written large file can be held by another process
    /// (e.g. a virus scanner): its deletion is then pending and removing the folder fails as "not empty", so the deletion is
    /// retried; a folder that still remains is removed by the next download of the model.
    /// </summary>
    private async Task DeleteStagingAsync(string staging, int attempts = 10)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= attempts)
                {
                    logger.LogWarning(ex, "The partial download in {Directory} could not be removed", staging);
                    return;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt));
            }
        }
    }

    /// <summary>Verifies manually copied model files against the catalog checksums.</summary>
    public async Task<(bool Valid, string Message)> VerifyAsync(string modelId, CancellationToken cancellationToken)
    {
        var model = ModelCatalog.Find(modelId);
        if (model is null) return (false, "Unknown catalog model; custom models are not verified.");
        var dir = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(modelId));
        foreach (var file in model.Files)
        {
            var path = Path.Combine(dir, file.LocalName);
            if (!File.Exists(path)) return (false, $"{file.LocalName} is missing in {dir}.");
            var hash = await HashAsync(path, cancellationToken);
            if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase)) return (false, $"{file.LocalName} has an unexpected checksum.");
        }
        return (true, "All model files are present and verified.");
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }
}
