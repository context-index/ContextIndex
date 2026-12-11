// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Explorer;

/// <summary>A synthetic source file: the classes it defines (with their methods) and the calls of each method.</summary>
internal sealed record SyntheticFile(string Path, IReadOnlyList<SyntheticType> Types);

internal sealed record SyntheticType(string Name, IReadOnlyList<string> Methods, IReadOnlyList<(string Method, string TargetKey)> Calls);

/// <summary>
/// Writes code-like knowledge straight into a project's knowledge database (no analyzers): one document entity per file,
/// classes contained in the document, methods contained in the classes and <c>calls</c> relations between methods, all
/// verified and resolved exactly within the project (as the linker would).
/// </summary>
internal static class ExplorerTestData
{
    public static string TypeKey(string project, string type) => $"type:{project}.{type}".ToLowerInvariant();

    public static string MethodKey(string project, string type, string method) => $"method:{project}.{type}.{method}()".ToLowerInvariant();

    public static async Task WriteProjectAsync(TestEnvironment env, string projectId, IReadOnlyList<SyntheticFile> files, string? ns = null)
    {
        ns ??= projectId;
        var folder = Path.Combine(env.Root, "sources", projectId);
        Directory.CreateDirectory(folder);
        var project = await env.CreateProjectAsync(projectId, ("src", folder, SourceKind.Code));
        var sourceId = project.Folders[0].Id;
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        foreach (var file in files)
        {
            var documentKey = EntityKey.Document("src", file.Path);
            var entities = new List<ExtractedEntity>
            {
                new() { Key = documentKey, Kind = EntityKinds.Document, Name = Path.GetFileName(file.Path), QualifiedName = "src/" + file.Path, StartLine = 1, EndLine = 40 },
            };
            var relations = new List<ExtractedRelation>();
            var line = 2;
            foreach (var type in file.Types)
            {
                var typeKey = TypeKey(ns, type.Name);
                entities.Add(new ExtractedEntity { Key = typeKey, Kind = EntityKinds.Class, Name = type.Name, QualifiedName = ns + "." + type.Name, StartLine = line, EndLine = line + 10 });
                relations.Add(new ExtractedRelation { FromKey = documentKey, ToKey = typeKey, Kind = RelationKinds.Contains, Line = line });
                foreach (var method in type.Methods)
                {
                    line++;
                    var methodKey = MethodKey(ns, type.Name, method);
                    entities.Add(new ExtractedEntity { Key = methodKey, Kind = EntityKinds.Method, Name = method, ContainerKey = typeKey, StartLine = line, EndLine = line + 1 });
                    relations.Add(new ExtractedRelation { FromKey = typeKey, ToKey = methodKey, Kind = RelationKinds.Contains, Line = line });
                }
                foreach (var (method, target) in type.Calls)
                    relations.Add(new ExtractedRelation { FromKey = MethodKey(ns, type.Name, method), ToKey = target, Kind = RelationKinds.Calls, Line = line });
                line += 2;
            }
            await writer.UpsertDocumentAsync(new DocumentWrite
            {
                ProjectId = projectId, SourceId = sourceId, SourceName = "src", Path = file.Path, DocumentKey = documentKey, Title = Path.GetFileName(file.Path),
                Kind = "csharp", Content = "// synthetic\n", ContentHash = "h" + file.Path.GetHashCode(StringComparison.Ordinal), LineCount = 40, GitBranch = "main",
                AnalyzerFingerprint = "synthetic", Entities = entities, Relations = relations,
            }, CancellationToken.None);
        }
        await ResolveAsync(env, projectId);
    }

    /// <summary>Resolves every relation whose target is defined in the project (exact key match), like the linker.</summary>
    public static async Task ResolveAsync(TestEnvironment env, string projectId)
    {
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        var defined = (await writer.GetEntityCatalogAsync([projectId], CancellationToken.None)).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        var targets = await writer.GetRelationTargetsAsync(projectId, CancellationToken.None);
        var resolutions = targets.Select(t => defined.Contains(t.ToKey)
            ? new RelationResolution(t.Id, t.ToKey, projectId, "exact")
            : new RelationResolution(t.Id, null, null, "unresolved")).ToList();
        foreach (var batch in resolutions.Chunk(5000)) await writer.UpdateResolutionsAsync(batch, CancellationToken.None);
    }
}
