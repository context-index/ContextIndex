// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.Projects;

/// <summary>Configuration of <see cref="SourcePathPolicy"/>.</summary>
public sealed record SourcePathPolicyOptions
{
    public DeploymentMode DeploymentMode { get; init; } = DeploymentMode.Local;
    /// <summary>
    /// Allowed source roots (<c>ContextIndex:AllowedSourceRoots</c>). When empty, local mode accepts any local fixed path
    /// that is not denied; central mode rejects every local path until roots are configured.
    /// </summary>
    public IReadOnlyList<string> AllowedSourceRoots { get; init; } = [];
    /// <summary>Paths that are never indexed (with their ancestors and descendants), e.g. the ContextIndex data directory.</summary>
    public IReadOnlyList<string> DeniedPaths { get; init; } = [];
    /// <summary>
    /// Other locations of the installation that are never indexed, with their ancestors and descendants: a database directory outside the
    /// data directory, the backup directory and certificate files (reported as <see cref="SourcePathViolationReason.InstallationDirectory"/>).
    /// </summary>
    public IReadOnlyList<string> ProtectedPaths { get; init; } = [];
    /// <summary>
    /// Locations that are never indexed together with their subfolders, but whose parent folders may be (the program directory: when the
    /// server runs from a build folder of a checkout, the checkout itself stays indexable).
    /// </summary>
    public IReadOnlyList<string> ProtectedSubtrees { get; init; } = [];
    /// <summary>Allowed host names for remote mirrors (<c>ContextIndex:Git:AllowedRemoteHosts</c>); empty = any host.</summary>
    public IReadOnlyList<string> AllowedRemoteHosts { get; init; } = [];
    /// <summary>
    /// Folders of the Docker host mounted into the container (<c>ContextIndex:HostFolders</c>, written by the start file): a host path typed
    /// or pasted is translated to its container path, and the folder browser shows the host paths. They allow nothing by themselves: the
    /// translated path is checked like any other.
    /// </summary>
    public IReadOnlyList<HostFolder> HostFolders { get; init; } = [];
}

/// <summary>
/// A folder of the Docker host mounted read-only into the container. <see cref="PollForChanges"/>: the mount does not deliver file change
/// notifications reliably (Docker Desktop on Windows), so projects in watch mode check its files periodically.
/// </summary>
public sealed record HostFolder(string HostPath, string ContainerPath, bool PollForChanges = false);

/// <summary>
/// Decides which server paths may be registered as source folders and which remotes may be mirrored. Paths are
/// normalized (no environment-variable expansion; Windows short 8.3 names expanded), symbolic links and junctions are resolved before
/// comparison, paths are compared case-insensitively where the file system usually is (Windows, macOS), UNC and device paths are rejected
/// unless they lie under an explicitly allowed root, Windows paths with ':' after the drive (alternate data streams) or wildcard
/// characters are rejected, and the data directory (keys, database, mirrors), its ancestors and its descendants are always denied, as are
/// the other protected locations of the installation (<see cref="SourcePathPolicyOptions.ProtectedPaths"/>,
/// <see cref="SourcePathPolicyOptions.ProtectedSubtrees"/>).
/// </summary>
public sealed class SourcePathPolicy(SourcePathPolicyOptions options)
{
    public const string NotAllowedMessage = "The folder is not inside an allowed source root of this server.";
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static SourcePathPolicy Unrestricted { get; } = new(new SourcePathPolicyOptions());

    public SourcePathPolicyOptions Options => options;

    /// <summary>Returns null when the path is acceptable, otherwise a user-facing error message.</summary>
    public string? Validate(string path) => Check(path)?.Message;

