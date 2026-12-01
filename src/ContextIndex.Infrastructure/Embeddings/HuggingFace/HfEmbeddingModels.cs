// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>A file of an installed Hugging Face embedding model: where it came from and its verified checksum.</summary>
public sealed record HfEmbeddingManifestFile
{
    /// <summary>Path in the repository (e.g. <c>onnx/model_quantized.onnx</c>).</summary>
    public required string RemotePath { get; init; }
    /// <summary>Name in the model folder (<c>model.onnx</c>, <c>tokenizer.json</c>, or the external data file's own name).</summary>
    public required string LocalName { get; init; }
    /// <summary>SHA-256 of the file (from the Hugging Face LFS metadata, or computed after a git SHA-1 check for small files).</summary>
    public required string Sha256 { get; init; }
    public long SizeBytes { get; init; }
    /// <summary>The git blob SHA-1 the file was verified against (small files that are not stored in LFS), else null.</summary>
    public string? GitSha1 { get; init; }
}

/// <summary>The result of the trial inference after the installation (one short text through tokenizer, model and pooling).</summary>
public sealed record HfEmbeddingSmokeTest(bool Ok, int Dimensions, string? Error, string? Execution, DateTimeOffset At);

/// <summary>
/// <c>contextindex-hf.json</c> in the folder of a model installed from Hugging Face: everything the ONNX provider needs to run it like a
/// catalog model (pooling, prefixes, dimensions, files with checksums), where it came from (repository, file, pinned commit) and the license
/// acceptance. Written once at the installation, read at every start.
/// </summary>
public sealed record HfEmbeddingManifest
{
    public const string FileName = "contextindex-hf.json";
    public const int CurrentVersion = 1;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public int Version { get; init; } = CurrentVersion;
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>"org/name".</summary>
    public required string Repository { get; init; }
    /// <summary>The pinned commit (40 hex characters).</summary>
    public required string Revision { get; init; }
    /// <summary>The ONNX file of the repository (<c>onnx/model_int8.onnx</c>).</summary>
    public required string OnnxPath { get; init; }
    /// <summary>fp32, fp16, int8, uint8, q4, q4f16, bnb4 or unknown.</summary>
    public string Precision { get; init; } = "unknown";
    public required IReadOnlyList<HfEmbeddingManifestFile> Files { get; init; }
    public string? TokenizerType { get; init; }
    public EmbeddingPooling Pooling { get; init; } = EmbeddingPooling.Auto;
    public int Dimensions { get; init; }
    public int MaxTokens { get; init; } = 512;
    public string QueryPrefix { get; init; } = "";
    public string PassagePrefix { get; init; } = "";
    public string License { get; init; } = "unknown";
    public string LicenseUrl { get; init; } = "";
    public bool LicensePermissive { get; init; }
    public string? LicenseAcceptedBy { get; init; }
    public DateTimeOffset? LicenseAcceptedAt { get; init; }
    public string Languages { get; init; } = "";
    /// <summary>Half-precision weights: the GPU (DirectML) is tried with automatic acceleration.</summary>
    public bool PreferGpu { get; init; }
    public DateTimeOffset InstalledAt { get; init; }
    public HfEmbeddingSmokeTest? SmokeTest { get; init; }

    public long TotalBytes => Files.Sum(f => f.SizeBytes);

    /// <summary>The model as a catalog entry: usable in profiles like the built-in models (the revision marker is the pinned commit).</summary>
    public CatalogModel ToCatalogModel() =>
        new(Id, DisplayName, $"{Repository} · {OnnxPath}", "https://huggingface.co/" + Repository, Revision, Dimensions, MaxTokens, QueryPrefix, PassagePrefix,
            License, Files.Select(f => new ModelFile(f.RemotePath, f.LocalName, f.Sha256, f.SizeBytes)).ToList(), PreferGpu)
        {
            Variant = $"{Precision} ({OnnxPath})",
            Pooling = Pooling,
            Languages = Languages,
            LicenseUrl = LicenseUrl,
            RequiresLicenseAcceptance = !LicensePermissive,
        };

