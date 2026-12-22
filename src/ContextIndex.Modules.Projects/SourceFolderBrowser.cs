// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.Projects;

/// <summary>Why a folder cannot be listed by <see cref="SourceFolderBrowser"/>.</summary>
public enum FolderBrowseProblem
{
    /// <summary>The path is not a plain absolute folder path (relative, "..", device, network path or invalid characters).</summary>
    Invalid,
    /// <summary>The folder is outside every folder this server may index, or a protected location of the installation.</summary>
    NotAllowed,
    /// <summary>The folder does not exist or cannot be read by the server.</summary>
    NotFound,
}

/// <summary>A folder in a listing: the name, the server path to register and the path to show (the host path in Docker).</summary>
public sealed record FolderBrowseEntry(string Name, string Path, string DisplayPath, bool Selectable);

/// <summary>
/// The subfolders of one folder (or the starting folders when <see cref="Path"/> is null). Folder names only: never file names or contents.
/// </summary>
public sealed record FolderListing
{
    /// <summary>The listed folder as a server path; null for the starting folders.</summary>
    public string? Path { get; init; }
    /// <summary>The listed folder as shown to the user (the host path of a folder mounted from the Docker host).</summary>
    public string? DisplayPath { get; init; }
    /// <summary>The folder one level up (null: the starting folders).</summary>
    public string? Parent { get; init; }
    /// <summary>The listed folder itself may be registered as a source folder.</summary>
    public bool Selectable { get; init; }
    public IReadOnlyList<FolderBrowseEntry> Folders { get; init; } = [];
    /// <summary>More subfolders exist than <see cref="SourceFolderBrowser.MaxEntries"/>; type the rest of the path.</summary>
    public bool Truncated { get; init; }
    /// <summary>The starting folders are the folders mounted from the Docker host.</summary>
    public bool HostFolders { get; init; }
    public FolderBrowseProblem? Problem { get; init; }
    /// <summary>English text of <see cref="Problem"/> (API and CLI).</summary>
    public string? Message { get; init; }
}

/// <summary>
/// Server-side folder browser behind the Browse button of the folder fields (administrators only; the caller checks the permission). It lists
/// only folders the source policy lets an administrator reach: under the mounted host folders (Docker), else the allowed source roots, else (local
/// mode without roots) the local fixed drives. It never lists file names, never follows a link out of the starting folder it was reached from,
/// never lists network (UNC) or device paths, never lists inside the data directory or another protected location, and marks a folder as
/// selectable only when <see cref="SourcePathPolicy.Check"/> accepts it, so it offers nothing the policy would refuse when saving.
/// </summary>
public sealed class SourceFolderBrowser(SourcePathPolicy policy)
{
    /// <summary>At most this many subfolders are listed (sorted by name).</summary>
    public const int MaxEntries = 500;

    // Linux pseudo file systems: never sources, and /proc would list the processes of the container.
    private static readonly string[] VirtualFileSystems = ["/proc", "/sys", "/dev"];

    private SourcePathPolicyOptions Options => policy.Options;