    /// <summary>The configured allowed roots (trimmed, empty entries removed) as entered in the configuration.</summary>
    public IReadOnlyList<string> ConfiguredRoots =>
        options.AllowedSourceRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).ToList();

    /// <summary>Returns null when the path is acceptable, otherwise the reason with the details for an actionable message.</summary>
    public SourcePathViolation? Check(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Violation(SourcePathViolationReason.Required, "");
        var trimmed = ToServerPath(path.Trim());
        if (trimmed.Contains('\0')) return Violation(SourcePathViolationReason.InvalidCharacters, trimmed);
        // A Windows path on a Linux or macOS server (ContextIndex in Docker): a folder of the host that is not mounted into the container.
        if (!OperatingSystem.IsWindows() && IsWindowsDrivePath(trimmed)) return Violation(SourcePathViolationReason.HostFolderNotShared, trimmed);
        var configured = ConfiguredRoots;
        var allowedRoots = configured.Select(r => Canonical(r)).Where(r => r is not null).Cast<string>().ToList();
        // Roots as configured (links not resolved), to recognise a link inside a root on systems whose temp/data paths
        // themselves contain links (macOS: /var -> /private/var).
        var enteredRoots = configured.Select(Normalize).ToList();
        if (IsDevicePath(trimmed)) return Violation(SourcePathViolationReason.DevicePath, trimmed);
        if (HasInvalidWindowsCharacters(trimmed)) return Violation(SourcePathViolationReason.InvalidCharacters, trimmed);
        if (!Path.IsPathFullyQualified(trimmed)) return Violation(SourcePathViolationReason.Relative, trimmed);
        var normalized = Normalize(trimmed);
        // Reject a UNC path that no UNC root covers before touching the file system: resolving it would already make the
        // server contact (and authenticate to) the host.
        if (IsUnc(normalized) && !allowedRoots.Any(r => IsUnc(r) && IsSameOrUnder(normalized, r)))
            return Violation(SourcePathViolationReason.UncNotAllowed, trimmed, normalized, suggested: normalized);
        var canonical = Canonical(trimmed);
        if (canonical is null) return Violation(SourcePathViolationReason.Unresolvable, trimmed);

        if (IsUnc(normalized) || IsUnc(canonical))
        {
            // Network paths would make the server authenticate to arbitrary hosts (NTLM); only explicit roots may be UNC.
            if (!allowedRoots.Any(r => IsUnc(r) && IsSameOrUnder(canonical, r) && IsSameOrUnder(normalized, r)))
                return Violation(SourcePathViolationReason.UncNotAllowed, trimmed, canonical, suggested: IsUnc(canonical) ? canonical : normalized);
        }
        foreach (var denied in options.DeniedPaths.Where(d => !string.IsNullOrWhiteSpace(d)))
        {
            foreach (var deniedForm in new[] { Normalize(denied), Canonical(denied) ?? Normalize(denied) }.Distinct(StringComparer.Ordinal))
            {
                foreach (var candidate in new[] { normalized, canonical })
                {
                    if (IsSameOrUnder(candidate, deniedForm) || IsSameOrUnder(deniedForm, candidate))
                        return Violation(SourcePathViolationReason.DataDirectory, trimmed, canonical) with { DeniedPath = Normalize(denied) };
                }
            }
        }
        foreach (var denied in options.ProtectedPaths.Where(d => !string.IsNullOrWhiteSpace(d)))
        {
            foreach (var deniedForm in new[] { Normalize(denied), Canonical(denied) ?? Normalize(denied) }.Distinct(StringComparer.Ordinal))
            {
                foreach (var candidate in new[] { normalized, canonical })
                {
                    if (IsSameOrUnder(candidate, deniedForm) || IsSameOrUnder(deniedForm, candidate))
                        return Violation(SourcePathViolationReason.InstallationDirectory, trimmed, canonical) with { DeniedPath = Normalize(denied) };
                }
            }
        }
        foreach (var denied in options.ProtectedSubtrees.Where(d => !string.IsNullOrWhiteSpace(d)))
        {
            foreach (var deniedForm in new[] { Normalize(denied), Canonical(denied) ?? Normalize(denied) }.Distinct(StringComparer.Ordinal))
            {
                if (IsSameOrUnder(normalized, deniedForm) || IsSameOrUnder(canonical, deniedForm))
                    return Violation(SourcePathViolationReason.InstallationDirectory, trimmed, canonical) with { DeniedPath = Normalize(denied) };
            }
        }
        if (allowedRoots.Count > 0)
        {
            // The resolved location decides: a link inside a root that points outside it is rejected.
            if (allowedRoots.Any(r => IsSameOrUnder(canonical, r))) return null;
            var isLink = !string.Equals(normalized, canonical, PathComparison);
            return isLink && allowedRoots.Concat(enteredRoots).Any(r => IsSameOrUnder(normalized, r))
                ? Violation(SourcePathViolationReason.LinkOutsideAllowedRoots, trimmed, canonical, suggested: canonical)
                : Violation(SourcePathViolationReason.OutsideAllowedRoots, trimmed, canonical, suggested: normalized);
        }
        if (options.DeploymentMode == DeploymentMode.Central)
            return Violation(SourcePathViolationReason.NoRootsConfigured, trimmed, canonical, suggested: normalized);
        return IsLocalFixedDrive(canonical) ? null : Violation(SourcePathViolationReason.NotLocalFixedDrive, trimmed, canonical, suggested: normalized);
    }

    /// <summary>
    /// <see cref="Check"/> plus an existence check (used for live validation in the folder editor, where a missing folder
    /// is reported like the project validation does).
    /// </summary>
    public SourcePathViolation? CheckExisting(string? path)
    {
        if (Check(path) is { } violation) return violation;
        var server = ToServerPath(path!.Trim());
        return Directory.Exists(server) ? null : Violation(SourcePathViolationReason.DoesNotExist, server);
    }

    /// <summary>
    /// The server path of a location: a path inside a mounted host folder (<see cref="SourcePathPolicyOptions.HostFolders"/>, for example
    /// <c>C:\Users\me\src\shop</c>) becomes its container path (<c>/sources/src/shop</c>); every other path is returned unchanged.
    /// </summary>
    public string ToServerPath(string path)
    {
        if (options.HostFolders.Count == 0 || string.IsNullOrWhiteSpace(path)) return path;
        var trimmed = path.Trim();
        foreach (var folder in options.HostFolders)
        {
            var windows = IsWindowsDrivePath(folder.HostPath);
            var host = HostForm(folder.HostPath, windows);
            if (host.Length == 0) continue; // the host's root is never mounted
            var typed = HostForm(trimmed, windows);
            var comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            string rest;
            if (string.Equals(typed, host, comparison)) rest = "";
            else if (typed.StartsWith(host + "/", comparison)) rest = typed[(host.Length + 1)..];
            else continue;
            // "." and ".." are never translated: the path stays as typed and the policy rejects it, so nothing climbs out of the mounted folder.
            var parts = rest.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Any(part => part is ".." or ".")) return path;
            var container = folder.ContainerPath.TrimEnd('/');
            return parts.Length == 0 ? container : container + "/" + string.Join('/', parts);
        }
        return path;
    }

    /// <summary>The host path of a server path inside a mounted host folder (null when the path is not inside one).</summary>
    public string? ToHostPath(string serverPath)
    {
        foreach (var folder in options.HostFolders)
        {
            if (RelativeToContainer(serverPath, folder) is not { } rest) continue;
            var windows = IsWindowsDrivePath(folder.HostPath);
            var host = HostForm(folder.HostPath, windows);
            if (windows)
            {
                host = host.Replace('/', '\\');
                return rest.Length == 0 ? (host.Length == 2 ? host + "\\" : host) : host + "\\" + rest.Replace('/', '\\');
            }
            return rest.Length == 0 ? (host.Length == 0 ? "/" : host) : host + "/" + rest;
        }
        return null;
    }

    /// <summary>True when the server path lies in a mounted host folder that does not deliver file change notifications.</summary>
    public bool NeedsPolling(string serverPath) =>
        options.HostFolders.Any(f => f.PollForChanges && RelativeToContainer(serverPath, f) is not null);

    /// <summary>The part of a server path below the container path of a host folder ("" for the folder itself), or null.</summary>
    private static string? RelativeToContainer(string serverPath, HostFolder folder)
    {
        var container = folder.ContainerPath.TrimEnd('/', Path.DirectorySeparatorChar);
        if (container.Length == 0) return null;
        if (string.Equals(serverPath.TrimEnd('/', Path.DirectorySeparatorChar), container, StringComparison.Ordinal)) return "";
        var under = serverPath.StartsWith(container + "/", StringComparison.Ordinal) || serverPath.StartsWith(container + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return under ? serverPath[(container.Length + 1)..].Replace(Path.DirectorySeparatorChar, '/').Trim('/') : null;
    }

    /// <summary>A Windows drive path (<c>C:\…</c> or <c>C:/…</c>).</summary>
    internal static bool IsWindowsDrivePath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    /// <summary>A host path with '/' separators and no trailing separator, for prefix comparison.</summary>
    private static string HostForm(string path, bool windows) => (windows ? path.Replace('\\', '/') : path).TrimEnd('/');

    /// <summary>Returns null when the remote may be mirrored, otherwise a user-facing error message.</summary>
    public string? ValidateRemote(string? url) => CheckRemote(url)?.Message;

    /// <summary>Returns null when the remote may be mirrored, otherwise the reason (with the allowed hosts).</summary>
    public SourcePathViolation? CheckRemote(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !ProjectValidation.IsSupportedRemote(url))
            return new SourcePathViolation { Reason = SourcePathViolationReason.RemoteNotSupported, Path = url?.Trim() ?? "" };
        var hosts = options.AllowedRemoteHosts.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToList();
        if (hosts.Count == 0) return null;
        var host = ProjectValidation.RemoteHost(url);
        if (host is not null && hosts.Any(h => string.Equals(h, host, StringComparison.OrdinalIgnoreCase))) return null;
        return new SourcePathViolation
        {
            Reason = SourcePathViolationReason.RemoteHostNotAllowed, Path = url.Trim(), ResolvedPath = host ?? "?", AllowedRoots = hosts,
            SuggestedEntry = host,
        };
    }

    /// <summary>
    /// Checks a registered folder: the remote for mirrors, the path otherwise. A folder synced by the client agent has no server path (its
    /// files come from its owner's content store, never from this server's file system): it passes without a path and is refused with one.
    /// </summary>
    public SourcePathViolation? CheckFolder(SourceFolder folder) => folder.GitMode switch
    {
        GitMode.RemoteMirror => CheckRemote(folder.RemoteUrl),
        GitMode.ClientSync => string.IsNullOrEmpty(folder.Path) ? null : Violation(SourcePathViolationReason.OutsideAllowedRoots, folder.Path),
        _ => Check(folder.Path),
    };

    private SourcePathViolation Violation(SourcePathViolationReason reason, string path, string? resolved = null, string? suggested = null) => new()
    {
        Reason = reason, Path = path, ResolvedPath = resolved, AllowedRoots = ConfiguredRoots, SuggestedEntry = suggested,
    };

    /// <summary>Validates all folder locations of a project; returns errors keyed like <see cref="ProjectValidation"/>.</summary>
    public Dictionary<string, string[]> ValidateFolders(IEnumerable<SourceFolder> folders)
    {
        var errors = new Dictionary<string, string[]>();
        foreach (var folder in folders)
        {
            if (CheckFolder(folder) is not { } violation) continue;
            var field = folder.GitMode == GitMode.RemoteMirror ? nameof(SourceFolder.RemoteUrl) : nameof(SourceFolder.Path);
            errors[$"Folders[{folder.Name}].{field}"] = [violation.Message];
        }
        return errors;
    }

    internal static bool IsDevicePath(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)
        || path.StartsWith("//?/", StringComparison.Ordinal) || path.StartsWith("//./", StringComparison.Ordinal)
        || path.StartsWith(@"\??\", StringComparison.Ordinal);

    /// <summary>
    /// Windows: wildcard and reserved characters, or ':' anywhere but after the drive letter ("C:\data\x:stream" names an alternate data
    /// stream, "C:\data::$INDEX_ALLOCATION" the directory index; neither is a plain folder).
    /// </summary>
    internal static bool HasInvalidWindowsCharacters(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        if (path.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0) return true;
        var colon = path.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0) return false;
        return colon != 1 || !char.IsAsciiLetter(path[0]) || path.IndexOf(':', 2) >= 0;
    }

    internal static bool IsUnc(string path) =>
        OperatingSystem.IsWindows() && (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal));

    internal static string Normalize(string path)
    {
        try
        {
            var full = ExpandShortNames(Path.GetFullPath(path.Trim()));
            var root = Path.GetPathRoot(full) ?? "";
            return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim();
        }
    }

    /// <summary>
    /// Windows: the long form of a path that contains 8.3 short names ("C:\PROGRA~1" becomes "C:\Program Files"), so that a short name cannot
    /// slip past the string comparison with denied paths. The longest existing prefix is expanded; the rest is kept as entered.
    /// </summary>
    internal static string ExpandShortNames(string full)
    {
        if (!OperatingSystem.IsWindows()) return full;
        if (!full.Contains('~', StringComparison.Ordinal)) return full;
        var existing = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rest = new Stack<string>();
        while (!string.IsNullOrEmpty(existing) && !Path.Exists(existing))
        {
            rest.Push(Path.GetFileName(existing));
            existing = Path.GetDirectoryName(existing);
        }
        if (string.IsNullOrEmpty(existing)) return full;
        var buffer = new char[1024];
        var length = WindowsPaths.GetLongPathName(existing, buffer, (uint)buffer.Length);
        if (length > buffer.Length)
        {
            buffer = new char[length];
            length = WindowsPaths.GetLongPathName(existing, buffer, (uint)buffer.Length);
        }
        if (length == 0 || length > buffer.Length) return full;
        var expanded = new string(buffer, 0, (int)length);
        while (rest.Count > 0) expanded = Path.Combine(expanded, rest.Pop());
        return expanded;
    }

    /// <summary>
    /// Full path with every symbolic link / junction component resolved (null when it cannot be resolved). <paramref name="localOnly"/>: null as
    /// soon as a link points to a network (UNC) or device path, before the server touches it (the folder browser).
    /// </summary>
    public static string? Canonical(string path, bool localOnly = false)
    {
        try
        {
            var current = Normalize(path);
            for (var guard = 0; guard < 40; guard++)
            {
                if (localOnly && (IsUnc(current) || IsDevicePath(current))) return null;
                var root = Path.GetPathRoot(current) ?? "";
                var parts = current[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
                var built = root;
                var changed = false;
                for (var i = 0; i < parts.Length; i++)
                {
                    built = Path.Combine(built, parts[i]);
                    FileSystemInfo info = Directory.Exists(built) ? new DirectoryInfo(built) : new FileInfo(built);
                    if (!info.Exists || info.LinkTarget is not { } linkTarget) continue;
                    if (localOnly && (IsUnc(linkTarget) || IsDevicePath(linkTarget) || linkTarget.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))) return null;
                    // One link at a time when only local targets are allowed: the next round checks the target before following it.
                    var target = info.ResolveLinkTarget(returnFinalTarget: !localOnly);
                    if (target is null) return null;
                    var rest = string.Join(Path.DirectorySeparatorChar, parts.Skip(i + 1));
                    current = Normalize(rest.Length == 0 ? target.FullName : Path.Combine(target.FullName, rest));
                    changed = true;
                    break;
                }
                if (!changed) return current;
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal static bool IsSameOrUnder(string path, string root)
    {
        if (string.Equals(path, root, PathComparison)) return true;
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) || root.EndsWith(Path.AltDirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, PathComparison);
    }

    private static bool IsLocalFixedDrive(string path)
    {
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root) || IsUnc(root)) return false;
            return new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
