// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Plugins.Signing;

/// <summary>The private key used to sign a package (only ever on the publisher's machine).</summary>
public sealed record PackageSigningKey(string PrivateKeyPem, string Publisher, string? Password = null);

/// <summary>
/// Builds <c>.cipkg</c> packages from a plugin's build output folder (which must contain <c>contextindex-plugin.json</c>) and signs
/// them. The archive is deterministic: entries in path order with a fixed timestamp, so the same files give the same package.
/// </summary>
public static class PluginPackageBuilder
{
    private static readonly DateTimeOffset FixedTimestamp = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Creates a package from <paramref name="sourceDirectory"/>; signs it when a key is given. Returns the manifest.</summary>
    public static PluginManifest Create(string sourceDirectory, Stream output, PackageSigningKey? key = null, DateTimeOffset? signedAt = null)
    {
        var files = PluginPackageArchive.HashDirectory(sourceDirectory);
        var manifest = ReadManifest(Path.Combine(sourceDirectory, PluginPackageArchive.ManifestFileName));
        foreach (var file in files)
        {
            var name = file.Path[(file.Path.LastIndexOf('/') + 1)..];
            if (!PluginPackageArchive.AllowedNames.Contains(name) && !PluginPackageArchive.AllowedExtensions.Contains(Path.GetExtension(name)))
                throw new PluginPackageException($"'{file.Path}' has a file type that is not allowed in plugin packages; remove it from the folder.");
        }
        var signature = key is null ? null : PackageSigner.Sign(files.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal),
            manifest.Id!, manifest.Version!, key.Publisher, key.PrivateKeyPem, key.Password, signedAt);
        Write(output, files.Select(f => (f.Path, (Func<Stream>)(() => File.OpenRead(Path.Combine(sourceDirectory, f.Path.Replace('/', Path.DirectorySeparatorChar)))))), signature);
        return manifest;
    }

    /// <summary>Signs (or re-signs) an existing package: validates it, then writes it again with a new signature.</summary>
    public static PluginManifest Sign(Stream package, Stream output, PackageSigningKey key, DateTimeOffset? signedAt = null)
    {
        var staging = Path.Combine(Path.GetTempPath(), "cipkg-" + Guid.NewGuid().ToString("N"));
        try
        {
            var contents = PluginPackageArchive.Read(package, staging);
            var manifest = ParseManifest(contents.Manifest);
            var signature = PackageSigner.Sign(contents.Hashes, manifest.Id!, manifest.Version!, key.Publisher, key.PrivateKeyPem, key.Password, signedAt);
            Write(output, contents.Files.Select(f => (f.Path, (Func<Stream>)(() => File.OpenRead(Path.Combine(staging, f.Path.Replace('/', Path.DirectorySeparatorChar)))))), signature);
            return manifest;
        }
        finally
        {
            try { Directory.Delete(staging, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Reads and validates a manifest file (structure only; host compatibility is checked by the host).</summary>
    public static PluginManifest ReadManifest(string path)
    {
        if (!File.Exists(path)) throw new PluginPackageException($"'{PluginPackageArchive.ManifestFileName}' is missing in the package folder.");
        return ParseManifest(File.ReadAllBytes(path));
    }

    public static PluginManifest ParseManifest(byte[] bytes)
    {
        var manifest = PluginManifestReader.Parse(bytes, out var error) ?? throw new PluginPackageException(error ?? "The manifest cannot be read.");
        var errors = PluginManifestReader.Validate(manifest);
        if (errors.Count > 0) throw new PluginPackageException("The manifest is invalid: " + string.Join(" ", errors.Take(5)));
        return manifest;
    }

    private static void Write(Stream output, IEnumerable<(string Path, Func<Stream> Open)> files, byte[]? signature)
    {
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (path, open) in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
            entry.LastWriteTime = FixedTimestamp;
            entry.ExternalAttributes = unchecked((int)(0x81A4u << 16)); // regular file, rw-r--r--
            using var source = open();
            using var target = entry.Open();
            source.CopyTo(target);
        }
        if (signature is null) return;
        var signatureEntry = archive.CreateEntry(PluginPackageArchive.SignatureFileName, CompressionLevel.Optimal);
        signatureEntry.LastWriteTime = FixedTimestamp;
        signatureEntry.ExternalAttributes = unchecked((int)(0x81A4u << 16));
        using var stream = signatureEntry.Open();
        stream.Write(signature);
    }
}
