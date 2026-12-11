// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.CodeAnalysis;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Metadata references for the semantic model: the running process' trusted platform assemblies plus, when installed,
/// the ASP.NET Core shared framework that best matches the running runtime. Loaded once per process (thread-safe).
/// </summary>
internal static class CSharpMetadataReferences
{
    private static readonly Lazy<ReferenceSet> Cached = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public static IReadOnlyList<MetadataReference> References => Cached.Value.References;

    /// <summary>True when ASP.NET Core assemblies (e.g. <c>Microsoft.AspNetCore.Mvc.Core</c>) are referenced.</summary>
    public static bool HasAspNetCore => Cached.Value.HasAspNetCore;

    /// <summary>Directory of the ASP.NET Core shared framework that was added, if any.</summary>
    public static string? AspNetCoreDirectory => Cached.Value.AspNetCoreDirectory;

    private sealed record ReferenceSet(IReadOnlyList<MetadataReference> References, bool HasAspNetCore, string? AspNetCoreDirectory);

    private static ReferenceSet Load()
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) byName.TryAdd(Path.GetFileName(path), path);
            }
        }

        var aspNetDirectory = FindAspNetCoreDirectory();
        if (aspNetDirectory is not null)
        {
            try
            {
                foreach (var path in Directory.EnumerateFiles(aspNetDirectory, "*.dll"))
                    byName.TryAdd(Path.GetFileName(path), path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                aspNetDirectory = null;
            }
        }

        var references = new List<MetadataReference>(byName.Count);
        foreach (var path in byName.Values.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (File.Exists(path)) references.Add(MetadataReference.CreateFromFile(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
            {
                // Native or unreadable images are simply not referenced.
            }
        }
        var hasAspNet = byName.ContainsKey("Microsoft.AspNetCore.Mvc.Core.dll");
        return new ReferenceSet(references, hasAspNet, aspNetDirectory);
    }

    /// <summary>
    /// Locates <c>shared/Microsoft.AspNetCore.App/{version}</c> next to the running <c>Microsoft.NETCore.App</c>:
    /// exact version first, then the highest patch of the same major.minor, then the highest of the same major.
    /// </summary>
    internal static string? FindAspNetCoreDirectory()
    {
        try
        {
            var coreLib = typeof(object).Assembly.Location;
            if (string.IsNullOrEmpty(coreLib)) return null;
            var runtimeDir = new DirectoryInfo(Path.GetDirectoryName(coreLib)!);
            var sharedDir = runtimeDir.Parent?.Parent;
            if (runtimeDir.Parent is null || sharedDir is null
                || !string.Equals(runtimeDir.Parent.Name, "Microsoft.NETCore.App", StringComparison.OrdinalIgnoreCase)) return null;
            var aspRoot = new DirectoryInfo(Path.Combine(sharedDir.FullName, "Microsoft.AspNetCore.App"));
            if (!aspRoot.Exists) return null;

            var runtimeVersion = ParseVersion(runtimeDir.Name) ?? new Version(Environment.Version.Major, Environment.Version.Minor, Environment.Version.Build);
            var candidates = aspRoot.GetDirectories()
                .Select(d => (Dir: d, Version: ParseVersion(d.Name)))
                .Where(c => c.Version is not null && File.Exists(Path.Combine(c.Dir.FullName, "Microsoft.AspNetCore.dll")))
                .ToList();
            var best = candidates.FirstOrDefault(c => c.Version == runtimeVersion).Dir
                ?? candidates.Where(c => c.Version!.Major == runtimeVersion.Major && c.Version.Minor == runtimeVersion.Minor)
                    .OrderByDescending(c => c.Version).Select(c => c.Dir).FirstOrDefault()
                ?? candidates.Where(c => c.Version!.Major == runtimeVersion.Major)
                    .OrderByDescending(c => c.Version).Select(c => c.Dir).FirstOrDefault();
            return best?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return null;
        }
    }

    private static Version? ParseVersion(string name)
    {
        var dash = name.IndexOf('-', StringComparison.Ordinal);
        var core = dash < 0 ? name : name[..dash];
        return Version.TryParse(core, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
    }
}
