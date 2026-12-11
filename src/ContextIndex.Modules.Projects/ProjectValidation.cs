// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Projects;

namespace ContextIndex.Modules.Projects;

public sealed class ValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("Validation failed: " + string.Join("; ", errors.SelectMany(e => e.Value.Select(v => $"{e.Key}: {v}"))))
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;

    public static ValidationException For(string field, string message) => new(new Dictionary<string, string[]> { [field] = [message] });
}

public static partial class ProjectValidation
{
    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();

    /// <summary>The most source folders a project has.</summary>
    public const int MaxFolders = 64;

    public static bool IsValidSlug(string? value) => value is not null && SlugRegex().IsMatch(value);

    /// <summary>
    /// The Git modes a user may choose for a folder (CLI, API, UI pickers). <see cref="GitMode.ClientSync"/> is internal: only the client
    /// agent's personal projects use it, so user-facing parsers neither accept nor list it.
    /// </summary>
    public static IReadOnlyList<GitMode> UserSelectableGitModes { get; } = [.. Enum.GetValues<GitMode>().Where(m => m != GitMode.ClientSync)];

    public static bool IsUserSelectable(GitMode mode) => UserSelectableGitModes.Contains(mode);

    /// <summary>Creates a slug suggestion from a display name.</summary>
    public static string Slugify(string name)
    {
        var normalized = name.Trim().ToLowerInvariant()
            .Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal).Replace("ß", "ss", StringComparison.Ordinal);
        var chars = normalized.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        var slug = Regex.Replace(new string(chars), "-{2,}", "-").Trim('-');
        if (slug.Length == 0) slug = "project";
        if (!char.IsAsciiLetterOrDigit(slug[0])) slug = "p" + slug;
        return slug.Length > 63 ? slug[..63].TrimEnd('-') : slug;
    }

    public static void ValidateProject(Project project)
    {
        var errors = new Dictionary<string, List<string>>();
        void Add(string key, string message)
        {
            if (!errors.TryGetValue(key, out var list)) errors[key] = list = [];
            list.Add(message);
        }

        if (!IsValidSlug(project.Id)) Add(nameof(Project.Id), ServiceMessages.ProjectIdInvalid);
        if (string.IsNullOrWhiteSpace(project.Name) || project.Name.Length > 120) Add(nameof(Project.Name), ServiceMessages.ProjectNameRequired);
        if (project.Description?.Length > 2000) Add(nameof(Project.Description), ServiceMessages.ProjectDescriptionTooLong);
        if (project.IndexingMode == IndexingMode.Interval && project.IntervalMinutes is < 1 or > 10080)
            Add(nameof(Project.IntervalMinutes), ServiceMessages.ProjectIntervalRange);
        void Range(int? value, int max, string key)
        {
            if (value is { } v && (v < 0 || v > max)) Add(key, ServiceMessages.Format(ServiceMessages.ChatRange, 0, max));
        }
        Range(project.IndexingParseWorkers, 64, nameof(Project.IndexingParseWorkers));
        Range(project.EmbeddingSessionsPerDevice, 16, nameof(Project.EmbeddingSessionsPerDevice));
        Range(project.EmbeddingBatchSize, 1024, nameof(Project.EmbeddingBatchSize));
        Range(project.EmbeddingQueueDepth, 64, nameof(Project.EmbeddingQueueDepth));
        // Resource limits of this project's runs: 10-100 % (null: the feature's or the system's limit).
        void Percent(int? value, string key)
        {
            if (value is { } v && (v < Core.Resources.ResourceLimits.MinPercent || v > Core.Resources.ResourceLimits.MaxPercent))
                Add(key, ServiceMessages.Format(ServiceMessages.ChatRange, Core.Resources.ResourceLimits.MinPercent, Core.Resources.ResourceLimits.MaxPercent));
        }
        Percent(project.GpuLimitPercent, nameof(Project.GpuLimitPercent));
        Percent(project.CpuLimitPercent, nameof(Project.CpuLimitPercent));
        if (project.MaxFileSizeKb is { } maxFileSize && !Core.Indexing.FileSizeLimits.IsValidKb(maxFileSize))
            Add(nameof(Project.MaxFileSizeKb), ServiceMessages.MaxFileSizeRange);
        if (project.Folders.Count > MaxFolders) Add(nameof(Project.Folders), ServiceMessages.ProjectTooManyFolders);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in project.Folders)
        {
            if (!names.Add(folder.Name)) Add("Folders", ServiceMessages.Format(ServiceMessages.FolderNameDuplicate, folder.Name));
            foreach (var (key, messages) in ValidateFolderErrors(folder))
                foreach (var m in messages) Add($"Folders[{folder.Name}].{key}", m);
        }
        // Mirrors have no path, and folders synced by the client agent no server path (their files come from the owner's content store).
        var paths = project.Folders.Where(f => f.GitMode is not (GitMode.RemoteMirror or GitMode.ClientSync))
            .GroupBy(f => (NormalizePath(f.Path), f.GitMode, f.GitRef ?? ""), StringPairComparer.Instance)
            .Where(g => g.Count() > 1);
        foreach (var dup in paths) Add("Folders", ServiceMessages.Format(ServiceMessages.FolderConfiguredTwice, dup.Key.Item1));
        foreach (var link in project.Links)
        {
            if (!IsValidSlug(link.LinkedProjectId)) Add("Links", ServiceMessages.Format(ServiceMessages.LinkInvalidProjectId, link.LinkedProjectId));
            if (string.Equals(link.LinkedProjectId, project.Id, StringComparison.OrdinalIgnoreCase)) Add("Links", ServiceMessages.LinkToItself);
        }
        if (errors.Count > 0) throw new ValidationException(errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
    }

    public static void ValidateFolder(SourceFolder folder)
    {
        var errors = ValidateFolderErrors(folder);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static Dictionary<string, string[]> ValidateFolderErrors(SourceFolder folder)
    {
        var errors = new Dictionary<string, string[]>();
        if (!IsValidSlug(folder.Name)) errors[nameof(SourceFolder.Name)] = [ServiceMessages.FolderNameInvalid];
        if (folder.GitMode == GitMode.RemoteMirror)
        {
            if (string.IsNullOrWhiteSpace(folder.RemoteUrl) || !IsSupportedRemote(folder.RemoteUrl))
                errors[nameof(SourceFolder.RemoteUrl)] = ["A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required."];
            if (string.IsNullOrWhiteSpace(folder.GitRef)) errors[nameof(SourceFolder.GitRef)] = [ServiceMessages.RemoteRefRequired];
        }
        else if (folder.GitMode == GitMode.ClientSync)
        {
            // A folder synced by the client agent never names a server path (its files come from the owner's content store).
            if (!string.IsNullOrEmpty(folder.Path)) errors[nameof(SourceFolder.Path)] = [ServiceMessages.ClientSyncFolderNotAllowed];
        }
        else
        {
            if (string.IsNullOrWhiteSpace(folder.Path)) errors[nameof(SourceFolder.Path)] = [ServiceMessages.FolderPathRequired];
            else if (!System.IO.Path.IsPathFullyQualified(folder.Path)) errors[nameof(SourceFolder.Path)] = [ServiceMessages.FolderPathNotAbsolute];
            else if (!Directory.Exists(folder.Path)) errors[nameof(SourceFolder.Path)] = [ServiceMessages.FolderPathMissing];
        }
        if (folder.GitMode == GitMode.Ref && string.IsNullOrWhiteSpace(folder.GitRef))
            errors[nameof(SourceFolder.GitRef)] = [ServiceMessages.GitRefRequired];
        if (folder.GitRef is { Length: > 0 } gitRef && !IsSafeRef(gitRef))
            errors[nameof(SourceFolder.GitRef)] = [ServiceMessages.GitRefInvalid];
        if (folder.MaxFileSizeKb != Core.Indexing.FileSizeLimits.Inherit && !Core.Indexing.FileSizeLimits.IsValidKb(folder.MaxFileSizeKb))
            errors[nameof(SourceFolder.MaxFileSizeKb)] = [ServiceMessages.FolderMaxFileSizeInheritRange];
        foreach (var ext in folder.IncludeExtensions)
        {
            if (!ext.StartsWith('.') || ext.Length > 16 || ext.Skip(1).Any(c => !char.IsAsciiLetterOrDigit(c)))
            {
                errors[nameof(SourceFolder.IncludeExtensions)] = [ServiceMessages.Format(ServiceMessages.FolderExtensionInvalid, ext)];
                break;
            }
        }
        if (folder.ExcludePatterns.Count > 200 || folder.ExcludePatterns.Any(p => p.Length > 260))
            errors[nameof(SourceFolder.ExcludePatterns)] = [ServiceMessages.FolderExcludesTooMany];
        else if (folder.ExcludePatterns.Select(Core.Text.IgnoreMatcher.ValidatePattern).FirstOrDefault(e => e is not null) is { } patternError)
            errors[nameof(SourceFolder.ExcludePatterns)] = [patternError];
        return errors;
    }

    /// <summary>
    /// A branch, tag, remote-tracking branch, commit (optionally with <c>^</c>/<c>~</c> suffixes) or <c>HEAD</c>. Refused: option-like and
    /// range syntax, and refs that are not committed branch or tag history - the stash (uncommitted local changes), notes, bisect, replace and
    /// rewrite refs, per-worktree refs and the special <c>*_HEAD</c> files (FETCH_HEAD, MERGE_HEAD, ...).
    /// </summary>
    public static bool IsSafeRef(string gitRef)
    {
        if (gitRef.Length > 200 || gitRef.StartsWith('-') || gitRef.Contains("..", StringComparison.Ordinal)
            || !gitRef.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '^' or '~' or '@'))
            return false;
        var end = gitRef.IndexOfAny(['^', '~']);
        var name = (end < 0 ? gitRef : gitRef[..end]).Trim('/');
        if (name.Length == 0) return false;
        if (name.StartsWith("refs/", StringComparison.OrdinalIgnoreCase))
            return BranchAndTagNamespaces.Any(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase) && name.Length > n.Length);
        if (name.Equals("stash", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_HEAD", StringComparison.OrdinalIgnoreCase)) return false;
        // Git resolves "x" as refs/x before refs/heads/x: names in the special namespaces would reach those refs.
        return !SpecialNamespaces.Any(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] BranchAndTagNamespaces = ["refs/heads/", "refs/tags/", "refs/remotes/"];
    private static readonly string[] SpecialNamespaces = ["stash/", "notes/", "bisect/", "replace/", "original/", "rewritten/", "worktree/", "prefetch/"];

    /// <summary>
    /// Remote mirrors accept https:// and ssh:// URLs and scp-style <c>user@host:path</c>. Local paths, file://, git://,
    /// ext:: and other transports are rejected, as are credentials embedded in the URL (https://user:token@host) —
    /// configure credentials for the service account instead.
    /// </summary>
    public static bool IsSupportedRemote(string url)
    {
        url = url.Trim();
        if (url.Length is 0 or > 2048 || url.StartsWith('-') || url.Any(char.IsControl) || url.Contains(' ', StringComparison.Ordinal)) return false;
        if (Regex.IsMatch(url, @"^[A-Za-z0-9_.-]+@[A-Za-z0-9.-]+:[\w./~-]+$", RegexOptions.None, TimeSpan.FromSeconds(1)))
            return !url.Contains("::", StringComparison.Ordinal);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)) return false;
        if (uri.Scheme == Uri.UriSchemeHttps) return uri.UserInfo.Length == 0;
        // ssh may name the login user (ssh://git@host/...), never a password.
        if (uri.Scheme == "ssh") return !uri.UserInfo.Contains(':', StringComparison.Ordinal);
        return false;
    }

    /// <summary>Host name of a supported remote URL (null when it cannot be determined).</summary>
    public static string? RemoteHost(string url)
    {
        url = url.Trim();
        var scp = Regex.Match(url, @"^[A-Za-z0-9_.-]+@([A-Za-z0-9.-]+):", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (scp.Success) return scp.Groups[1].Value.ToLowerInvariant();
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host.ToLowerInvariant() : null;
    }

    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            // Environment variables are never expanded in user-supplied paths (they could point at server secrets).
            var trimmed = path.Trim();
            // Relative paths are kept as entered so validation rejects them instead of silently resolving them
            // against the server's working directory.
            if (!System.IO.Path.IsPathFullyQualified(trimmed)) return trimmed;
            var full = System.IO.Path.GetFullPath(trimmed);
            return full.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim();
        }
    }

    private sealed class StringPairComparer : IEqualityComparer<(string, GitMode, string)>
    {
        public static readonly StringPairComparer Instance = new();
        public bool Equals((string, GitMode, string) x, (string, GitMode, string) y) =>
            string.Equals(x.Item1, y.Item1, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            && x.Item2 == y.Item2 && string.Equals(x.Item3, y.Item3, StringComparison.Ordinal);
        public int GetHashCode((string, GitMode, string) obj) => HashCode.Combine(
            OperatingSystem.IsWindows() ? obj.Item1.ToUpperInvariant() : obj.Item1, obj.Item2, obj.Item3);
    }
}
