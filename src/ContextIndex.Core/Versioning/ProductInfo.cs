// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Reflection;
using System.Runtime.InteropServices;

namespace ContextIndex.Core.Versioning;

/// <summary>Release channel of a build.</summary>
public static class ReleaseChannels
{
    /// <summary>A release built from an approved tag without prerelease identifiers (vX.Y.Z).</summary>
    public const string Stable = "stable";
    /// <summary>A release built from an approved prerelease tag (vX.Y.Z-rc.1).</summary>
    public const string Prerelease = "prerelease";
    /// <summary>Any other build (local, CI, container built from source). Never offered or reported as a release.</summary>
    public const string Development = "dev";
}

/// <summary>Facts about the running build, read once from the assembly attributes written by the build (docs/VERSIONING.md).</summary>
/// <param name="Version">
/// The product version shown everywhere (web UI, API, MCP serverInfo, CLI): <c>1.2.3</c> or <c>1.3.0-rc.1</c> for releases,
/// <c>0.9.0-dev+&lt;short commit&gt;</c> for development builds.
/// </param>
/// <param name="Semantic">Parsed <see cref="Version"/> (always valid SemVer for builds of this repository).</param>
/// <param name="Commit">Full commit SHA of the source, when known.</param>
/// <param name="BuildTimestamp">UTC build time: given by the release workflow (commit time of the tag), else the assembly's file time.</param>
/// <param name="BuildTimestampApproximate">True when <paramref name="BuildTimestamp"/> is the assembly file time (development builds).</param>
/// <param name="Channel">One of <see cref="ReleaseChannels"/>.</param>
/// <param name="Repository">GitHub repository (<c>owner/name</c>) the release was built from; null for development builds.</param>
public sealed record ProductBuild(
    string Version,
    [property: System.Text.Json.Serialization.JsonIgnore] SemanticVersion Semantic,
    string? Commit,
    DateTimeOffset? BuildTimestamp,
    bool BuildTimestampApproximate,
    string Channel,
    string? Repository)
{
    public bool IsDevelopmentBuild => Channel == ReleaseChannels.Development;

    /// <summary>First 12 characters of <see cref="Commit"/>.</summary>
    public string? ShortCommit => Commit is { Length: > 12 } c ? c[..12] : Commit;

    /// <summary>One line for <c>--version</c> and logs, e.g. <c>ContextIndex 1.2.3 (stable, commit 0123456789ab, built 2026-11-20T10:00:00Z)</c>.</summary>
    public string Describe() =>
        $"ContextIndex {Version} ({Channel}" + (ShortCommit is null ? "" : $", commit {ShortCommit}") +
        (BuildTimestamp is { } t ? $", built {t.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}{(BuildTimestampApproximate ? " (file time)" : "")}" : "") + ")";
}

/// <summary>The running product's version information (<see cref="Current"/>) and the parser used for it.</summary>
public static class ProductInfo
{
    private static readonly Lazy<ProductBuild> current = new(() => Read(typeof(ProductInfo).Assembly));

    /// <summary>Build facts of this installation (all ContextIndex assemblies of a build carry the same version).</summary>
    public static ProductBuild Current => current.Value;

    /// <summary>The .NET runtime identifier the process runs on, e.g. <c>win-x64</c>, <c>linux-arm64</c>, <c>osx-arm64</c>.</summary>
    public static string RuntimeIdentifier => RuntimeInformation.RuntimeIdentifier;

    public static ProductBuild Read(Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal);
        DateTimeOffset? fileTime = null;
        try
        {
            if (!string.IsNullOrEmpty(assembly.Location)) fileTime = File.GetLastWriteTimeUtc(assembly.Location);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            fileTime = null;
        }
        return Parse(informational, metadata.GetValueOrDefault("ContextIndex.Channel"), metadata.GetValueOrDefault("ContextIndex.BuildTimestamp"),
            metadata.GetValueOrDefault("ContextIndex.Repository"), fileTime);
    }

    /// <summary>Builds <see cref="ProductBuild"/> from the raw attribute values (exposed for tests).</summary>
    public static ProductBuild Parse(string? informationalVersion, string? channel, string? buildTimestamp, string? repository, DateTimeOffset? fileTime)
    {
        var text = string.IsNullOrWhiteSpace(informationalVersion) ? "0.0.0-dev" : informationalVersion.Trim();
        var plus = text.IndexOf('+', StringComparison.Ordinal);
        var core = plus < 0 ? text : text[..plus];
        var build = plus < 0 ? null : text[(plus + 1)..];
        if (!SemanticVersion.TryParse(core, out var semantic)) semantic = SemanticVersion.Parse("0.0.0-dev");
        var commit = build is not null && build.Length is >= 7 and <= 64 && build.All(char.IsAsciiHexDigit) ? build.ToLowerInvariant() : null;
        var normalizedChannel = channel switch
        {
            ReleaseChannels.Stable when !semantic.IsPrerelease => ReleaseChannels.Stable,
            ReleaseChannels.Prerelease when semantic.IsPrerelease => ReleaseChannels.Prerelease,
            _ => ReleaseChannels.Development,
        };
        // Development builds carry the short commit in the version itself, so a dev build can never be mistaken for a release.
        var version = normalizedChannel == ReleaseChannels.Development && commit is not null
            ? semantic.Core + "+" + commit[..Math.Min(12, commit.Length)]
            : semantic.Core;
        DateTimeOffset? timestamp = DateTimeOffset.TryParse(buildTimestamp, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed : null;
        var approximate = timestamp is null && fileTime is not null;
        var repo = repository is not null && IsRepositoryName(repository) ? repository : null;
        return new ProductBuild(version, SemanticVersion.Parse(version), commit, timestamp ?? fileTime, approximate, normalizedChannel, repo);
    }

    /// <summary>GitHub repository names: <c>owner/name</c> of letters, digits, '-', '_' and '.'.</summary>
    public static bool IsRepositoryName(string value)
    {
        var parts = value.Split('/');
        return parts.Length == 2 && parts.All(p => p.Length is > 0 and <= 100 && p != "." && p != ".."
                                                    && p.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'));
    }
}
