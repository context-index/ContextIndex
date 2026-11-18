using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Domain;
namespace ContextIndex.Application;

public sealed class IndexService(IKnowledgeStore store, IndexOptions options, IEnumerable<IFileAnalyzer>? analyzers = null) : IIndexService
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".md", ".markdown", ".txt", ".cs", ".sql", ".dart" };
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".vs", "bin", "obj", "node_modules", ".dart_tool", "build" };

    public async Task<IndexResult> IndexDirectoryAsync(ProjectDefinition project, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(project.Id)) throw new ArgumentException("Project ID is required.");
        if (!Directory.Exists(project.RootPath)) throw new DirectoryNotFoundException(project.RootPath);
        var processed = 0; var skipped = 0; var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        await store.InitializeAsync(ct);
        foreach (var file in EnumerateSourceFiles(project.RootPath))
        {
            ct.ThrowIfCancellationRequested();
            var ext = Path.GetExtension(file);
            if (!Extensions.Contains(ext) || (!(options.IncludeCode && project.IncludeCode) && ext != ".md" && ext != ".markdown" && ext != ".txt")) { skipped++; continue; }
            try
            {
                var relativeForIdentity = project.SourceId + "/" + Path.GetRelativePath(project.RootPath, file).Replace('\\', '/');
                seen.Add($"{project.Id}:{relativeForIdentity}");
                var info = new FileInfo(file);
                if (info.Length > options.MaxBytesPerFile) { errors.Add($"Exceeded size limit: {file}"); continue; }
                var content = await File.ReadAllTextAsync(file, ct);
                var relative = project.SourceId + "/" + Path.GetRelativePath(project.RootPath, file).Replace('\\', '/');
                var id = $"{project.Id}:{relative}";
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
                var existing = await store.FindDocumentAsync(id, ct);
                if (existing?.Sha256 == hash)
                {
                    if (store is IEmbeddingBackfill backfill)
                        await backfill.BackfillAsync(id, ct);
                    skipped++;
                    continue;
                }
                var (title, numbering) = ext is ".md" or ".markdown"
                    ? MarkdownAnalyzer.ReadHeading(content, Path.GetFileNameWithoutExtension(file))
                    : (Path.GetFileName(file), null);
                var doc = new SourceDocument(id, project.Id, relative, title, numbering, content, hash, DateTimeOffset.UtcNow);
                var chunks = MarkdownAnalyzer.Chunk(doc, options.ChunkTargetLines);
                var analyzer = analyzers?.FirstOrDefault(x => x.Supports(ext));
                IReadOnlyList<KnowledgeEntity> extracted = analyzer is not null
                    ? analyzer.ExtractEntities(doc)
                    : ext is ".md" or ".markdown" or ".sql" or ".txt"
                        ? MarkdownAnalyzer.ExtractEntities(doc) : [];
                var diagram = ext is ".md" or ".markdown" or ".txt" ? DiagramAnalyzer.Extract(doc)
                    : (Entities: (IReadOnlyList<KnowledgeEntity>)[], Relations: (IReadOnlyList<KnowledgeRelation>)[]);
                var entities = extracted.Concat(diagram.Entities).ToArray();
                var relations = (analyzer is not null ? analyzer.ExtractRelations(doc, extracted) :
                    MarkdownAnalyzer.ExtractRelations(doc, extracted)).Concat(diagram.Relations).ToArray();
                await store.UpsertDocumentAsync(doc, chunks, entities, relations, ct);
                processed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                errors.Add($"{file}: {ex.Message}");
            }
        }
        // Remove stale entries only after a completely successful directory traversal.
        // Never modify the original documentation or repository files.
        if (errors.Count == 0 && store is IIndexMaintenance maintenance)
        {
            var storedIds = await maintenance.ListDocumentIdsAsync(project.Id, project.SourceId, ct);
            var removed = storedIds.Where(id => !seen.Contains(id)).ToArray();
            if (removed.Length > 0) await maintenance.DeleteDocumentsAsync(removed, ct);
        }
        return new IndexResult(processed, skipped, errors.Count, errors);
    }

    private static IEnumerable<string> EnumerateSourceFiles(string root)
    {
        // Git lists tracked + untracked non-ignored paths. A repository may be a worktree.
        // Outside Git (or when Git is unavailable) use regular folder enumeration.
        try
        {
            var start = new ProcessStartInfo("git") {
                WorkingDirectory=root, RedirectStandardOutput=true, RedirectStandardError=true,
                UseShellExecute=false, CreateNoWindow=true };
            foreach(var arg in new[] {"ls-files","--cached","--others","--exclude-standard","-z","--","."})
                start.ArgumentList.Add(arg);
            using var process=Process.Start(start);
            if(process is not null)
            {
                var output=process.StandardOutput.ReadToEnd();
                process.WaitForExit(20000);
                if(process.HasExited && process.ExitCode == 0)
                {
                    var basePath=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                    return output.Split('\0',StringSplitOptions.RemoveEmptyEntries)
                        .Select(relative=>Path.GetFullPath(Path.Combine(root,relative)))
                        .Where(path=>path.StartsWith(basePath,StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                        .Where(path=>!new FileInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                }
                if(!process.HasExited)process.Kill(entireProcessTree:true);
            }
        }
        catch(Exception ex) when(ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { /* Non-Git directory: fall back to directory enumeration. */ }
        return EnumerateSafe(root).ToArray();
    }

    private static IEnumerable<string> EnumerateSafe(string root)
    {
        var pending = new Stack<string>(); pending.Push(root);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            IEnumerable<string> children;
            try { children = Directory.EnumerateDirectories(dir).ToArray(); }
            catch (UnauthorizedAccessException) { throw; }
            catch (IOException) { throw; }
            foreach (var child in children)
                if (!Ignored.Contains(Path.GetFileName(child)) && !new DirectoryInfo(child).Attributes.HasFlag(FileAttributes.ReparsePoint)) pending.Push(child);
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir).ToArray(); }
            catch (UnauthorizedAccessException) { throw; }
            catch (IOException) { throw; }
            foreach (var file in files) yield return file;
        }
    }
}
