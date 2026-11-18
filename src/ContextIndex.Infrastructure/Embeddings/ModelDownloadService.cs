using System.Collections.Concurrent;
using System.Security.Cryptography;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

public sealed record ModelInstallState(string ModelId, bool Installed, bool Downloading, double Progress, string? Error, long InstalledBytes);

/// <summary>
/// Downloads catalog models into the data directory with SHA-256 verification and atomic placement.
/// This is the only component that contacts the network for models, and only when an administrator requests it.
/// </summary>
public sealed class ModelDownloadService(IHttpClientFactory httpClientFactory, IDataPaths paths, IEmbeddingService embeddings, ContextIndexOptions options,
    ILogger<ModelDownloadService> logger)
{
    private readonly ConcurrentDictionary<string, ModelInstallState> active = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>Starts (or joins) a background download. Returns immediately.</summary>
    public bool StartDownload(string modelId)
    {
        var model = ModelCatalog.Find(modelId) ?? throw new ArgumentException($"Unknown model '{modelId}'.");
        if (active.TryGetValue(model.Id, out var state) && state.Downloading) return false;
        active[model.Id] = new ModelInstallState(model.Id, false, true, 0, null, 0);
        _ = Task.Run(async () =>
        {
            try { await DownloadAsync(model, CancellationToken.None); }
            catch (Exception ex) { logger.LogError(ex, "Model download for {Model} failed", model.Id); }
        });
        return true;
    }

    public async Task DownloadAsync(CatalogModel model, CancellationToken cancellationToken, IProgress<double>? progress = null)
    {
        var target = Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
        var staging = target + ".download-" + Guid.NewGuid().ToString("N")[..8];
        // Leftovers of earlier failed attempts (see DeleteStagingAsync) are removed first.
        foreach (var stale in Directory.EnumerateDirectories(paths.ModelsDirectory, Path.GetFileName(target) + ".download-*"))
            await DeleteStagingAsync(stale, attempts: 1);
        Directory.CreateDirectory(staging);
        long done = 0;
        try
        {
            using var client = httpClientFactory.CreateClient("models");
            foreach (var file in model.Files)
            {
                var url = ModelCatalog.DownloadUrl(model, file, options.Models.DownloadBaseUrl);
                logger.LogInformation("Downloading {Url}", url);
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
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
                        var fraction = Math.Min(0.99, (double)done / Math.Max(1, model.TotalBytes));
                        progress?.Report(fraction);
                        active[model.Id] = new ModelInstallState(model.Id, false, true, fraction, null, done);
                    }
                }
                var hash = await HashAsync(path, cancellationToken);
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Checksum mismatch for {file.RemotePath}: expected {file.Sha256}, got {hash}.");
            }
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            Directory.Move(staging, target);
            active[model.Id] = new ModelInstallState(model.Id, true, false, 1, null, done);
            embeddings.Invalidate();
            progress?.Report(1);
            logger.LogInformation("Model {Model} installed in {Directory}", model.Id, target);
        }
        catch (Exception ex)
        {
            active[model.Id] = new ModelInstallState(model.Id, false, false, 0, ex.Message, 0);
            await DeleteStagingAsync(staging);
            throw;
        }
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
