using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Text;

namespace ContextIndex.Infrastructure.Connectors;

/// <summary>
/// Plain file-system enumeration (non-Git folders, or <see cref="GitMode.None"/>). Honors .gitignore files when
/// <see cref="SourceFolder.RespectGitIgnore"/> is set, skips symbolic links/reparse points and reports unreadable
/// directories as warnings (the pipeline then keeps previously indexed files instead of deleting them).
/// </summary>
public sealed class FileSystemConnector : ISourceConnector
{
    public string Id => "filesystem";
    public string DisplayName => "File system";
    public int Priority => 10;

    public bool CanHandle(SourceFolder folder) =>
        folder.GitMode is GitMode.None or GitMode.Auto or GitMode.WorkingTree && Directory.Exists(folder.Path);

    public Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(folder.Path);
        var entries = new List<SourceEntry>();
        var warnings = new List<string>();
        var ignore = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
        var pending = new Stack<string>();
        pending.Push(root);
        var enumeration = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            var relativeDirectory = Relative(root, directory);
            if (folder.RespectGitIgnore)
            {
                var gitignore = Path.Combine(directory, ".gitignore");
                if (File.Exists(gitignore))
                {
                    try { ignore.Add(File.ReadAllLines(gitignore), relativeDirectory); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add($"Cannot read {Relative(root, gitignore)}: {ex.Message}"); }
                }
            }
            string[] subdirectories;
            string[] files;
            try
            {
                subdirectories = Directory.GetDirectories(directory, "*", enumeration);
                files = Directory.GetFiles(directory, "*", enumeration);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Cannot read directory '{relativeDirectory}': {ex.Message}");
                continue;
            }
            foreach (var sub in subdirectories.OrderBy(s => s, StringComparer.Ordinal))
            {
                var rel = Relative(root, sub);
                var name = Path.GetFileName(sub);
                if (name is ".git" || options.IsDirectoryExcluded(rel) || ignore.IsIgnored(rel, isDirectory: true)) continue;
                pending.Push(sub);
            }
            foreach (var file in files)
            {
                var rel = Relative(root, file);
                if (!options.IsIncluded(rel) || ignore.IsIgnored(rel)) continue;
                FileInfo info;
                try { info = new FileInfo(file); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add($"Cannot stat '{rel}': {ex.Message}"); continue; }
                if (info.Length > options.MaxFileSizeBytes) continue;
                entries.Add(new SourceEntry(rel, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), null, false));
            }
        }
        // Oversized files are an intentional exclusion (not an incomplete scan), so they are not reported as warnings.
        // Invalid .gitignore lines are skipped (reported as notices) instead of failing the scan on every run.
        return Task.FromResult(new SourceSnapshot(Git.GitRepositoryProbe.NotRepository, entries, warnings) { Notices = ignore.Errors.ToList() });
    }

    public async Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken)
    {
        var path = SafeCombine(folder.Path, entry.RelativePath);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        var buffer = new byte[stream.Length];
        await stream.ReadExactlyAsync(buffer, cancellationToken);
        return buffer;
    }

    internal static string Relative(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        return relative == "." ? "" : relative;
    }

    /// <summary>Combines a root and a relative path and rejects paths that escape the root.</summary>
    internal static string SafeCombine(string root, string relativePath)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(fullRoot, comparison)) throw new UnauthorizedAccessException("Path escapes the source folder.");
        return full;
    }
}
