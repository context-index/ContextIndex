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
    /// <summary>Allowed host names for remote mirrors (<c>ContextIndex:Git:AllowedRemoteHosts</c>); empty = any host.</summary>
    public IReadOnlyList<string> AllowedRemoteHosts { get; init; } = [];
}

/// <summary>
/// Decides which server paths may be registered as source folders and which remotes may be mirrored. Paths are
/// normalized (no environment-variable expansion), symbolic links and junctions are resolved before comparison,
/// UNC and device paths are rejected unless they lie under an explicitly allowed root, and the data directory
/// (keys, database, mirrors), its ancestors and its descendants are always denied.
/// </summary>
public sealed class SourcePathPolicy(SourcePathPolicyOptions options)
{
    public const string NotAllowedMessage = "The folder is not inside an allowed source root of this server.";
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static SourcePathPolicy Unrestricted { get; } = new(new SourcePathPolicyOptions());

    public SourcePathPolicyOptions Options => options;

    /// <summary>Returns null when the path is acceptable, otherwise a user-facing error message.</summary>
    public string? Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "An absolute folder path is required.";
        var trimmed = path.Trim();
        if (trimmed.Contains('\0')) return NotAllowedMessage;
        var allowedRoots = options.AllowedSourceRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(Canonical).Where(r => r is not null).Cast<string>().ToList();
        if (IsDevicePath(trimmed)) return NotAllowedMessage;
        if (!Path.IsPathFullyQualified(trimmed)) return "The path must be absolute (as seen by the server).";
        var normalized = Normalize(trimmed);
        var canonical = Canonical(trimmed);
        if (canonical is null) return NotAllowedMessage;

        if (IsUnc(normalized) || IsUnc(canonical))
        {
            // Network paths would make the server authenticate to arbitrary hosts (NTLM); only explicit roots may be UNC.
            if (!allowedRoots.Any(r => IsUnc(r) && IsSameOrUnder(canonical, r) && IsSameOrUnder(normalized, r))) return NotAllowedMessage;
        }
        foreach (var denied in options.DeniedPaths.Where(d => !string.IsNullOrWhiteSpace(d)))
        {
            foreach (var deniedForm in new[] { Normalize(denied), Canonical(denied) ?? Normalize(denied) }.Distinct(StringComparer.Ordinal))
            {
                foreach (var candidate in new[] { normalized, canonical })
                {
                    if (IsSameOrUnder(candidate, deniedForm) || IsSameOrUnder(deniedForm, candidate)) return NotAllowedMessage;
                }
            }
        }
        if (allowedRoots.Count > 0)
            // The resolved location decides: a link inside a root that points outside it is rejected.
            return allowedRoots.Any(r => IsSameOrUnder(canonical, r)) ? null : NotAllowedMessage;
        if (options.DeploymentMode == DeploymentMode.Central)
            return "Central deployments index only folders under ContextIndex:AllowedSourceRoots; ask an administrator to configure them.";
        return IsLocalFixedDrive(canonical) ? null : NotAllowedMessage;
    }

    /// <summary>Returns null when the remote may be mirrored, otherwise a user-facing error message.</summary>
    public string? ValidateRemote(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !ProjectValidation.IsSupportedRemote(url))
            return "A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.";
        if (options.AllowedRemoteHosts.Count == 0) return null;
        var host = ProjectValidation.RemoteHost(url);
        return host is not null && options.AllowedRemoteHosts.Any(h => string.Equals(h.Trim(), host, StringComparison.OrdinalIgnoreCase))
            ? null : "The remote host is not in the list of allowed remote hosts of this server.";
    }

    /// <summary>Validates all folder locations of a project; returns errors keyed like <see cref="ProjectValidation"/>.</summary>
    public Dictionary<string, string[]> ValidateFolders(IEnumerable<SourceFolder> folders)
    {
        var errors = new Dictionary<string, string[]>();
        foreach (var folder in folders)
        {
            if (folder.GitMode == GitMode.RemoteMirror)
            {
                if (ValidateRemote(folder.RemoteUrl) is { } remote) errors[$"Folders[{folder.Name}].{nameof(SourceFolder.RemoteUrl)}"] = [remote];
            }
            else if (Validate(folder.Path) is { } error)
            {
                errors[$"Folders[{folder.Name}].{nameof(SourceFolder.Path)}"] = [error];
            }
        }
        return errors;
    }

    internal static bool IsDevicePath(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)
        || path.StartsWith("//?/", StringComparison.Ordinal) || path.StartsWith("//./", StringComparison.Ordinal)
        || path.StartsWith(@"\??\", StringComparison.Ordinal);

    internal static bool IsUnc(string path) =>
        OperatingSystem.IsWindows() && (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal));

    private static string Normalize(string path)
    {
        try
        {
            var full = Path.GetFullPath(path.Trim());
            var root = Path.GetPathRoot(full) ?? "";
            return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim();
        }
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
