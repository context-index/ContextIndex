// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Static description of a plugin assembly read from its metadata (no plugin code is executed).</summary>
public sealed record PluginMetadata(string AssemblyName, string? AssemblyVersion, string? InformationalVersion, IReadOnlyList<PluginEntryMetadata> EntryPoints);

/// <summary>
/// A public type implementing <c>IContextIndexPlugin</c>. <see cref="Id"/>, <see cref="DisplayName"/> and <see cref="Version"/>
/// are known when the property getters simply return a string constant (the usual <c>=&gt; "..."</c>); otherwise null.
/// </summary>
public sealed record PluginEntryMetadata(string TypeName, string? Id, string? DisplayName, string? Version);

/// <summary>
/// One discovered plugin: the main assembly and the files of its package. The main assembly bytes are kept so that a
/// subsequent load uses exactly the bytes that were hashed.
/// </summary>
public sealed class PluginPackage
{
    public required string RelativePath { get; init; }
    public required string FullPath { get; init; }
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
    public required IReadOnlyList<PluginFile> Dependencies { get; init; }
    public required string ManifestSha256 { get; init; }
    public PluginMetadata? Metadata { get; init; }
    internal byte[] Bytes { get; init; } = [];
    /// <summary>The package's <c>contextindex-plugin.json</c> (package folders only; root-level legacy packages have none), when readable.</summary>
    public Core.Plugins.PluginManifest? Manifest { get; init; }
    /// <summary>Why the manifest is unusable (unreadable or invalid), null when absent or valid.</summary>
    public IReadOnlyList<string> ManifestErrors { get; init; } = [];
    public bool HasManifestFile { get; init; }

    /// <summary>The plugin id an administrator has to confirm: the constant <c>Id</c> of the entry point, else the assembly name.</summary>
    public string ExpectedPluginId =>
        Metadata?.EntryPoints.Select(e => e.Id).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id))
        ?? Metadata?.AssemblyName ?? Path.GetFileNameWithoutExtension(RelativePath);

    public string? DisplayName => Metadata?.EntryPoints.Select(e => e.DisplayName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

    public string? Version =>
        Metadata?.EntryPoints.Select(e => e.Version).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))
        ?? Metadata?.InformationalVersion ?? Metadata?.AssemblyVersion;
}

public sealed record PluginScan(string Directory, IReadOnlyList<PluginPackage> Packages, IReadOnlyList<string> Warnings);

/// <summary>
/// Discovers plugin packages in the plugins directory without executing any plugin code. Only regular files inside the
/// directory are considered: symbolic links, junctions and other reparse points are skipped, so nothing outside the
/// directory can be reached. Files are read once and hashed; the main assembly's bytes are retained for loading.
/// </summary>
public static class PluginPackageScanner
{
    /// <summary>Largest file that is read (larger files are reported and ignored).</summary>
    public const long MaxFileBytes = 128L * 1024 * 1024;
    /// <summary>Upper bound of files considered per scan (protects against huge directories).</summary>
    public const int MaxFiles = 5000;
    public const int MaxPackages = 200;

