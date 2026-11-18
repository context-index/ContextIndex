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

    public static bool IsValidSlug(string? value) => value is not null && SlugRegex().IsMatch(value);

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

        if (!IsValidSlug(project.Id)) Add(nameof(Project.Id), "Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).");
        if (string.IsNullOrWhiteSpace(project.Name) || project.Name.Length > 120) Add(nameof(Project.Name), "A name of 1-120 characters is required.");
        if (project.Description?.Length > 2000) Add(nameof(Project.Description), "The description is limited to 2000 characters.");
        if (project.IndexingMode == IndexingMode.Interval && project.IntervalMinutes is < 1 or > 10080)
            Add(nameof(Project.IntervalMinutes), "The interval must be between 1 and 10080 minutes.");
        if (project.Folders.Count > 64) Add(nameof(Project.Folders), "A project can have at most 64 source folders.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in project.Folders)
        {
            if (!names.Add(folder.Name)) Add("Folders", $"Folder name '{folder.Name}' is used twice.");
            foreach (var (key, messages) in ValidateFolderErrors(folder))
                foreach (var m in messages) Add($"Folders[{folder.Name}].{key}", m);
        }
        var paths = project.Folders.Where(f => f.GitMode != GitMode.RemoteMirror)
            .GroupBy(f => (NormalizePath(f.Path), f.GitMode, f.GitRef ?? ""), StringPairComparer.Instance)
            .Where(g => g.Count() > 1);
        foreach (var dup in paths) Add("Folders", $"The folder '{dup.Key.Item1}' is configured more than once with the same mode.");
        foreach (var link in project.Links)
        {
            if (!IsValidSlug(link.LinkedProjectId)) Add("Links", $"Invalid linked project id '{link.LinkedProjectId}'.");
            if (string.Equals(link.LinkedProjectId, project.Id, StringComparison.OrdinalIgnoreCase)) Add("Links", "A project cannot link to itself.");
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
        if (!IsValidSlug(folder.Name)) errors[nameof(SourceFolder.Name)] = ["Use 1-63 lowercase letters, digits, '-' or '_'."];
        if (folder.GitMode == GitMode.RemoteMirror)
        {
            if (string.IsNullOrWhiteSpace(folder.RemoteUrl) || !IsSupportedRemote(folder.RemoteUrl))
                errors[nameof(SourceFolder.RemoteUrl)] = ["A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required."];
            if (string.IsNullOrWhiteSpace(folder.GitRef)) errors[nameof(SourceFolder.GitRef)] = ["A branch, tag or commit is required for remote mirrors."];
        }
        else
        {
            if (string.IsNullOrWhiteSpace(folder.Path)) errors[nameof(SourceFolder.Path)] = ["An absolute folder path is required."];
            else if (!System.IO.Path.IsPathFullyQualified(folder.Path)) errors[nameof(SourceFolder.Path)] = ["The path must be absolute (as seen by the server)."];
            else if (!Directory.Exists(folder.Path)) errors[nameof(SourceFolder.Path)] = ["The folder does not exist or is not accessible to the server."];
        }
        if (folder.GitMode == GitMode.Ref && string.IsNullOrWhiteSpace(folder.GitRef))
            errors[nameof(SourceFolder.GitRef)] = ["A branch, tag or commit is required when indexing a Git ref."];
        if (folder.GitRef is { Length: > 0 } gitRef && !IsSafeRef(gitRef))
            errors[nameof(SourceFolder.GitRef)] = ["The Git ref contains unsupported characters."];
        if (folder.MaxFileSizeKb is < 1 or > 102_400) errors[nameof(SourceFolder.MaxFileSizeKb)] = ["The maximum file size must be between 1 KB and 100 MB."];
        foreach (var ext in folder.IncludeExtensions)
        {
            if (!ext.StartsWith('.') || ext.Length > 16 || ext.Skip(1).Any(c => !char.IsAsciiLetterOrDigit(c)))
            {
                errors[nameof(SourceFolder.IncludeExtensions)] = [$"'{ext}' is not a valid file extension (e.g. .md)."];
                break;
            }
        }
        if (folder.ExcludePatterns.Count > 200 || folder.ExcludePatterns.Any(p => p.Length > 260))
            errors[nameof(SourceFolder.ExcludePatterns)] = ["Too many or too long exclusion patterns."];
        else if (folder.ExcludePatterns.Select(Core.Text.IgnoreMatcher.ValidatePattern).FirstOrDefault(e => e is not null) is { } patternError)
            errors[nameof(SourceFolder.ExcludePatterns)] = [patternError];
        return errors;
    }

    public static bool IsSafeRef(string gitRef) =>
        gitRef.Length <= 200 && !gitRef.StartsWith('-') && !gitRef.Contains("..", StringComparison.Ordinal)
        && gitRef.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '^' or '~' or '@');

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
