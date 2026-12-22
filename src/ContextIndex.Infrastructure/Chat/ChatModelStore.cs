// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat.Models;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>What a download writes next to the model file.</summary>
public sealed record ChatModelManifest
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string FileName { get; init; }
    public required long SizeBytes { get; init; }
    public required string Source { get; init; }
    public string? CatalogId { get; init; }
    public string? Repository { get; init; }
    public string? Revision { get; init; }
    public required string Sha256 { get; init; }
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
    public string? LicenseAcceptedBy { get; init; }
    public DateTimeOffset? LicenseAcceptedAt { get; init; }
    public DateTimeOffset InstalledAt { get; init; }
    public string? Quantization { get; init; }
}

/// <summary>
/// Installed chat models in <c>&lt;data&gt;/chat-models</c> (or <c>ContextIndex:Chat:ModelsDirectory</c>): one folder per model with the GGUF
/// file and the download manifest. Folders without a manifest (offline installation by copying a file) are listed as manual; symbolic links
/// and junctions are not followed.
/// </summary>
public sealed class ChatModelStore(DataPaths paths, ContextIndexOptions options, ILogger<ChatModelStore> logger) : IChatModelStore
{
    public const string ManifestFileName = "manifest.json";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string ModelsDirectory { get; } = string.IsNullOrWhiteSpace(options.Chat.ModelsDirectory)
        ? Path.Combine(paths.DataDirectory, "chat-models")
        : Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.Chat.ModelsDirectory));

    public IReadOnlyList<InstalledChatModel> List()
    {
        if (!Directory.Exists(ModelsDirectory)) return [];
        var result = new List<InstalledChatModel>();
        foreach (var directory in new DirectoryInfo(ModelsDirectory).EnumerateDirectories())
        {
            if (directory.Name.StartsWith('.') || directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            if (Read(directory) is { } model) result.Add(model);
        }
        return result.OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public InstalledChatModel? Find(string id)
    {
        // Folder names of manual installations may contain upper-case letters; only plain names (no separators, no traversal) are accepted.
        if (string.IsNullOrWhiteSpace(id) || id != Path.GetFileName(id) || id.StartsWith('.') || id.Contains("..", StringComparison.Ordinal)
            || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains('/') || id.Contains('\\')) return null;
        var directory = new DirectoryInfo(Path.Combine(ModelsDirectory, id));
        if (!string.Equals(directory.Parent?.FullName.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(ModelsDirectory).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase)) return null;
        if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        return Read(directory);
    }

    /// <summary>The folder of a model id (the id is sanitized; the result is always inside <see cref="ModelsDirectory"/>).</summary>
    public string DirectoryFor(string id)
    {
        var safe = ChatModelCatalog.SafeId(id);
        var path = Path.GetFullPath(Path.Combine(ModelsDirectory, safe));
        if (!path.StartsWith(Path.GetFullPath(ModelsDirectory) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid model id.");
        return path;
    }

    private InstalledChatModel? Read(DirectoryInfo directory)
    {
        try
        {
            var manifestFile = new FileInfo(Path.Combine(directory.FullName, ManifestFileName));
            ChatModelManifest? manifest = null;
            if (manifestFile.Exists && manifestFile.Length < 64 * 1024)
                manifest = JsonSerializer.Deserialize<ChatModelManifest>(File.ReadAllText(manifestFile.FullName), Json);
            FileInfo? file = null;
            if (manifest is not null && IsPlainName(manifest.FileName)) file = new FileInfo(Path.Combine(directory.FullName, manifest.FileName));
            // A multimodal projector (mmproj) is a helper of the model, never the model itself.
            file ??= directory.EnumerateFiles("*.gguf").Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && !ModelVision.IsProjectorFile(f.Name))
                .OrderByDescending(f => f.Length).FirstOrDefault();
            if (file is null || !file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            var projector = Projector(directory, file.Name);
            if (manifest is not null && manifest.SizeBytes == file.Length)
            {
                return new InstalledChatModel
                {
                    Id = directory.Name, DisplayName = manifest.DisplayName, FileName = file.Name, FilePath = file.FullName, SizeBytes = file.Length,
                    Source = manifest.Source, CatalogId = manifest.CatalogId, Repository = manifest.Repository, Revision = manifest.Revision, Sha256 = manifest.Sha256,
                    Verified = true, License = manifest.License, LicenseUrl = manifest.LicenseUrl, LicenseAcceptedBy = manifest.LicenseAcceptedBy,
                    LicenseAcceptedAt = manifest.LicenseAcceptedAt, InstalledAt = manifest.InstalledAt, Quantization = manifest.Quantization,
                    ProjectorFileName = projector,
                };
            }
            // Manual installation: matched to the catalog by file name and size only (verify computes the checksum).
            var catalog = ChatModelCatalog.Models.Concat(options.Chat.AdditionalCatalog)
                .FirstOrDefault(m => string.Equals(m.FileName, file.Name, StringComparison.OrdinalIgnoreCase) && m.SizeBytes == file.Length);
            return new InstalledChatModel
            {
                Id = directory.Name, DisplayName = catalog?.DisplayName ?? Path.GetFileNameWithoutExtension(file.Name), FileName = file.Name, FilePath = file.FullName,
                SizeBytes = file.Length, Source = ChatModelSources.Manual, CatalogId = catalog?.Id, Repository = catalog?.Repository, Revision = catalog?.Revision,
                Sha256 = catalog?.Sha256, Verified = false, License = catalog?.License, LicenseUrl = catalog?.LicenseUrl, InstalledAt = file.CreationTimeUtc,
                Quantization = catalog?.Quantization, ProjectorFileName = projector,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(ex, "Chat model folder {Folder} could not be read", LogText.OneLine(directory.FullName));
            return null;
        }
    }

    /// <summary>
    /// The multimodal projector next to the model file: a regular <c>*mmproj*.gguf</c> file in the model's folder (links are not followed); with
    /// several, the one whose name shares the most with the model file's name, then the largest. Null when there is none.
    /// </summary>
    internal static string? Projector(DirectoryInfo directory, string modelFileName) =>
        directory.EnumerateFiles("*.gguf")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && ModelVision.IsProjectorFile(f.Name) && f.Length > 0
                        && !string.Equals(f.Name, modelFileName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => CommonPrefix(f.Name, modelFileName)).ThenByDescending(f => f.Length).ThenBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => f.Name).FirstOrDefault();

    private static int CommonPrefix(string a, string b)
    {
        var length = 0;
        while (length < a.Length && length < b.Length && char.ToLowerInvariant(a[length]) == char.ToLowerInvariant(b[length])) length++;
        return length;
    }

    internal static bool IsPlainName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) && !name.Contains("..", StringComparison.Ordinal)
        && name.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}
