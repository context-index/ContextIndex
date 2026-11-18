using ContextIndex.Application;
using ContextIndex.Domain;
using ContextIndex.Infrastructure;
namespace ContextIndex.Web;

public sealed record IndexJob(string Status, DateTimeOffset? LastStarted, DateTimeOffset? LastFinished,
    int Processed, int Skipped, int Failed, IReadOnlyList<string> Errors);

public sealed class IndexCoordinator(ProjectRegistry registry, IIndexService index, ILogger<IndexCoordinator> logger) : BackgroundService
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IndexJob snapshot = new("idle", null, null, 0, 0, 0, []);
    public IndexJob Snapshot => snapshot;
    public async Task<IndexJob> RunAsync(string? projectId, CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct)) throw new InvalidOperationException("Indexing is already running.");
        try
        {
            snapshot = new IndexJob("running", DateTimeOffset.UtcNow, snapshot.LastFinished, 0, 0, 0, []);
            var state = await registry.ReadAsync(ct);
            var projects = state.Projects.Where(p => p.Enabled && (projectId is null || p.Id == projectId)).ToList();
            if (projectId is not null && projects.Count == 0) throw new KeyNotFoundException("Project not found or disabled.");
            var processed = 0; var skipped = 0; var errors = new List<string>();
            foreach (var project in projects)
            foreach (var folder in project.Folders.Where(f => f.Enabled))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var result = await index.IndexDirectoryAsync(new ProjectDefinition(
                        project.Id, project.Name, folder.Path, true, folder.Id,
                        state.Settings.IncludeCode && folder.Kind != "documentation"), ct);
                    processed += result.Processed;
                    skipped += result.Skipped;
                    errors.AddRange(result.Errors);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    errors.Add($"{project.Id}/{folder.Id}: {ex.Message}");
                    logger.LogWarning(ex, "Indexing skipped folder {Project}/{Folder}", project.Id, folder.Id);
                }
            }
            snapshot = new IndexJob(errors.Count == 0 ? "completed" : "completed-with-errors",
                snapshot.LastStarted, DateTimeOffset.UtcNow, processed, skipped, errors.Count, errors.Take(100).ToArray());
            return snapshot;
        }
        catch
        {
            snapshot = snapshot with { Status = "failed", LastFinished = DateTimeOffset.UtcNow };
            throw;
        }
        finally { gate.Release(); }
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var state = await registry.ReadAsync(stoppingToken);
                if (state.Settings.IndexingMode != "manual")
                {
                    var interval = state.Settings.IndexingMode == "immediate" ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(state.Settings.IntervalMinutes);
                    if (snapshot.LastStarted is null || DateTimeOffset.UtcNow - snapshot.LastStarted > interval)
                        await RunAsync(null, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Background index cycle failed"); }
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }
}