    /// <summary>
    /// Package files covered by the approval: assemblies, native libraries, symbols, the files that decide what is loaded or how it is
    /// described (<c>*.deps.json</c>, <c>*.runtimeconfig.json</c>, the manifest, the legacy marker file), the publisher signature and the
    /// resource types a plugin package may contain (<c>.json</c>, <c>.xml</c>, <c>.txt</c>, <c>.md</c>, <c>LICENSE</c>, <c>NOTICE</c> - the
    /// same allow-list as <c>.cipkg</c> packages), because plugin code may read them.
    /// </summary>
    internal static bool IsPackageFile(string path)
    {
        var name = Path.GetFileName(path);
        return ContextIndex.Plugins.Signing.PluginPackageArchive.AllowedExtensions.Contains(Path.GetExtension(name))
               || ContextIndex.Plugins.Signing.PluginPackageArchive.AllowedNames.Contains(name)
               || name.EndsWith(".contextindex-plugin", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Directories whose name starts with a dot are never part of a package: the installer keeps its staging and removal areas there
    /// (<c>.staging</c>, <c>.trash</c>), and packages cannot contain hidden entries.
    /// </summary>
    internal static bool IsInHiddenDirectory(string root, string fullPath) =>
        Path.GetRelativePath(root, fullPath).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).SkipLast(1).Any(s => s.StartsWith('.'));

    public static PluginScan Scan(string directory, ILogger logger)
    {
        var warnings = new List<string>();
        if (!Directory.Exists(directory)) return new PluginScan(directory, [], warnings);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
            MatchType = MatchType.Simple,
        };
        var files = new List<(string Full, string Relative, byte[] Bytes, string Hash)>();
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*", options))
        {
            if (!IsPackageFile(file) || IsInHiddenDirectory(root, file)) continue;
            if (++count > MaxFiles)
            {
                warnings.Add($"More than {MaxFiles} files in the plugins directory; the remaining files were ignored.");
                break;
            }
            var full = Path.GetFullPath(file);
            if (!IsInside(root, full)) continue; // defense in depth (reparse points are already skipped)
            var relative = Relative(root, full);
            try
            {
                var info = new FileInfo(full);
                if (info.Length > MaxFileBytes)
                {
                    warnings.Add($"{relative} is larger than {MaxFileBytes / (1024 * 1024)} MB and was ignored.");
                    continue;
                }
                var bytes = File.ReadAllBytes(full);
                files.Add((full, relative, bytes, Hash(bytes)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Cannot read plugin file {File}", relative);
                warnings.Add($"{relative} cannot be read.");
            }
        }

        var candidates = new List<(string Full, string Relative, byte[] Bytes, string Hash, PluginMetadata? Metadata)>();
        foreach (var file in files.Where(f => f.Full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            var metadata = PluginMetadataReader.TryRead(file.Bytes);
            if (metadata is null) continue; // native or invalid image: only relevant as a dependency
            // In a package folder with a manifest only assemblies with entry points are plugins (libraries such as
            // ContextIndex.Plugins.Licensing are dependencies); legacy folders also list assemblies that look like plugins.
            var inManifestFolder = !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(file.Full)!), root, StringComparison.OrdinalIgnoreCase)
                                   && File.Exists(Path.Combine(Path.GetDirectoryName(file.Full)!, Core.Plugins.PluginSdk.ManifestFileName));
            if (metadata.EntryPoints.Count > 0 || (!inManifestFolder && LooksLikePlugin(file.Full, metadata.AssemblyName)))
                candidates.Add((file.Full, file.Relative, file.Bytes, file.Hash, metadata));
        }
        if (candidates.Count > MaxPackages)
        {
            warnings.Add($"More than {MaxPackages} plugin assemblies found; only the first {MaxPackages} are listed.");
            candidates = candidates.OrderBy(c => c.Relative, StringComparer.Ordinal).Take(MaxPackages).ToList();
        }
        var mainFiles = new HashSet<string>(candidates.Select(c => c.Full), StringComparer.OrdinalIgnoreCase);
        var packages = new List<PluginPackage>();
        foreach (var candidate in candidates.OrderBy(c => c.Relative, StringComparer.Ordinal))
        {
            var packageDirectory = Path.GetDirectoryName(candidate.Full)!;
            var atRoot = string.Equals(Path.TrimEndingDirectorySeparator(packageDirectory), root, StringComparison.OrdinalIgnoreCase);
            var dependencies = files
                .Where(f => !mainFiles.Contains(f.Full))
                .Where(f => atRoot
                    ? string.Equals(Path.GetDirectoryName(f.Full), packageDirectory, StringComparison.OrdinalIgnoreCase)
                    : IsInside(packageDirectory, f.Full))
                .Select(f => new PluginFile(f.Relative, f.Hash, f.Bytes.LongLength))
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ToList();
            var manifestFile = atRoot ? default : files.FirstOrDefault(f =>
                string.Equals(Path.GetDirectoryName(f.Full), packageDirectory, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(f.Full).Equals(Core.Plugins.PluginSdk.ManifestFileName, StringComparison.OrdinalIgnoreCase));
            var (manifest, manifestErrors) = manifestFile.Full is null ? (null, (IReadOnlyList<string>)[])
                : ReadManifest(manifestFile.Bytes, packageDirectory, files.Where(f => IsInside(packageDirectory, f.Full)).Select(f => (f.Full, f.Hash)));
            packages.Add(new PluginPackage
            {
                Manifest = manifest,
                ManifestErrors = manifestErrors,
                HasManifestFile = manifestFile.Full is not null,
                RelativePath = candidate.Relative,
                FullPath = candidate.Full,
                Sha256 = candidate.Hash,
                SizeBytes = candidate.Bytes.LongLength,
                Dependencies = dependencies,
                ManifestSha256 = ManifestHash(candidate.Relative, candidate.Hash, dependencies),
                Metadata = candidate.Metadata,
                Bytes = candidate.Bytes,
            });
        }
        return new PluginScan(root, packages, warnings);
    }

    /// <summary>Parses and validates a manifest; publisher-declared file hashes must match the package files exactly.</summary>
    private static (Core.Plugins.PluginManifest?, IReadOnlyList<string>) ReadManifest(byte[] bytes, string packageDirectory,
        IEnumerable<(string Full, string Hash)> packageFiles)
    {
        var manifest = Core.Plugins.PluginManifestReader.Parse(bytes, out var error);
        if (manifest is null) return (null, [error ?? "The manifest cannot be read."]);
        var errors = Core.Plugins.PluginManifestReader.Validate(manifest).ToList();
        if (manifest.Files.Count > 0)
        {
            var actual = packageFiles
                .Where(f => !Path.GetFileName(f.Full).Equals(Core.Plugins.PluginSdk.ManifestFileName, StringComparison.OrdinalIgnoreCase)
                            && !Path.GetFileName(f.Full).Equals(ContextIndex.Plugins.Signing.PluginPackageArchive.SignatureFileName, StringComparison.Ordinal))
                .ToDictionary(f => Path.GetRelativePath(packageDirectory, f.Full).Replace('\\', '/'), f => f.Hash, StringComparer.Ordinal);
            foreach (var declared in manifest.Files.Where(f => f.Path is not null))
            {
                if (!actual.TryGetValue(declared.Path!, out var hash)) errors.Add($"files: {declared.Path} is declared but missing.");
                else if (!string.Equals(hash, declared.Sha256, StringComparison.Ordinal)) errors.Add($"files: {declared.Path} does not match its declared SHA-256.");
            }
            foreach (var extra in actual.Keys.Except(manifest.Files.Select(f => f.Path ?? ""), StringComparer.Ordinal))
                errors.Add($"files: {extra} is part of the package but not declared.");
        }
        return (manifest, errors);
    }

    /// <summary>SHA-256 over the canonical manifest: one "path TAB sha256" line per file (main assembly first, then by path).</summary>
    public static string ManifestHash(string mainPath, string mainHash, IEnumerable<PluginFile> dependencies)
    {
        var text = new StringBuilder();
        text.Append(mainPath).Append('\t').Append(mainHash).Append('\n');
        foreach (var file in dependencies.OrderBy(d => d.Path, StringComparer.Ordinal))
            text.Append(file.Path).Append('\t').Append(file.Sha256).Append('\n');
        return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }

    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>
    /// True when <paramref name="path"/> lies inside <paramref name="directory"/>, comparing link-resolved locations: a
    /// symbolic link inside the directory that points elsewhere is outside, and a directory reached through a link (macOS
    /// /var -> /private/var, a symlinked data directory) still contains its files.
    /// </summary>
    internal static bool IsInside(string directory, string path)
    {
        var resolvedDirectory = ContextIndex.Modules.Projects.SourcePathPolicy.Canonical(directory) ?? Path.GetFullPath(directory);
        var resolvedPath = ContextIndex.Modules.Projects.SourcePathPolicy.Canonical(path);
        if (resolvedPath is null) return false;
        var prefix = Path.TrimEndingDirectorySeparator(resolvedDirectory) + Path.DirectorySeparatorChar;
        return resolvedPath.StartsWith(prefix, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string Relative(string root, string full) => Path.GetRelativePath(root, full).Replace('\\', '/');

    private static bool LooksLikePlugin(string file, string assemblyName) =>
        assemblyName.Contains("Plugin", StringComparison.OrdinalIgnoreCase)
        || assemblyName.StartsWith("ContextIndex.Samples.", StringComparison.Ordinal)
        || File.Exists(Path.ChangeExtension(file, ".contextindex-plugin"));
}

/// <summary>
/// Reads plugin metadata with <see cref="System.Reflection.Metadata"/> only (the assembly is never loaded or executed):
/// assembly name and versions, public types implementing <c>ContextIndex.Core.Plugins.IContextIndexPlugin</c>, and the
/// string constants their <c>Id</c>/<c>DisplayName</c>/<c>Version</c> getters return.
/// </summary>
public static class PluginMetadataReader
{
    private const int MaxText = 200;

    public static PluginMetadata? TryRead(byte[] bytes)
    {
        try
        {
            using var pe = new PEReader(ImmutableCollectionsMarshal.AsImmutableArray(bytes));
            if (!pe.HasMetadata) return null;
            var md = pe.GetMetadataReader();
            if (!md.IsAssembly) return null;
            var assembly = md.GetAssemblyDefinition();
            string? informational = null;
            foreach (var handle in assembly.GetCustomAttributes())
            {
                var attribute = md.GetCustomAttribute(handle);
                if (AttributeTypeName(md, attribute) == "System.Reflection.AssemblyInformationalVersionAttribute")
                    informational = ReadSingleStringArgument(md, attribute);
            }
            var entries = new List<PluginEntryMetadata>();
            foreach (var typeHandle in md.TypeDefinitions)
            {
                var type = md.GetTypeDefinition(typeHandle);
                var visibility = type.Attributes & TypeAttributes.VisibilityMask;
                if (visibility is not (TypeAttributes.Public or TypeAttributes.NestedPublic)) continue;
                if ((type.Attributes & (TypeAttributes.Abstract | TypeAttributes.Interface)) != 0) continue;
                if (!ImplementsPlugin(md, typeHandle, 0)) continue;
                entries.Add(new PluginEntryMetadata(
                    Clean(md.GetString(type.Namespace) + "." + md.GetString(type.Name))!,
                    ConstantProperty(pe, md, typeHandle, "Id"),
                    ConstantProperty(pe, md, typeHandle, "DisplayName"),
                    ConstantProperty(pe, md, typeHandle, "Version")));
                if (entries.Count >= 20) break;
            }
            return new PluginMetadata(Clean(md.GetString(assembly.Name))!, assembly.Version.ToString(), Clean(informational), entries);
        }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static bool ImplementsPlugin(MetadataReader md, TypeDefinitionHandle handle, int depth)
    {
        if (depth > 16) return false;
        var type = md.GetTypeDefinition(handle);
        foreach (var implementation in type.GetInterfaceImplementations())
        {
            var iface = md.GetInterfaceImplementation(implementation).Interface;
            if (iface.Kind == HandleKind.TypeReference)
            {
                var reference = md.GetTypeReference((TypeReferenceHandle)iface);
                if (md.GetString(reference.Name) == "IContextIndexPlugin" && md.GetString(reference.Namespace) == "ContextIndex.Core.Plugins") return true;
            }
        }
        // Base classes declared in the same assembly.
        return type.BaseType.Kind == HandleKind.TypeDefinition && ImplementsPlugin(md, (TypeDefinitionHandle)type.BaseType, depth + 1);
    }

    private static string? ConstantProperty(PEReader pe, MetadataReader md, TypeDefinitionHandle typeHandle, string name)
    {
        for (var depth = 0; depth < 16 && !typeHandle.IsNil; depth++)
        {
            var type = md.GetTypeDefinition(typeHandle);
            foreach (var propertyHandle in type.GetProperties())
            {
                var property = md.GetPropertyDefinition(propertyHandle);
                var propertyName = md.GetString(property.Name);
                if (propertyName != name && !propertyName.EndsWith("." + name, StringComparison.Ordinal)) continue;
                var getter = property.GetAccessors().Getter;
                if (getter.IsNil) continue;
                var method = md.GetMethodDefinition(getter);
                if (method.RelativeVirtualAddress == 0) continue;
                var value = ConstantString(md, pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes());
                if (value is not null) return Clean(value);
            }
            typeHandle = type.BaseType.Kind == HandleKind.TypeDefinition ? (TypeDefinitionHandle)type.BaseType : default;
        }
        return null;
    }

    /// <summary>Recognizes getters that only return a string literal (release and debug code shapes).</summary>
    private static string? ConstantString(MetadataReader md, byte[]? il)
    {
        if (il is null) return null;
        var i = 0;
        while (i < il.Length && il[i] == 0x00) i++; // nop
        if (i + 5 > il.Length || il[i] != 0x72) return null; // ldstr
        var token = BitConverter.ToInt32(il, i + 1);
        i += 5;
        while (i < il.Length && il[i] == 0x00) i++;
        var returnsDirectly = i < il.Length && il[i] == 0x2A; // ret
        // stloc.0; br.s +0; ldloc.0; ret (debug builds of block-bodied getters)
        var returnsViaLocal = i + 5 <= il.Length && il[i] == 0x0A && il[i + 1] == 0x2B && il[i + 2] == 0x00 && il[i + 3] == 0x06 && il[i + 4] == 0x2A;
        if (!returnsDirectly && !returnsViaLocal) return null;
        if ((token >>> 24) != 0x70) return null; // user string token
        return md.GetUserString(MetadataTokens.UserStringHandle(token & 0x00FFFFFF));
    }

    private static string? AttributeTypeName(MetadataReader md, CustomAttribute attribute)
    {
        EntityHandle type;
        if (attribute.Constructor.Kind == HandleKind.MemberReference) type = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
        else if (attribute.Constructor.Kind == HandleKind.MethodDefinition) type = md.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
        else return null;
        return type.Kind switch
        {
            HandleKind.TypeReference => md.GetString(md.GetTypeReference((TypeReferenceHandle)type).Namespace) + "." + md.GetString(md.GetTypeReference((TypeReferenceHandle)type).Name),
            HandleKind.TypeDefinition => md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)type).Namespace) + "." + md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)type).Name),
            _ => null,
        };
    }

    private static string? ReadSingleStringArgument(MetadataReader md, CustomAttribute attribute)
    {
        var blob = md.GetBlobReader(attribute.Value);
        if (blob.Length < 2 || blob.ReadUInt16() != 1) return null; // prolog
        return blob.ReadSerializedString();
    }

    /// <summary>Removes control characters and limits the length of strings taken from untrusted metadata.</summary>
    private static string? Clean(string? value)
    {
        if (value is null) return null;
        var cleaned = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length > MaxText ? cleaned[..MaxText] : cleaned;
    }
}