    /// <summary>Reads the manifest of a model folder; null when there is none or it is invalid (a broken file never stops the server).</summary>
    public static HfEmbeddingManifest? TryRead(string modelDirectory)
    {
        var path = Path.Combine(modelDirectory, FileName);
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024) return null;
            var manifest = JsonSerializer.Deserialize<HfEmbeddingManifest>(File.ReadAllText(path), Json);
            return manifest is not null && HfEmbeddingModels.IsValidId(manifest.Id)
                   && string.Equals(ModelCatalog.SafeDirectoryName(manifest.Id), Path.GetFileName(Path.TrimEndingDirectorySeparator(modelDirectory)), StringComparison.OrdinalIgnoreCase)
                   && manifest.Files.All(f => IsPlainFileName(f.LocalName))
                ? manifest
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    public void Write(string modelDirectory) =>
        File.WriteAllText(Path.Combine(modelDirectory, FileName), JsonSerializer.Serialize(this, Json), new UTF8Encoding(false));

    /// <summary>A file name without any directory part, traversal or hidden prefix.</summary>
    public static bool IsPlainFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 200 && name == Path.GetFileName(name) && !name.StartsWith('.')
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.IndexOfAny(['/', '\\', ':']) < 0;
}

/// <summary>
/// The embedding models installed from Hugging Face (process-wide, read from the manifests in the models directory at start and updated by
/// installations and removals). <see cref="ModelCatalog.Find"/> resolves them, so profiles, estimates and the provider treat them like
/// catalog models. Ids start with <c>hf-</c> (no built-in id does).
/// </summary>
public static class HfEmbeddingModels
{
    public const string IdPrefix = "hf-";
    private static readonly ConcurrentDictionary<string, (CatalogModel Model, HfEmbeddingManifest Manifest)> Installed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The installed models, by display name.</summary>
    public static IReadOnlyList<CatalogModel> All => Installed.Values.Select(v => v.Model).OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();

    public static IReadOnlyList<HfEmbeddingManifest> Manifests => Installed.Values.Select(v => v.Manifest).OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();

    public static CatalogModel? Find(string id) => Installed.TryGetValue(id, out var entry) ? entry.Model : null;

    public static HfEmbeddingManifest? FindManifest(string id) => Installed.TryGetValue(id, out var entry) ? entry.Manifest : null;

    /// <summary>A model id of the Hugging Face kind (whether installed or not).</summary>
    public static bool IsHuggingFaceId(string? id) => id is not null && id.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Adds the models found in <paramref name="modelsDirectory"/> (folders with a valid manifest). Returns how many were found.</summary>
    public static int Load(string modelsDirectory)
    {
        var found = 0;
        try
        {
            if (!Directory.Exists(modelsDirectory)) return 0;
            foreach (var directory in Directory.EnumerateDirectories(modelsDirectory, IdPrefix + "*"))
            {
                if (Path.GetFileName(directory).Contains(".download-", StringComparison.Ordinal)) continue;
                if (HfEmbeddingManifest.TryRead(directory) is not { } manifest) continue;
                Register(manifest);
                found++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable models directory: no Hugging Face models (the catalog models report their own state).
        }
        return found;
    }

    public static CatalogModel Register(HfEmbeddingManifest manifest)
    {
        var model = manifest.ToCatalogModel();
        Installed[manifest.Id] = (model, manifest);
        return model;
    }

    public static bool Remove(string id) => Installed.TryRemove(id, out _);

    /// <summary><c>hf-</c>, lower-case letters, digits, dots and hyphens, at most 56 characters (profile ids derived from it stay below 64).</summary>
    public static bool IsValidId(string? id) =>
        id is { Length: > 3 and <= 56 } && id.StartsWith(IdPrefix, StringComparison.Ordinal) && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.');

    /// <summary>
    /// The model id of one ONNX file of a repository at one commit: a readable part (repository name and precision) and the first 8 hex
    /// characters of the SHA-256 of <c>org/name/path@commit</c>. A newer commit or another file is another model (its own folder and model
    /// key), so stored vectors always belong to exactly one set of weights.
    /// </summary>
    public static string ModelId(string repository, string onnxPath, string commit, string precision)
    {
        var name = repository[(repository.IndexOf('/') + 1)..];
        var readable = Slug($"{name}-{precision}");
        if (readable.Length > 38) readable = readable[..38].TrimEnd('-', '.');
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{repository}/{onnxPath}@{commit}")))[..8];
        return $"{IdPrefix}{readable}-{hash}";
    }

    private static string Slug(string value)
    {
        var text = new StringBuilder();
        foreach (var c in value.ToLowerInvariant())
        {
            var mapped = c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' ? c : '-';
            if (mapped == '-' && (text.Length == 0 || text[^1] == '-')) continue;
            text.Append(mapped);
        }
        return text.ToString().Trim('-', '.');
    }
}