    /// <summary>The starting folders (server path, display path).</summary>
    public IReadOnlyList<(string Path, string Display)> Roots()
    {
        var roots = new List<(string Path, string Display)>();
        foreach (var folder in Options.HostFolders)
        {
            var container = folder.ContainerPath.TrimEnd('/');
            if (container.Length > 0 && Directory.Exists(container)) roots.Add((container, policy.ToHostPath(container) ?? container));
        }
        // ponytail: network (UNC) roots are not browsed, so listing never makes the server contact a host; type such paths.
        foreach (var root in policy.ConfiguredRoots.Where(r => !SourcePathPolicy.IsUnc(r) && !SourcePathPolicy.IsDevicePath(r)))
        {
            var normalized = SourcePathPolicy.Normalize(root);
            if (Directory.Exists(normalized) && !roots.Any(r => SourcePathPolicy.IsSameOrUnder(normalized, r.Path)))
                roots.Add((normalized, policy.ToHostPath(normalized) ?? normalized));
        }
        if (roots.Count > 0 || policy.ConfiguredRoots.Count > 0 || Options.HostFolders.Count > 0 || Options.DeploymentMode == DeploymentMode.Central)
            return roots;
        if (!OperatingSystem.IsWindows()) return [("/", "/")];
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                // The type first: IsReady of a network drive would contact its server.
                if (drive.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram && drive.IsReady) roots.Add((drive.RootDirectory.FullName, drive.RootDirectory.FullName));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A drive that is not ready is not offered.
            }
        }
        return roots;
    }

    /// <summary>Lists the subfolders of <paramref name="path"/> (a server path or a host path), or the starting folders when it is empty.</summary>
    public FolderListing List(string? path)
    {
        var roots = Roots();
        if (string.IsNullOrWhiteSpace(path))
        {
            return new FolderListing
            {
                Folders = roots.Select(r => new FolderBrowseEntry(r.Display, r.Path, r.Display, policy.Check(r.Path) is null)).ToList(),
                HostFolders = Options.HostFolders.Count > 0,
            };
        }
        var typed = policy.ToServerPath(path.Trim());
        if (InvalidPath(typed)) return Problem(FolderBrowseProblem.Invalid, "Enter an absolute folder path without '..', a network or a device path.");
        var normalized = SourcePathPolicy.Normalize(typed);
        var canonical = SourcePathPolicy.Canonical(normalized, localOnly: true);
        if (canonical is null || !Directory.Exists(normalized)) return Problem(FolderBrowseProblem.NotFound, "The folder does not exist or cannot be read by the server.");
        // The folder must lie in a starting folder both as entered and after resolving links: a link never leads out of it.
        var root = roots.FirstOrDefault(r => Contains(r.Path, normalized) && Contains(r.Path, canonical));
        if (root.Path is null || IsProtected(normalized) || IsProtected(canonical))
            return Problem(FolderBrowseProblem.NotAllowed, "This folder is outside the folders this server may index.");

        var entries = new List<FolderBrowseEntry>();
        var truncated = false;
        try
        {
            // ponytail: a folder with very many subfolders is enumerated whole before sorting; fine for source trees, page it if that ever matters.
            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false };
            foreach (var directory in new DirectoryInfo(normalized).EnumerateDirectories("*", options).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (Listed(directory, root.Path) is not { } entry) continue;
                if (entries.Count == MaxEntries)
                {
                    truncated = true;
                    break;
                }
                entries.Add(entry);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Problem(FolderBrowseProblem.NotFound, "The folder does not exist or cannot be read by the server.");
        }
        var parent = Path.GetDirectoryName(normalized);
        return new FolderListing
        {
            Path = normalized, DisplayPath = policy.ToHostPath(normalized) ?? normalized, Selectable = policy.Check(normalized) is null,
            Parent = parent is not null && !SameFolder(normalized, root.Path) && Contains(root.Path, parent) ? parent : null,
            Folders = entries, Truncated = truncated, HostFolders = Options.HostFolders.Count > 0,
        };
    }

    /// <summary>A subfolder to list, or null when it is hidden: a link that leaves the starting folder or points to a network path, a protected location.</summary>
    private FolderBrowseEntry? Listed(DirectoryInfo directory, string root)
    {
        var full = directory.FullName;
        if (VirtualFileSystems.Contains(full, StringComparer.Ordinal)) return null;
        var canonical = SourcePathPolicy.Canonical(full, localOnly: true);
        if (canonical is null || !Contains(root, canonical) || IsProtected(full) || IsProtected(canonical)) return null;
        return new FolderBrowseEntry(directory.Name, full, policy.ToHostPath(full) ?? full, policy.Check(full) is null);
    }

    private static bool InvalidPath(string path) =>
        path.Contains('\0') || SourcePathPolicy.IsDevicePath(path) || SourcePathPolicy.IsUnc(path) || SourcePathPolicy.HasInvalidWindowsCharacters(path)
        || !Path.IsPathFullyQualified(path) || path.Split('/', '\\').Any(part => part is ".." or ".");

    /// <summary>Inside the data directory or another protected location (their parent folders stay browsable, never selectable).</summary>
    private bool IsProtected(string path) =>
        Options.DeniedPaths.Concat(Options.ProtectedPaths).Concat(Options.ProtectedSubtrees).Where(p => !string.IsNullOrWhiteSpace(p))
            .SelectMany(p => new[] { SourcePathPolicy.Normalize(p), SourcePathPolicy.Canonical(p) ?? SourcePathPolicy.Normalize(p) })
            .Any(p => SourcePathPolicy.IsSameOrUnder(path, p));

    private static bool Contains(string root, string path) =>
        SourcePathPolicy.IsSameOrUnder(path, SourcePathPolicy.Canonical(root) ?? root) || SourcePathPolicy.IsSameOrUnder(path, root);

    private static bool SameFolder(string a, string b) => SourcePathPolicy.IsSameOrUnder(a, b) && SourcePathPolicy.IsSameOrUnder(b, a);

    private static FolderListing Problem(FolderBrowseProblem problem, string message) => new() { Problem = problem, Message = message };
}
