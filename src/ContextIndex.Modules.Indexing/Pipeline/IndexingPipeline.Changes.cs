// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.FileSelection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DecodeOutcome = ContextIndex.Engine.Text.DecodeOutcome;
using TextDecoder = ContextIndex.Engine.Text.TextDecoder;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// The question the file watcher asks before it queues a run: would a run change the index? It lists the watched folders like a run and
/// compares them with the index by the same rules, but writes nothing (no run, progress, diagnostics or audit entry).
/// </summary>
public sealed partial class IndexingPipeline
{
    /// <summary>
    /// The files the finished run saw and left as they are (binary content, over a size limit, refused by a plugin): they stay different from
    /// the index, and another run would leave them again.
    /// </summary>
    internal IReadOnlySet<string> LeftOut { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// True when a run would change what is indexed of the project's watched folders. Files in <paramref name="leftOut"/> (<see cref="LeftOut"/>
    /// of the last run) are no change. A folder that cannot be listed counts as changed: the run reports the reason.
    /// </summary>
    internal async Task<bool> HasChangesAsync(string projectId, IReadOnlySet<string> leftOut, CancellationToken cancellationToken)
    {
        using var operation = (writer as IKnowledgeStoreOperations)?.BeginOperation();
        var project = await projectsDb.Projects.AsNoTracking().Include(p => p.Folders).FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null) return false;
        var settings = await settingsStore.GetAsync(cancellationToken);
        foreach (var folder in project.Folders.Where(WatchedPaths.Watches).OrderBy(f => f.Name, StringComparer.Ordinal))
            if (policy.CheckFolder(folder) is null && await HasChangesAsync(project, folder, settings, leftOut, cancellationToken)) return true;
        return false;
    }

    private async Task<bool> HasChangesAsync(Project project, SourceFolder folder, SystemSettings settings, IReadOnlySet<string> leftOut, CancellationToken cancellationToken)
    {
        if (ConnectorFor(folder) is not { } connector) return true;
        var filter = FileFilter.Create(folder, settings);
        var nestedExclusion = FileFilter.NestedOtherKindExclusion(folder, project.Folders);
        SourceSnapshot snapshot;
        try
        {
            snapshot = await connector.ScanAsync(folder, new SourceScanOptions
            {
                IsIncluded = filter.IsIncluded,
                IsDirectoryExcluded = path => filter.IsDirectoryExcluded(path) || nestedExclusion(path),
                MaxFileSizeBytes = FileSizeLimits.ResolveKb(folder.MaxFileSizeKb, project.MaxFileSizeKb, settings.MaxFileSizeKb) * 1024L,
                WorkDirectory = paths.GitMirrorsDirectory,
            }, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(ex, "Folder {Folder} of {Project} could not be checked for changes", ContextIndex.Core.Diagnostics.LogText.OneLine(folder.Name), ContextIndex.Core.Diagnostics.LogText.OneLine(project.Id));
            return true;
        }
        if (snapshot.Skipped.Any(s => !leftOut.Contains(LeftOutKey(folder, s)))) return true;
        var stored = (await writer.GetDocumentStatesAsync(project.Id, folder.Id, cancellationToken)).ToDictionary(s => s.Path, StringComparer.Ordinal);
        var listed = new HashSet<string>(StringComparer.Ordinal);
        var rewritten = new List<(SourceEntry Entry, StoredDocumentState Existing)>();
        foreach (var entry in snapshot.Entries)
        {
            if (!listed.Add(entry.RelativePath)) continue;
            stored.TryGetValue(entry.RelativePath, out var existing);
            if (leftOut.Contains(LeftOutKey(folder, entry, existing))) continue;
            if (existing is null) return true;
            // A document a plugin refused to analyze (license) is stored to be tried again by the next run; that alone is no reason for one.
            var fingerprint = FingerprintFor(Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind));
            if (existing.AnalyzerFingerprint != fingerprint && existing.AnalyzerFingerprint != AnalyzerRegistry.RefusedFingerprint(fingerprint)) return true;
            if (NeedsRevisionUpdate(existing, entry, snapshot.Revision)) return true;
            if (!IsUnchanged(entry, existing)) rewritten.Add((entry, existing));
        }
        // An incomplete scan deletes nothing (the run keeps the missing files).
        if (snapshot.Warnings.Count == 0 && stored.Keys.Any(path => !listed.Contains(path))) return true;
        // Written again (a checkout, a generator, a sync program): a change only when the content is another one.
        foreach (var (entry, existing) in rewritten)
            if (await ContentDiffersAsync(folder, connector, entry, existing, cancellationToken)) return true;
        return false;
    }

    /// <summary>Compares a file's content with the indexed one by the content hash the run would store; unknown (unreadable, streamed) counts as different.</summary>
    private async Task<bool> ContentDiffersAsync(SourceFolder folder, ISourceConnector connector, SourceEntry entry, StoredDocumentState existing,
        CancellationToken cancellationToken)
    {
        if (throttle is not null) await throttle.WaitAsync(cancellationToken);
        var descriptor = Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind);
        try
        {
            if (analyzers.IsBinary(descriptor))
            {
                if (entry.SizeBytes != existing.SizeBytes) return true;
                await using var source = await Attachments.AttachmentSource.OpenAsync(ct => connector.OpenReadAsync(folder, entry, ct), SpoolDirectory, cancellationToken);
                return source.Sha256 != existing.ContentHash;
            }
            if (IsStreamed(entry.SizeBytes)) return true;
            var bytes = await connector.ReadAsync(folder, entry, cancellationToken);
            using var cpu = await IndexingCpuBudget.AcquireAsync(cancellationToken);
            using (BackgroundPriority.Enter())
            {
                var decoded = TextDecoder.Decode(bytes);
                return decoded.Outcome != DecodeOutcome.Text || EmbeddingText.Sha256Hex(decoded.Content) != existing.ContentHash;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>A file's state on disk and in the index: the same key later means that nothing changed on either side.</summary>
    private string LeftOutKey(SourceFolder folder, SourceEntry entry, StoredDocumentState? existing) =>
        string.Join('|', folder.Id.ToString("N"), entry.RelativePath, entry.SizeBytes, entry.ModifiedAt?.UtcTicks, entry.ChangeToken,
            FingerprintFor(Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind)), existing?.ContentHash);

    private static string LeftOutKey(SourceFolder folder, SkippedSourceEntry skipped) =>
        string.Join('|', folder.Id.ToString("N"), skipped.RelativePath, skipped.SizeBytes, skipped.Reason);
}
