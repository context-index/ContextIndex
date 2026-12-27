// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Projects;

namespace ContextIndex.Infrastructure.Portability;

/// <summary>A source folder as the exporting installation had it. The path is information only: it is never used on import.</summary>
public sealed record BundleFolder(Guid Id, string Name, string Path, SourceKind Kind, bool Enabled, List<string> IncludeExtensions,
    List<string> ExcludePatterns, GitMode GitMode, string? GitRef, string? RemoteUrl, KnowledgeScope Scope, bool RespectGitIgnore, int MaxFileSizeKb);

public sealed record BundleProject(string Id, string Name, string? Description, bool Enabled, IndexingMode IndexingMode, int? IntervalMinutes,
    int? MaxFileSizeKb, List<BundleFolder> Folders);

/// <summary>
/// The identity of the vector space of the bundled vectors, with the vectors of the probe texts as the exporting server computed them.
/// Endpoints of model servers are deliberately not part of it: an import uses only endpoints configured on the importing server.
/// </summary>
public sealed record BundleEmbedding
{
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    public string? Revision { get; init; }
    public string ModelKey { get; init; } = "";
    public int Dimensions { get; init; }
    public string? CatalogModelId { get; init; }
    public string? Variant { get; init; }
    public string? Precision { get; init; }
    public string ProbeVersion { get; init; } = "";
    /// <summary>float32 little-endian, base64 (one vector per probe text); null when the model could not be run at export time.</summary>
    public string? ProbeVectors { get; init; }
}

public sealed record BundleCounts(long Documents, long Chunks, long Sections, long Entities, long Relations, long Vectors, string DocumentFingerprint);

public sealed record ProjectBundleManifest
{
    public const string FormatName = "contextindex-project-bundle";
    public const int CurrentFormatVersion = 1;

    public string Format { get; init; } = FormatName;
    public int FormatVersion { get; init; } = CurrentFormatVersion;
    public string ProductVersion { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public int KnowledgeSchemaVersion { get; init; }
    public BundleProject Project { get; init; } = null!;
    /// <summary>Null: the project had no semantic search; the bundle holds no vectors.</summary>
    public BundleEmbedding? Embedding { get; init; }
    public List<string> AnalyzerFingerprints { get; init; } = [];
    public BundleCounts Counts { get; init; } = null!;
    public long DataBytes { get; init; }
    public string DataSha256 { get; init; } = "";
}

/// <summary>Why a bundle cannot be read or imported (<see cref="Code"/> is stable; the dashboard translates it).</summary>
public sealed class ProjectBundleException(string code, string message) : InvalidOperationException(message)
{
    public const string Invalid = "invalid-bundle";
    public const string TooLarge = "bundle-too-large";
    public const string Damaged = "bundle-damaged";
    public const string SchemaNewer = "schema-newer";
    public const string NotImportable = "not-importable";
    public const string NotExportable = "not-exportable";

    public string Code { get; } = code;
}

/// <summary>The bundle file: a zip with exactly <c>manifest.json</c> and <c>knowledge.db</c> (a SQLite file of one project).</summary>
public static class ProjectBundleFile
{
    public const string ManifestEntry = "manifest.json";
    public const string DataEntry = "knowledge.db";
    public const string Extension = ".ciproject";
    private const long MaxManifestBytes = 4 * 1024 * 1024;
    /// <summary>The largest bundle and the largest database inside one (a decompression bomb stops here or at the free disk space).</summary>
    public const long MaxBytes = 64L * 1024 * 1024 * 1024;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task WriteAsync(string file, ProjectBundleManifest manifest, string database, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        await using (var entry = zip.CreateEntry(ManifestEntry).Open())
            await JsonSerializer.SerializeAsync(entry, manifest, Json, cancellationToken);
        await using (var entry = zip.CreateEntry(DataEntry, CompressionLevel.Fastest).Open())
        await using (var data = File.OpenRead(database))
            await data.CopyToAsync(entry, cancellationToken);
    }

    public static async Task<string> HashAsync(string file, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    /// <summary>Reads the manifest and writes the database to <paramref name="database"/>, checking its size and checksum.</summary>
    public static async Task<ProjectBundleManifest> ReadAsync(string file, string database, CancellationToken cancellationToken)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(file);
        }
        catch (InvalidDataException)
        {
            throw new ProjectBundleException(ProjectBundleException.Invalid, "The file is not a project bundle.");
        }
        using (zip)
        {
            var manifestEntry = zip.Entries.Count == 2 ? zip.GetEntry(ManifestEntry) : null;
            var dataEntry = zip.Entries.Count == 2 ? zip.GetEntry(DataEntry) : null;
            if (manifestEntry is null || dataEntry is null || manifestEntry.Length > MaxManifestBytes)
                throw new ProjectBundleException(ProjectBundleException.Invalid, "The file is not a project bundle.");
            ProjectBundleManifest? manifest;
            try
            {
                await using var stream = manifestEntry.Open();
                manifest = await JsonSerializer.DeserializeAsync<ProjectBundleManifest>(stream, Json, cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                throw new ProjectBundleException(ProjectBundleException.Invalid, "The bundle's manifest cannot be read.");
            }
            if (manifest is not { Format: ProjectBundleManifest.FormatName, Project: not null, Counts: not null }
                || manifest.Project.Folders is null || manifest.Project.Folders.Any(f => f is null || f.Name is null || f.IncludeExtensions is null || f.ExcludePatterns is null)
                || manifest.Project.Id is null || manifest.Project.Name is null)
                throw new ProjectBundleException(ProjectBundleException.Invalid, "The bundle's manifest is not complete.");
            if (manifest.FormatVersion != ProjectBundleManifest.CurrentFormatVersion)
                throw new ProjectBundleException(ProjectBundleException.SchemaNewer, "The bundle was written by a newer ContextIndex version: update this server first.");
            if (dataEntry.Length != manifest.DataBytes)
                throw new ProjectBundleException(ProjectBundleException.Damaged, "The bundle is damaged: the database has another size than the manifest says.");
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(database))!).AvailableFreeSpace;
            if (dataEntry.Length > MaxBytes || dataEntry.Length > free / 2)
                throw new ProjectBundleException(ProjectBundleException.TooLarge, "The bundle's database is too large for the free disk space of this server.");
            try
            {
                // ZipArchive stops at the declared length of an entry, which was checked above.
                await using var source = dataEntry.Open();
                await using var target = new FileStream(database, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await source.CopyToAsync(target, cancellationToken);
            }
            catch (InvalidDataException)
            {
                throw new ProjectBundleException(ProjectBundleException.Damaged, "The bundle is damaged: its database cannot be unpacked.");
            }
            if (!string.Equals(await HashAsync(database, cancellationToken), manifest.DataSha256, StringComparison.OrdinalIgnoreCase))
                throw new ProjectBundleException(ProjectBundleException.Damaged, "The bundle is damaged: the database checksum does not match.");
            return manifest;
        }
    }
}
