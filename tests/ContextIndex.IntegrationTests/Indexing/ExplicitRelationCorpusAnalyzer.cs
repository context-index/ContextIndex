// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.IntegrationTests.Indexing;

internal sealed class ExplicitRelationCorpusAnalyzer : ICorpusAnalyzer
{
    public const string SourceProject = "linked-source";
    public const string TargetProject = "linked-target";
    public const string UnlinkedProject = "unlinked";
    public const string MissingProject = "missing";
    public const string SourceKey = "type:linked";
    public const string SharedKey = "type:shared";
    public const string LocalOnlyKey = "type:local-only";
    public const string RelationKind = "linked-to";
    public const string SameKeyRelationKind = "same-key";

    public string Id => "test-explicit-relations";
    public string DisplayName => "Explicit relation target test analyzer";
    public string Version => "1";
    public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".txt";

    public Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(CorpusContext context, IReadOnlyList<SourceFile> files,
        CancellationToken cancellationToken)
    {
        var analysis = new DocumentAnalysis();
        analysis.Entities.Add(new ExtractedEntity
        {
            Key = SharedKey, Name = context.ProjectId == TargetProject ? "UpstreamVersion" : "PortVersion", Kind = EntityKinds.Class,
        });
        if (context.ProjectId == SourceProject)
        {
            analysis.Entities.Add(new ExtractedEntity { Key = SourceKey, Name = "Port", Kind = EntityKinds.Class });
            analysis.Entities.Add(new ExtractedEntity { Key = LocalOnlyKey, Name = "LocalOnly", Kind = EntityKinds.Class });
            analysis.Relations.Add(Relation(SharedKey, null));
            analysis.Relations.Add(Relation(SharedKey, TargetProject));
            analysis.Relations.Add(Relation(LocalOnlyKey, TargetProject));
            analysis.Relations.Add(Relation(SharedKey, UnlinkedProject));
            analysis.Relations.Add(Relation(SharedKey, MissingProject));
            analysis.Relations.Add(Relation(SharedKey, SourceProject));
            analysis.Relations.Add(Relation(SharedKey, TargetProject) with { FromKey = SharedKey, Kind = SameKeyRelationKind });
        }
        return Task.FromResult<IReadOnlyDictionary<string, DocumentAnalysis>>(
            new Dictionary<string, DocumentAnalysis> { [files.Single().RelativePath] = analysis });
    }

    private static ExtractedRelation Relation(string key, string? targetProject) => new()
    {
        FromKey = SourceKey, ToKey = key, TargetProjectId = targetProject, Kind = RelationKind,
    };
}
