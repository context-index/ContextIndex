// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
}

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
        var trimmed = path.Trim();
        if (trimmed.Contains('\0')) return Violation(SourcePathViolationReason.InvalidCharacters, trimmed);
        var configured = ConfiguredRoots;
        var allowedRoots = configured.Select(Canonical).Where(r => r is not null).Cast<string>().ToList();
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
        return Directory.Exists(path!.Trim()) ? null : Violation(SourcePathViolationReason.DoesNotExist, path.Trim());
    }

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

    private static string Normalize(string path)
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

    /// <summary>Full path with every symbolic link / junction component resolved (null when it cannot be resolved).</summary>
    public static string? Canonical(string path)
    {
        try
        {
            var current = Normalize(path);
            for (var guard = 0; guard < 40; guard++)
            {
                var root = Path.GetPathRoot(current) ?? "";
                var parts = current[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
                var built = root;
                var changed = false;
                for (var i = 0; i < parts.Length; i++)
                {
                    built = Path.Combine(built, parts[i]);
                    FileSystemInfo info = Directory.Exists(built) ? new DirectoryInfo(built) : new FileInfo(built);
                    if (!info.Exists || info.LinkTarget is null) continue;
                    var target = info.ResolveLinkTarget(returnFinalTarget: true);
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

    private static bool IsSameOrUnder(string path, string root)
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
