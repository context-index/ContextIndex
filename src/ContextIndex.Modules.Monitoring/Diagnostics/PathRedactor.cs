using System.Text.RegularExpressions;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>
/// Removes server paths from texts shown to callers who may not see them (project readers) and from exports: registered
/// source folder roots become <c>&lt;project/folder&gt;</c>, the data directory <c>&lt;data&gt;</c>, home and temporary
/// directories <c>&lt;home&gt;</c> / <c>&lt;temp&gt;</c>, and remaining absolute paths <c>&lt;path&gt;</c>. Paths relative to a
/// source folder (document paths) stay visible, as everywhere else for project readers.
/// </summary>
public sealed partial class PathRedactor(IProjectsDb projectsDb, IMonitoringHostInfo host)
{
    private List<(string Path, string Replacement)>? roots;

    public async Task<string?> RedactAsync(string? text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text)) return text;
        roots ??= await LoadRootsAsync(cancellationToken);
        return Redact(text, roots);
    }

    internal static string Redact(string text, IReadOnlyList<(string Path, string Replacement)> roots)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var (path, replacement) in roots)
        {
            if (path.Length < 3) continue;
            text = text.Replace(path, replacement, comparison);
            var alternate = path.Contains('\\') ? path.Replace('\\', '/') : path.Replace('/', '\\');
            if (alternate != path) text = text.Replace(alternate, replacement, comparison);
        }
        text = WindowsPath().Replace(text, "<path>");
        text = UncPath().Replace(text, "<path>");
        return UnixPath().Replace(text, m => m.Groups["prefix"].Value + "<path>");
    }

    private async Task<List<(string, string)>> LoadRootsAsync(CancellationToken cancellationToken)
    {
        var folders = await projectsDb.SourceFolders.AsNoTracking().Select(f => new { f.ProjectId, f.Name, f.Path, f.RemoteUrl }).ToListAsync(cancellationToken);
        var list = new List<(string, string)>();
        foreach (var folder in folders)
        {
            if (!string.IsNullOrWhiteSpace(folder.Path)) list.Add((folder.Path.TrimEnd('/', '\\'), $"<{folder.ProjectId}/{folder.Name}>"));
            if (!string.IsNullOrWhiteSpace(folder.RemoteUrl)) list.Add((folder.RemoteUrl, $"<{folder.ProjectId}/{folder.Name} remote>"));
        }
        list.Add((host.DataDirectory.TrimEnd('/', '\\'), "<data>"));
        list.Add((Path.GetTempPath().TrimEnd('/', '\\'), "<temp>"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home)) list.Add((home.TrimEnd('/', '\\'), "<home>"));
        // Longest first, so nested folders are replaced before their parents.
        return list.Where(r => r.Item1.Length >= 3).OrderByDescending(r => r.Item1.Length).ToList();
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z]:[\\/][^\s'""<>|:*?]*")]
    private static partial Regex WindowsPath();

    [GeneratedRegex(@"\\\\[A-Za-z0-9._$-]+\\[^\s'""<>|:*?]*")]
    private static partial Regex UncPath();

    // Absolute Unix paths with at least two segments (avoids "/api" routes and fractions); not URLs (://).
    [GeneratedRegex(@"(?<prefix>^|[\s'""(=])/(?:home|Users|tmp|var|opt|srv|mnt|media|data|root|etc|usr|private|Volumes|workspace|app|src)(?:/[^\s'""<>|:*?]+)+")]
    private static partial Regex UnixPath();
}
