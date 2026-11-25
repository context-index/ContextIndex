using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.FileSelection;
using ContextIndex.Modules.Indexing.Linking;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Executes one indexing run for one project: scan → incremental change detection (hash, size/mtime, Git blob ids)
/// → rename detection → analysis → atomic store → corpus analysis → linking → embeddings.
/// Source files are only read. Per-file failures are recorded and never abort the run.
/// </summary>
public sealed class IndexingPipeline(
    IProjectsDb projectsDb,
    IIndexingDb indexingDb,
    ISettingsStore settingsStore,
    IKnowledgeIndexWriter writer,
    IEnumerable<ISourceConnector> connectors,
    AnalyzerRegistry analyzers,
    KnowledgeLinker linker,
    EmbeddingIndexer embeddings,
    IIndexProgressTracker progress,
    IDataPaths paths,
    IServiceProvider services,
    ILogger<IndexingPipeline> logger,
    SourcePathPolicy? pathPolicy = null)
{
    private readonly SourcePathPolicy policy = pathPolicy ?? SourcePathPolicy.Unrestricted;
    // Optional resource budget for background indexing (registered by the monitoring module); null = no throttling.
    private readonly IIndexingThrottle? throttle = services.GetService(typeof(IIndexingThrottle)) as IIndexingThrottle;
    private const int MaxDiagnosticsPerRun = 5000;
    private readonly List<ISourceConnector> connectorList = connectors.ToList();

    public async Task ExecuteAsync(IndexRun run, CancellationToken cancellationToken)
    {
        var state = new RunState(run, progress);
        ContextIndex.Core.Diagnostics.ProductMetrics.RunStarted(run.ProjectId, run.Trigger.ToString().ToLowerInvariant());
        try
        {
            var project = await projectsDb.Projects.Include(p => p.Folders)
                .FirstOrDefaultAsync(p => p.Id == run.ProjectId, cancellationToken)
                ?? throw new NotFoundException($"Project '{run.ProjectId}' no longer exists.");
            var settings = await settingsStore.GetAsync(cancellationToken);
            using var breaker = analyzers.BeginRun();
            await PurgeRemovedSourcesAsync(project, cancellationToken);
            var changedDocuments = new List<long>();
            var folders = project.Folders.Where(f => f.Enabled).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            if (folders.Count == 0) state.Diagnostic(null, null, "scan", null, DiagnosticSeverity.Warning, "The project has no enabled source folders.");

            // Worktree mixing blocked by the server policy (a project configured before the policy applied): skip the run.
            if (services.GetService(typeof(WorktreeMixingGuard)) is WorktreeMixingGuard mixingGuard
                && await mixingGuard.FindBlockingAsync(folders, cancellationToken) is { Count: > 0 } blocked)
            {
                foreach (var mixing in blocked)
                    state.Diagnostic(null, null, "scan", "git", DiagnosticSeverity.Error, "Indexing skipped: " + WorktreeMixingGuard.BlockedMessage(mixing));
                run.Status = IndexRunStatus.Failed;
                run.Error = run.Summary = "Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.";
                return;
            }

            var revisions = new List<(string Folder, SourceRevision Revision)>();
            foreach (var folder in folders)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var revision = await IndexFolderAsync(project, folder, settings, state, changedDocuments, cancellationToken);
                if (revision is not null && folder.GitMode is GitMode.Auto or GitMode.WorkingTree) revisions.Add((folder.Name, revision));
                await FlushDiagnosticsAsync(state, cancellationToken);
            }
            // GIT-09: different worktrees/branches of one repository in one project are allowed but flagged.
            foreach (var warning in WorktreeMixing.Detect(revisions))
                state.Diagnostic(null, null, "scan", "git", DiagnosticSeverity.Warning, warning.Message);
            await projectsDb.SaveChangesAsync(cancellationToken);
            // A folder may have been removed while this run was writing its documents.
            await PurgeRemovedSourcesAsync(project, cancellationToken);

            state.Report(IndexPhases.Linking, null, null);
            var linkStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            LinkResult link;
            using (await IndexingCpuBudget.AcquireAsync(cancellationToken))
                link = await linker.LinkProjectAsync(project.Id, changedDocuments, run.FullRebuild, cancellationToken);
            state.Linking = System.Diagnostics.Stopwatch.GetElapsedTime(linkStarted);
            logger.LogInformation("Linked {Project}: {Resolved} resolved, {Unresolved} unresolved, {Ambiguous} ambiguous, {Mentions} inferred mentions",
                project.Id, link.RelationsResolved, link.Unresolved, link.Ambiguous, link.MentionsCreated);

            state.Report(IndexPhases.Embedding, null, null);
            var embedStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            var embedding = await embeddings.EmbedProjectAsync(project.Id, (done, total) => state.ReportEmbeddings(done, total), cancellationToken);
            state.Embedding = System.Diagnostics.Stopwatch.GetElapsedTime(embedStarted);
            run.ChunksEmbedded = embedding.Embedded;
            run.TokensEmbedded = embedding.Tokens;
            run.EmbeddingsPending = (int)Math.Min(int.MaxValue, embedding.Pending);
            if (embedding.Message is not null)
                state.Diagnostic(null, null, "embed", "embeddings", embedding.Degraded ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info, embedding.Message);

            run.Summary = $"{run.FilesAdded} added, {run.FilesChanged} changed, {run.FilesRenamed} renamed, {run.FilesDeleted} deleted, " +
                          $"{run.FilesUnchanged} unchanged, {run.FilesFailed} failed; {link.Unresolved} unresolved relations; " +
                          $"{run.ChunksEmbedded} chunks embedded" + (run.EmbeddingsPending > 0 ? $", {run.EmbeddingsPending} pending" : "");
            run.Status = state.ErrorCount > 0 || run.FilesFailed > 0 ? IndexRunStatus.CompletedWithErrors : IndexRunStatus.Succeeded;
            logger.LogInformation("Indexed {Project} in {Total:0.0} s: scan and files {Files:0.0} s, corpus analysis {Corpus:0.0} s, linking {Linking:0.0} s, embeddings {Embedding:0.0} s ({Summary})",
                project.Id, state.Elapsed.TotalSeconds, (state.Elapsed - state.CorpusAnalysis - state.Linking - state.Embedding).TotalSeconds,
                state.CorpusAnalysis.TotalSeconds, state.Linking.TotalSeconds, state.Embedding.TotalSeconds, run.Summary);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            run.Status = IndexRunStatus.Cancelled;
            run.Summary = "Cancelled.";
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Indexing run {RunId} for {Project} failed", run.Id, run.ProjectId);
            run.Status = IndexRunStatus.Failed;
            run.Error = ex.Message;
            state.Diagnostic(null, null, "run", null, DiagnosticSeverity.Error, ex.Message);
        }
        finally
        {
            state.CompleteMetrics();
            ContextIndex.Core.Diagnostics.ProductMetrics.RunFinished(run.ProjectId, run.Trigger.ToString().ToLowerInvariant(), run.Status.ToString().ToLowerInvariant(),
                state.Elapsed.TotalSeconds,
                new Dictionary<string, int>
                {
                    ["added"] = run.FilesAdded, ["changed"] = run.FilesChanged, ["renamed"] = run.FilesRenamed, ["unchanged"] = run.FilesUnchanged,
                    ["deleted"] = run.FilesDeleted, ["failed"] = run.FilesFailed, ["skipped"] = run.FilesSkipped,
                },
                new Dictionary<string, double>
                {
                    ["scan"] = run.ScanMs / 1000.0, ["read"] = run.ReadMs / 1000.0, ["parse"] = run.ParseMs / 1000.0, ["store"] = run.StoreMs / 1000.0,
                    ["corpus"] = run.CorpusMs / 1000.0, ["link"] = run.LinkMs / 1000.0, ["embed"] = run.EmbedMs / 1000.0,
                },
                run.ChunksEmbedded);
            try { await FlushDiagnosticsAsync(state, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not persist indexing diagnostics"); }
            progress.Report(state.Snapshot(run.Status == IndexRunStatus.Failed ? IndexPhases.Failed : IndexPhases.Completed));
        }
    }

    /// <summary>Indexes one folder; returns the scanned revision (null when the folder could not be scanned).</summary>
    private async Task<SourceRevision?> IndexFolderAsync(Project project, SourceFolder folder, SystemSettings settings, RunState state,
        List<long> changedDocuments, CancellationToken cancellationToken)
    {
        var run = state.Run;
        // Re-check the server's source policy (allowed roots, denied data directory, remote hosts) on every run.
        // The diagnostic omits server paths and roots (project readers see diagnostics); administrators see the details and
        // the configuration to add under Administration -> Diagnostics (SourcePolicyService).
        if (policy.CheckFolder(folder) is { } violation)
        {
            state.Diagnostic(folder.Id, null, "scan", Coordination.SourcePolicyService.DiagnosticComponent, DiagnosticSeverity.Error,
                $"Folder '{folder.Name}' is not indexed: {violation.Summary}");
            return null;
        }
        var connector = connectorList.Where(c => SafeCanHandle(c, folder)).OrderByDescending(c => c.Priority).FirstOrDefault();
        if (connector is null)
        {
            state.Diagnostic(folder.Id, null, "scan", null, DiagnosticSeverity.Error, $"No source connector can read folder '{folder.Name}'.");
            return null;
        }
        var filter = FileFilter.Create(folder, settings);
        state.Report(IndexPhases.Scanning, folder.Name, null);
        var scanStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        var (snapshot, scanError, attempts) = await RetryPolicy.ExecuteAsync(ct => connector.ScanAsync(folder, new SourceScanOptions
        {
            IsIncluded = filter.IsIncluded,
            IsDirectoryExcluded = filter.IsDirectoryExcluded,
            MaxFileSizeBytes = folder.MaxFileSizeKb * 1024L,
            WorkDirectory = paths.GitMirrorsDirectory,
        }, ct), settings.MaxRetryAttempts, cancellationToken);
        state.Scan += System.Diagnostics.Stopwatch.GetElapsedTime(scanStarted);
        if (snapshot is null)
        {
            // Keep the existing index for this folder; never delete on a failed scan.
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Error,
                $"Scanning '{folder.Name}' failed after {attempts} attempt(s): {scanError?.Message}", attempts: attempts);
            return null;
        }
        foreach (var warning in snapshot.Warnings.Take(100))
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Warning, warning);
        foreach (var notice in snapshot.Notices.Take(100))
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Warning, notice);
        foreach (var error in filter.PatternErrors.Take(20))
            state.Diagnostic(folder.Id, null, "scan", null, DiagnosticSeverity.Warning, error);

        var entries = snapshot.Entries.DistinctBy(e => e.RelativePath, StringComparer.Ordinal).ToList();
        run.FilesDiscovered += entries.Count;
        state.AddToTotal(entries.Count);
        var stored = (await writer.GetDocumentStatesAsync(project.Id, folder.Id, cancellationToken))
            .ToDictionary(s => s.Path, StringComparer.Ordinal);
        var entryPaths = new HashSet<string>(entries.Select(e => e.RelativePath), StringComparer.Ordinal);
        var missing = stored.Values.Where(s => !entryPaths.Contains(s.Path)).ToList();
        var missingByHash = missing.GroupBy(s => s.ContentHash, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new Queue<StoredDocumentState>(g), StringComparer.Ordinal);
        var toDelete = new HashSet<long>(missing.Select(m => m.Id));
        var processed = new Dictionary<string, (long Id, string Content)>(StringComparer.Ordinal);
        var changes = new CorpusChanges();
        var corpusDirty = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gone in missing)
            foreach (var corpus in analyzers.CorpusAnalyzersFor(Descriptor(gone.Path, 0, folder.Kind))) corpusDirty.Add(corpus.Id);

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.Report(IndexPhases.Indexing, folder.Name, entry.RelativePath);
            var descriptor = Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind);
            var fingerprint = analyzers.FingerprintFor(descriptor);
            stored.TryGetValue(entry.RelativePath, out var existing);
            try
            {
                if (existing is not null && !run.FullRebuild && existing.AnalyzerFingerprint == fingerprint && IsUnchanged(entry, existing))
                {
                    await UpdateRevisionIfNeededAsync(existing, entry, snapshot.Revision, cancellationToken);
                    run.FilesUnchanged++;
                    continue;
                }

                if (throttle is not null) await throttle.WaitAsync(cancellationToken);
                var readStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                var (bytes, readError, readAttempts) = await RetryPolicy.ExecuteAsync(ct => connector.ReadAsync(folder, entry, ct), settings.MaxRetryAttempts, cancellationToken);
                state.Read += System.Diagnostics.Stopwatch.GetElapsedTime(readStarted);
                state.BytesRead += bytes?.Length ?? 0;
                // Decoding, analysis, chunking and the store are CPU work: one slot of the process-wide indexing CPU budget
                // (shared with the other runs and the embedding workers) per file.
                using var cpu = await IndexingCpuBudget.AcquireAsync(cancellationToken);
                if (bytes is null)
                {
                    run.FilesFailed++;
                    state.Diagnostic(folder.Id, entry.RelativePath, "read", connector.Id, DiagnosticSeverity.Error,
                        $"Could not read file: {readError?.Message}", attempts: readAttempts);
                    continue; // the previously indexed version (if any) stays searchable
                }

                var decoded = TextDecoder.Decode(bytes);
                if (decoded.Outcome != DecodeOutcome.Text)
                {
                    run.FilesSkipped++;
                    if (existing is not null) toDelete.Add(existing.Id);
                    state.Diagnostic(folder.Id, entry.RelativePath, "read", null, DiagnosticSeverity.Info,
                        decoded.Outcome == DecodeOutcome.Binary ? "Skipped binary file." : "Skipped generated file.");
                    continue;
                }

                var contentHash = EmbeddingText.Sha256Hex(decoded.Content);
                if (existing is not null && !run.FullRebuild && existing.ContentHash == contentHash && existing.AnalyzerFingerprint == fingerprint)
                {
                    await writer.UpdateDocumentRevisionAsync(existing.Id, entry.ModifiedAt, entry.ChangeToken, snapshot.Revision.Branch,
                        snapshot.Revision.Commit, entry.Uncommitted, cancellationToken);
                    run.FilesUnchanged++;
                    continue;
                }

                long? existingId = existing?.Id;
                var renamed = false;
                SourceFile? previousVersion = null;
                if (existing is null && missingByHash.TryGetValue(contentHash, out var candidates) && candidates.Count > 0)
                {
                    var previous = candidates.Dequeue();
                    existingId = previous.Id;
                    toDelete.Remove(previous.Id);
                    renamed = true;
                    previousVersion = SourceFileOf(previous.Path, decoded.Content, folder.Kind);
                }
                else if (existing is not null && analyzers.CorpusAnalyzersFor(descriptor).Any(a => a is IIncrementalCorpusAnalyzer))
                {
                    // Incremental corpus analyzers compare the previous version with the new one.
                    var previousContent = existing.ContentHash == contentHash ? decoded.Content : await writer.GetDocumentContentAsync(existing.Id, cancellationToken);
                    if (previousContent is null) changes.PreviousVersionsComplete = false;
                    else previousVersion = SourceFileOf(entry.RelativePath, previousContent, folder.Kind);
                }

                var context = new AnalysisContext
                {
                    ProjectId = project.Id,
                    SourceName = folder.Name,
                    SourceKind = folder.Kind,
                    DocumentKey = EntityKey.Document(folder.Name, entry.RelativePath),
                    FactCertainty = filter.FactCertaintyFor(entry.RelativePath),
                    Services = services,
                    ChunkTargetCharacters = settings.ChunkTargetCharacters,
                    ChunkMaxCharacters = settings.ChunkMaxCharacters,
                };
                var file = new SourceFile(entry.RelativePath, System.IO.Path.GetExtension(entry.RelativePath).ToLowerInvariant(), decoded.Content, folder.Kind);
                var parseStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                var analysis = await analyzers.AnalyzeAsync(context, file, cancellationToken);
                foreach (var diagnostic in analysis.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).Take(20))
                    state.Diagnostic(folder.Id, entry.RelativePath, "analyze", diagnostic.AnalyzerId, diagnostic.Severity, diagnostic.Message, diagnostic.Line);
                if (analyzers.WasRefused(analysis))
                {
                    // A plugin refused the work (license): never replace what is indexed with a partial result. Existing documents stay
                    // as they are; new ones are stored with a fingerprint that makes the next run analyze them again.
                    if (existing is not null)
                    {
                        run.FilesUnchanged++;
                        continue;
                    }
                    fingerprint = AnalyzerRegistry.RefusedFingerprint(fingerprint);
                }

                var write = DocumentBuilder.Build(project.Id, folder, entry, snapshot.Revision, decoded.Content, contentHash, analysis,
                    fingerprint, existingId, settings.ChunkTargetCharacters, settings.ChunkMaxCharacters);
                var storeStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                state.Parse += System.Diagnostics.Stopwatch.GetElapsedTime(parseStarted, storeStarted);
                var id = await writer.UpsertDocumentAsync(write, cancellationToken);
                state.Store += System.Diagnostics.Stopwatch.GetElapsedTime(storeStarted);
                changedDocuments.Add(id);
                if (renamed) run.FilesRenamed++;
                else if (existing is null) run.FilesAdded++;
                else run.FilesChanged++;
                run.ChunksWritten += write.Chunks.Count;
                ContextIndex.Core.Diagnostics.ProductMetrics.ChunksWritten(project.Id, write.Chunks.Count);
                run.EntitiesExtracted += write.Entities.Count;
                run.RelationsExtracted += write.Relations.Count;
                foreach (var corpus in analyzers.CorpusAnalyzersFor(descriptor))
                {
                    corpusDirty.Add(corpus.Id);
                    processed[entry.RelativePath] = (id, decoded.Content);
                }
                if (previousVersion is not null) changes.PreviousVersions.Add(previousVersion);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                run.FilesFailed++;
                logger.LogWarning(ex, "Indexing {Path} in {Project}/{Folder} failed", entry.RelativePath, project.Id, folder.Name);
                state.Diagnostic(folder.Id, entry.RelativePath, "store", null, DiagnosticSeverity.Error, $"{ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                state.FileDone();
            }
        }

        // Documents leaving the corpus (deleted, or now binary/generated): keep their last content for incremental corpus analyzers.
        if (toDelete.Count > 0 && analyzers.CorpusAnalyzers.Any(a => a is IIncrementalCorpusAnalyzer))
        {
            var leaving = stored.Values.Where(s => toDelete.Contains(s.Id)
                && analyzers.CorpusAnalyzersFor(Descriptor(s.Path, s.SizeBytes, folder.Kind)).Any(a => a is IIncrementalCorpusAnalyzer));
            foreach (var document in leaving)
            {
                var content = await writer.GetDocumentContentAsync(document.Id, cancellationToken);
                if (content is null) changes.PreviousVersionsComplete = false;
                else changes.PreviousVersions.Add(SourceFileOf(document.Path, content, folder.Kind));
            }
        }

        if (snapshot.Warnings.Count == 0)
        {
            if (toDelete.Count > 0)
            {
                await writer.DeleteDocumentsAsync(toDelete, cancellationToken);
                run.FilesDeleted += toDelete.Count;
            }
        }
        else if (toDelete.Count > 0)
        {
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Warning,
                $"The scan was incomplete; {toDelete.Count} missing file(s) were kept in the index for safety.");
        }

        var corpusStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        await RunCorpusAnalyzersAsync(project, folder, entries, stored, processed, toDelete, corpusDirty, changes, state, cancellationToken);
        state.CorpusAnalysis += System.Diagnostics.Stopwatch.GetElapsedTime(corpusStarted);

        folder.LastIndexedAt = DateTimeOffset.UtcNow;
        folder.LastIndexedCommit = snapshot.Revision.Commit;
        folder.LastIndexedBranch = snapshot.Revision.Branch;
        return snapshot.Revision;
    }

    private async Task RunCorpusAnalyzersAsync(Project project, SourceFolder folder, IReadOnlyList<SourceEntry> entries,
        IReadOnlyDictionary<string, StoredDocumentState> stored, Dictionary<string, (long Id, string Content)> processed,
        IReadOnlySet<long> deleted, HashSet<string> dirty, CorpusChanges changes, RunState state, CancellationToken cancellationToken)
    {
        foreach (var analyzer in analyzers.CorpusAnalyzers)
        {
            var incremental = analyzer as IIncrementalCorpusAnalyzer;
            var stateKey = CorpusStateKey(analyzer, folder);
            string? previousState = null;
            if (incremental is not null && !state.Run.FullRebuild)
            {
                previousState = await writer.GetMetaAsync(project.Id, stateKey, cancellationToken);
                // No state: the last analysis did not complete (or predates incremental analysis); analyze everything once.
                if (string.IsNullOrEmpty(previousState)) dirty.Add(analyzer.Id);
            }
            if (!dirty.Contains(analyzer.Id) && !state.Run.FullRebuild) continue;
            state.Report(IndexPhases.AnalyzingCorpus, folder.Name, analyzer.DisplayName);
            var files = new List<SourceFile>();
            var ids = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                var descriptor = Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind);
                if (!analyzer.CanAnalyze(descriptor)) continue;
                long id;
                string? content;
                if (processed.TryGetValue(entry.RelativePath, out var fresh)) { id = fresh.Id; content = fresh.Content; }
                else if (stored.TryGetValue(entry.RelativePath, out var old) && !deleted.Contains(old.Id))
                {
                    id = old.Id;
                    content = await writer.GetDocumentContentAsync(old.Id, cancellationToken);
                }
                else continue;
                if (content is null) continue;
                ids[entry.RelativePath] = id;
                files.Add(new SourceFile(entry.RelativePath, System.IO.Path.GetExtension(entry.RelativePath).ToLowerInvariant(), content, folder.Kind));
            }
            if (files.Count == 0)
            {
                // Nothing left to analyze: a later corpus starts from a full analysis.
                if (incremental is not null && !string.IsNullOrEmpty(previousState)) await writer.SetMetaAsync(project.Id, stateKey, "", cancellationToken);
                continue;
            }
            var filter = FileFilter.Create(folder, await settingsStore.GetAsync(cancellationToken));
            var context = new CorpusContext
            {
                ProjectId = project.Id,
                SourceName = folder.Name,
                SourceKind = folder.Kind,
                DocumentKeyFor = path => EntityKey.Document(folder.Name, path),
                FactCertainty = filter.FactCertaintyFor(files[0].RelativePath),
                Services = services,
            };
            IReadOnlyDictionary<string, DocumentAnalysis>? results;
            string? error;
            IncrementalCorpusResult? incrementalResult = null;
            if (incremental is not null)
            {
                var request = new IncrementalCorpusRequest
                {
                    Files = files,
                    ChangedPaths = state.Run.FullRebuild || !changes.PreviousVersionsComplete || string.IsNullOrEmpty(previousState)
                        ? null
                        : processed.Keys.Where(p => analyzer.CanAnalyze(Descriptor(p, 0, folder.Kind))).ToList(),
                    PreviousVersions = changes.PreviousVersions.Where(f => analyzer.CanAnalyze(Descriptor(f.RelativePath, 0, folder.Kind))).ToList(),
                    PreviousState = previousState,
                };
                (incrementalResult, error) = await analyzers.AnalyzeCorpusIncrementalAsync(incremental, context, request, cancellationToken);
                results = incrementalResult?.Results;
            }
            else
            {
                (results, error) = await analyzers.AnalyzeCorpusAsync(analyzer, context, files, cancellationToken);
            }
            if (results is null)
            {
                state.Diagnostic(folder.Id, null, "analyze", analyzer.Id, DiagnosticSeverity.Error, error ?? "Corpus analysis failed.");
                // The stored facts of the changed files are now outdated: the next run must analyze everything.
                if (incremental is not null) await writer.SetMetaAsync(project.Id, stateKey, "", cancellationToken);
                continue;
            }
            if (incrementalResult is not null)
            {
                logger.LogInformation("Corpus analyzer {Analyzer} on {Project}/{Folder}: {Mode}, {Explanation}", analyzer.Id, project.Id, folder.Name,
                    incrementalResult.IsFullAnalysis ? "full analysis" : "incremental analysis", incrementalResult.Explanation);
                // Replacing facts in several transactions: until all are written, the state must not claim a complete analysis.
                await writer.SetMetaAsync(project.Id, stateKey, "", cancellationToken);
            }
            // A full analysis replaces the facts of every file (files without results get none); an incremental one only those it returned.
            var targets = incrementalResult is { IsFullAnalysis: false } ? files.Where(f => results.ContainsKey(f.RelativePath)).ToList() : files;
            var replacements = new List<AnalysisReplacement>(targets.Count);
            foreach (var file in targets)
            {
                var documentKey = EntityKey.Document(folder.Name, file.RelativePath);
                results.TryGetValue(file.RelativePath, out var analysis);
                analysis ??= new DocumentAnalysis();
                foreach (var diagnostic in analysis.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).Take(10))
                    state.Diagnostic(folder.Id, file.RelativePath, "analyze", diagnostic.AnalyzerId ?? analyzer.Id, diagnostic.Severity, diagnostic.Message, diagnostic.Line);
                var relations = new List<ExtractedRelation>(analysis.Relations);
                var entities = analysis.Entities.Where(e => e.Key != documentKey).ToList();
                DocumentBuilder.AddStructuralRelations(documentKey, entities, relations);
                var cleaned = new DocumentAnalysis();
                cleaned.Entities.AddRange(entities);
                cleaned.Relations.AddRange(relations);
                cleaned.Deduplicate();
                replacements.Add(new AnalysisReplacement(ids[file.RelativePath], "corpus:" + analyzer.Id, cleaned.Entities, cleaned.Relations));
                state.Run.EntitiesExtracted += cleaned.Entities.Count;
                state.Run.RelationsExtracted += cleaned.Relations.Count;
            }
            foreach (var batch in replacements.Chunk(200))
                await writer.ReplaceAnalysisAsync(batch, cancellationToken);
            // "complete" marks an analysis that the analyzer cannot continue incrementally: the next change analyzes everything.
            if (incrementalResult is not null) await writer.SetMetaAsync(project.Id, stateKey, incrementalResult.State ?? "complete", cancellationToken);
        }
    }

    /// <summary>Per source folder state of an incremental corpus analyzer (see <see cref="IIncrementalCorpusAnalyzer"/>).</summary>
    internal static string CorpusStateKey(ICorpusAnalyzer analyzer, SourceFolder folder) => $"corpus-state:{analyzer.Id}:{folder.Id:N}";

    private static SourceFile SourceFileOf(string path, string content, SourceKind kind) =>
        new(path, System.IO.Path.GetExtension(path).ToLowerInvariant(), content, kind);

    /// <summary>Change set of a folder for incremental corpus analyzers.</summary>
    private sealed class CorpusChanges
    {
        /// <summary>Previous content of changed, renamed and removed files.</summary>
        public List<SourceFile> PreviousVersions { get; } = [];
        /// <summary>False when a previous version could not be read: the change set is unknown and the analysis must be full.</summary>
        public bool PreviousVersionsComplete { get; set; } = true;
    }

    /// <summary>Deletes indexed documents of source folders that are no longer part of the project.</summary>
    private async Task PurgeRemovedSourcesAsync(Project project, CancellationToken cancellationToken)
    {
        var current = (await projectsDb.SourceFolders.AsNoTracking().Where(f => f.ProjectId == project.Id).Select(f => f.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var sourceId in await writer.GetSourceIdsAsync(project.Id, cancellationToken))
        {
            if (current.Contains(sourceId)) continue;
            logger.LogInformation("Removing index data of deleted folder {Source} from {Project}", sourceId, project.Id);
            await writer.DeleteSourceAsync(project.Id, sourceId, cancellationToken);
        }
    }

    private async Task UpdateRevisionIfNeededAsync(StoredDocumentState existing, SourceEntry entry, SourceRevision revision, CancellationToken cancellationToken)
    {
        if (!string.Equals(existing.GitCommit, revision.Commit, StringComparison.Ordinal) || existing.Uncommitted != entry.Uncommitted)
        {
            await writer.UpdateDocumentRevisionAsync(existing.Id, entry.ModifiedAt, entry.ChangeToken, revision.Branch, revision.Commit,
                entry.Uncommitted, cancellationToken);
        }
    }

    private static bool IsUnchanged(SourceEntry entry, StoredDocumentState existing)
    {
        if (entry.ChangeToken is not null && existing.ChangeToken is not null)
            return string.Equals(entry.ChangeToken, existing.ChangeToken, StringComparison.Ordinal);
        if (entry.SizeBytes != existing.SizeBytes || entry.ModifiedAt is null || existing.ModifiedAt is null) return false;
        return Math.Abs((entry.ModifiedAt.Value - existing.ModifiedAt.Value).TotalSeconds) < 1;
    }

    private static SourceFileDescriptor Descriptor(string path, long size, SourceKind kind) =>
        new(path, System.IO.Path.GetExtension(path).ToLowerInvariant(), size, kind);

    private static bool SafeCanHandle(ISourceConnector connector, SourceFolder folder)
    {
        try { return connector.CanHandle(folder); }
        catch (Exception) { return false; }
    }

    private async Task FlushDiagnosticsAsync(RunState state, CancellationToken cancellationToken)
    {
        var pending = state.TakePendingDiagnostics();
        if (pending.Count == 0) return;
        indexingDb.IndexDiagnostics.AddRange(pending);
        await indexingDb.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Mutable per-run bookkeeping (counters, progress, buffered diagnostics).</summary>
    private sealed class RunState(IndexRun run, IIndexProgressTracker tracker)
    {
        private readonly List<IndexDiagnostic> pending = [];
        private readonly DateTimeOffset startedAt = run.StartedAt ?? DateTimeOffset.UtcNow;
        private int totalDiagnostics;
        private int filesTotal;
        private int filesProcessed;
        private int embeddingsTotal;
        private int embeddingsDone;
        private string phase = IndexPhases.Starting;
        private string? source;
        private string? file;

        public IndexRun Run { get; } = run;
        public int ErrorCount { get; private set; }
        private readonly long started = System.Diagnostics.Stopwatch.GetTimestamp();
        public TimeSpan Elapsed => System.Diagnostics.Stopwatch.GetElapsedTime(started);
        public TimeSpan CorpusAnalysis { get; set; }
        public TimeSpan Linking { get; set; }
        public TimeSpan Embedding { get; set; }
        public TimeSpan Scan { get; set; }
        public TimeSpan Read { get; set; }
        public TimeSpan Parse { get; set; }
        public TimeSpan Store { get; set; }
        public long BytesRead { get; set; }
        private readonly TimeSpan cpuAtStart = Environment.CpuUsage.TotalTime;
        private long peakWorkingSet = Environment.WorkingSet;

        public void AddToTotal(int count) => filesTotal += count;

        public void FileDone()
        {
            ContextIndex.Core.Diagnostics.ProductMetrics.FileProcessed(Run.ProjectId);
            // Sampling the working set costs microseconds; every 32 files is enough for the peak of a run.
            if (++filesProcessed % 32 == 0) peakWorkingSet = Math.Max(peakWorkingSet, Environment.WorkingSet);
        }

        /// <summary>Copies phase timings and resource use to the run (persisted with it).</summary>
        public void CompleteMetrics()
        {
            Run.ScanMs = (long)Scan.TotalMilliseconds;
            Run.ReadMs = (long)Read.TotalMilliseconds;
            Run.ParseMs = (long)Parse.TotalMilliseconds;
            Run.StoreMs = (long)Store.TotalMilliseconds;
            Run.CorpusMs = (long)CorpusAnalysis.TotalMilliseconds;
            Run.LinkMs = (long)Linking.TotalMilliseconds;
            Run.EmbedMs = (long)Embedding.TotalMilliseconds;
            Run.BytesRead = BytesRead;
            Run.CpuTimeMs = (long)Math.Max(0, (Environment.CpuUsage.TotalTime - cpuAtStart).TotalMilliseconds);
            Run.PeakWorkingSetBytes = Math.Max(peakWorkingSet, Environment.WorkingSet);
        }

        public void Report(string newPhase, string? currentSource, string? currentFile)
        {
            phase = newPhase;
            source = currentSource;
            file = currentFile;
            tracker.Report(Snapshot(phase));
        }

        public void ReportEmbeddings(int done, int total)
        {
            embeddingsDone = done;
            embeddingsTotal = total;
            tracker.Report(Snapshot(IndexPhases.Embedding));
        }

        public IndexProgress Snapshot(string currentPhase) => new()
        {
            RunId = Run.Id, ProjectId = Run.ProjectId, Phase = currentPhase, CurrentSource = source, CurrentFile = file,
            FilesTotal = filesTotal, FilesProcessed = filesProcessed, EmbeddingsTotal = embeddingsTotal, EmbeddingsDone = embeddingsDone,
            Errors = ErrorCount, StartedAt = startedAt, Counters = IndexRunCounters.Of(Run),
        };

        public void Diagnostic(Guid? sourceId, string? path, string stage, string? component, DiagnosticSeverity severity, string message,
            int? line = null, int attempts = 1)
        {
            if (severity == DiagnosticSeverity.Error) { ErrorCount++; ContextIndex.Core.Diagnostics.ProductMetrics.IndexingError(stage); }
            totalDiagnostics++;
            if (totalDiagnostics > MaxDiagnosticsPerRun) return;
            pending.Add(new IndexDiagnostic
            {
                RunId = Run.Id, ProjectId = Run.ProjectId, SourceId = sourceId, Path = path, Stage = stage, Component = component,
                Severity = severity, Message = message.Length > 2000 ? message[..2000] : message, Line = line, Attempts = attempts,
            });
            if (totalDiagnostics == MaxDiagnosticsPerRun)
            {
                pending.Add(new IndexDiagnostic
                {
                    RunId = Run.Id, ProjectId = Run.ProjectId, Stage = "run", Severity = DiagnosticSeverity.Warning,
                    Message = $"More than {MaxDiagnosticsPerRun} diagnostics; further entries are suppressed.",
                });
            }
        }

        public List<IndexDiagnostic> TakePendingDiagnostics()
        {
            var copy = pending.ToList();
            pending.Clear();
            return copy;
        }
    }
}
