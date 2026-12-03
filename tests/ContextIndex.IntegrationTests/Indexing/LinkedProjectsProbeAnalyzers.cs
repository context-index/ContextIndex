// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>What an analyzer saw through <see cref="ILinkedProjects"/> while analysing one project (plugin API 1.8).</summary>
internal sealed record LinkedProjectsObservation(IReadOnlyList<PluginProjectLink> Links, IReadOnlyList<LinkedProjectKeys> Answers);

/// <summary>
/// Test analyzers for plugin API 1.8. A <c>.txt</c> file (corpus analyzer) and a <c>.lkf.txt</c> file (file analyzer) hold one directive per line:
/// <c>entity KEY [KIND]</c> defines an entity, <c>rel FROM TO [PROJECT]</c> emits a <c>translated-from</c> relation (with an explicit target
/// project when one is given), <c>ask PROJECT KEY...</c> looks keys up in a linked project and records the answer, and
/// <c>relif FROM TO PROJECT</c> emits the relation only when the lookup says that the key exists (the intended use of the lookup).
/// </summary>
internal static class LinkedProjectsProbe
{
    public const string RelationKind = "translated-from";

    /// <summary>The last observation per analysed project (test projects use unique ids).</summary>
    public static ConcurrentDictionary<string, LinkedProjectsObservation> Observed { get; } = new(StringComparer.Ordinal);

    /// <summary>The last observation of the file analyzer per analysed project.</summary>
    public static ConcurrentDictionary<string, LinkedProjectsObservation> ObservedByFileAnalyzer { get; } = new(StringComparer.Ordinal);

    public static async Task<DocumentAnalysis> AnalyzeAsync(string projectId, ILinkedProjects linked, string content,
        ConcurrentDictionary<string, LinkedProjectsObservation> sink, CancellationToken cancellationToken)
    {
        var analysis = new DocumentAnalysis();
        var answers = new List<LinkedProjectKeys>();
        foreach (var line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (part[0])
            {
                case "entity":
                    analysis.Entities.Add(new ExtractedEntity { Key = part[1], Name = part[1], Kind = part.Length > 2 ? part[2] : EntityKinds.Class });
                    break;
                case "rel":
                    analysis.Relations.Add(new ExtractedRelation { FromKey = part[1], ToKey = part[2], Kind = RelationKind, TargetProjectId = part.Length > 3 ? part[3] : null });
                    break;
                case "ask":
                    answers.Add(await linked.LookupKeysAsync(part[1], part[2..], cancellationToken));
                    break;
                case "relif":
                    var answer = await linked.LookupKeysAsync(part[3], [part[2]], cancellationToken);
                    answers.Add(answer);
                    if (answer.Keys.Any(k => k.Exists))
                        analysis.Relations.Add(new ExtractedRelation { FromKey = part[1], ToKey = part[2], Kind = RelationKind, TargetProjectId = part[3] });
                    break;
            }
        }
        sink[projectId] = new LinkedProjectsObservation(linked.Links, answers);
        return analysis;
    }
}

internal sealed class LinkedProjectsCorpusAnalyzer : ICorpusAnalyzer
{
    public const string AnalyzerId = "linked-test";

    public string Id => AnalyzerId;
    public string DisplayName => "Linked projects corpus test analyzer";
    public string Version => "1";
    public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".txt" && !file.FileName.EndsWith(".lkf.txt", StringComparison.Ordinal);

    public async Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(CorpusContext context, IReadOnlyList<SourceFile> files,
        CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, DocumentAnalysis>();
        foreach (var file in files) results[file.RelativePath] = await LinkedProjectsProbe.AnalyzeAsync(context.ProjectId, context.LinkedProjects, file.Content, LinkedProjectsProbe.Observed, cancellationToken);
        return results;
    }
}

internal sealed class LinkedProjectsFileAnalyzer : IContentAnalyzer
{
    public string Id => "linked-file-test";
    public string DisplayName => "Linked projects file test analyzer";
    public string Version => "1";
    public int Priority => 500;
    public bool CanAnalyze(SourceFileDescriptor file) => file.FileName.EndsWith(".lkf.txt", StringComparison.Ordinal);

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) =>
        LinkedProjectsProbe.AnalyzeAsync(context.ProjectId, context.LinkedProjects, file.Content, LinkedProjectsProbe.ObservedByFileAnalyzer, cancellationToken);
}
