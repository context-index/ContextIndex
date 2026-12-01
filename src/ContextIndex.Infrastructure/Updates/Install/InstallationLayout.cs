// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>
/// The folder of an archive installation (scripts/release/build-artifact.sh): <c>&lt;root&gt;/web/ContextIndex.Web(.exe)</c>,
/// <c>&lt;root&gt;/cli/contextindex(.exe)</c> and <c>&lt;root&gt;/VERSION</c>. Recognised from the web host's own folder; anything else
/// (a build from source, <c>dotnet run</c>, a .NET tool, an unusual layout) cannot be updated from the application.
/// </summary>
/// <param name="Root">The real installation folder (symbolic links resolved).</param>
/// <param name="LinkPath">Linux/macOS: the symbolic link (<c>current</c>) the service starts through, when there is one.</param>
public sealed record InstallationLayout(string Root, string? LinkPath)
{
    public const string WebFolder = "web";
    public const string CliFolder = "cli";
    public const string VersionFile = "VERSION";

    public string Parent => Path.GetDirectoryName(Root) ?? Root;
    public string Name => Path.GetFileName(Root);
    public string Strategy => LinkPath is null ? InstallStrategies.Swap : InstallStrategies.Link;

    public static InstallationLayout? Detect(string baseDirectory) => Detect(baseDirectory, OperatingSystem.IsWindows());

    public static InstallationLayout? Detect(string baseDirectory, bool windows)
    {
        string web;
        try
        {
            web = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
        if (!string.Equals(Path.GetFileName(web), WebFolder, StringComparison.OrdinalIgnoreCase)) return null;
        var candidate = Path.GetDirectoryName(web);
        if (string.IsNullOrEmpty(candidate) || !IsInstallation(candidate)) return null;
        if (windows) return new InstallationLayout(candidate, null);
        try
        {
            // Started through the link itself (/opt/contextindex/current/web), or through the real folder that a sibling "current" points at.
            var info = new DirectoryInfo(candidate);
            if (info.LinkTarget is not null)
                return info.ResolveLinkTarget(returnFinalTarget: true) is DirectoryInfo { Exists: true } target
                    ? new InstallationLayout(Path.TrimEndingDirectorySeparator(target.FullName), candidate) : null;
            var parent = Path.GetDirectoryName(candidate);
            if (parent is not null)
            {
                var current = new DirectoryInfo(Path.Combine(parent, "current"));
                if (current.LinkTarget is not null && current.ResolveLinkTarget(returnFinalTarget: true) is DirectoryInfo resolved
                    && string.Equals(Path.TrimEndingDirectorySeparator(resolved.FullName), candidate, StringComparison.Ordinal))
                    return new InstallationLayout(candidate, current.FullName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable link: treat the folder as a plain installation.
        }
        return new InstallationLayout(candidate, null);
    }

    public static bool IsInstallation(string root) =>
        File.Exists(Path.Combine(root, VersionFile)) && Directory.Exists(Path.Combine(root, WebFolder)) && Directory.Exists(Path.Combine(root, CliFolder));

    public static string WebExecutable(string root, bool windows) => Path.Combine(root, WebFolder, windows ? "ContextIndex.Web.exe" : "ContextIndex.Web");
    public static string CliExecutable(string root, bool windows) => Path.Combine(root, CliFolder, windows ? "contextindex.exe" : "contextindex");

    /// <summary>Where the new version is extracted: next to the installation, so that the switch is a rename on the same volume.</summary>
    public string StagedRootFor(string version, string runtimeIdentifier) => Strategy == InstallStrategies.Link
        ? Unique(Path.Combine(Parent, $"contextindex-{Segment(version)}-{Segment(runtimeIdentifier)}"))
        : Path.Combine(Parent, $"{Name}.update-{Segment(version)}");

    /// <summary>Where the previous version is kept (swap strategy; the link strategy keeps it in its own folder).</summary>
    public string PreviousRootFor(string version) => Strategy == InstallStrategies.Link ? Root : Unique(Path.Combine(Parent, $"{Name}.previous-{Segment(version)}"));

    /// <summary>Where a new version that did not start is moved by the rollback (swap strategy).</summary>
    public static string FailedRootFor(string root, string version) =>
        Unique(Path.Combine(Path.GetDirectoryName(root) ?? root, $"{Path.GetFileName(root)}.failed-{Segment(version)}"));

    public static string Segment(string value) => new(value.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_').ToArray());

    private static string Unique(string path)
    {
        var candidate = path;
        for (var i = 2; Directory.Exists(candidate) || File.Exists(candidate); i++) candidate = $"{path}-{i}";
        return candidate;
    }
}

/// <summary>
/// The marker <c>.contextindex-update.json</c> in the new version's folder: how the new version finds out, before anything else, that it
/// was just installed, how often it has tried to start, and how to put the previous version back. Written by the version that installs
/// (format 1, read tolerantly by newer versions); removed when the new version confirmed its start or was rolled back.
/// </summary>
public sealed record InstallMarker
{
    public const string FileName = ".contextindex-update.json";
    /// <summary>A new version that has not confirmed its start after this many starts is rolled back.</summary>
    public const int DefaultMaxAttempts = 3;

    public int FormatVersion { get; init; } = 1;
    public string Id { get; init; } = "";
    public string FromVersion { get; init; } = "";
    public string ToVersion { get; init; } = "";
    public string JournalPath { get; init; } = "";
    public string Strategy { get; init; } = InstallStrategies.Swap;
    public string InstallRoot { get; init; } = "";
    public string PreviousRoot { get; init; } = "";
    public string? LinkPath { get; init; }
    public int Attempts { get; init; }
    public int MaxAttempts { get; init; } = DefaultMaxAttempts;
    public string RestartMode { get; init; } = RestartModes.ServiceManager;
    public IReadOnlyList<string> Arguments { get; init; } = [];
    public string? WorkingDirectory { get; init; }
    /// <summary>Windows: the helper script and its parameter file (the rollback runs it in mode Rollback).</summary>
    public string? WindowsHelper { get; init; }
    public string? WindowsHelperParameters { get; init; }
    public bool PostgresBackupConfirmed { get; init; }
    /// <summary>Set by the new version after its database upgrade (decides whether a rollback is safe, see <see cref="InstallJournal.DatabaseUpgraded"/>).</summary>
    public bool DatabaseUpgraded { get; init; }
    public string? DatabaseBackup { get; init; }

    public static string PathIn(string root) => Path.Combine(root, FileName);

    public static InstallMarker? Read(string root)
    {
        try
        {
            var path = PathIn(root);
            if (!File.Exists(path)) return null;
            var marker = JsonSerializer.Deserialize<InstallMarker>(File.ReadAllText(path), InstallJournalStore.Json);
            return marker is { FormatVersion: >= 1 } && !string.IsNullOrEmpty(marker.ToVersion) ? marker : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Write(string root, InstallMarker marker) => InstallJournalStore.WriteText(PathIn(root), JsonSerializer.Serialize(marker, InstallJournalStore.Json));

    public static void Delete(string root)
    {
        try
        {
            var path = PathIn(root);
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind: the next start of the same version ignores a marker whose journal is complete.
        }
    }
}
