// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Storage;

namespace ContextIndex.Infrastructure.Portability;

/// <summary>Checks the rows of a bundle and rewrites them for the importing server (project id, folder ids, vectors).</summary>
internal static class BundleRows
{
    public static KnowledgeBatch Rewrite(KnowledgeBatch batch, string from, string to, IReadOnlyDictionary<Guid, Guid> sources, string? modelKey, int dimensions)
    {
        return new KnowledgeBatch
        {
            Documents = batch.Documents.Select(d =>
            {
                Id(d.Id);
                if (!SafeRelativePath(d.Path)) throw Damaged("A document path of the bundle is not a relative path.");
                return d with { ProjectId = to, SourceId = Source(d.SourceId) };
            }).ToList(),
            Chunks = batch.Chunks.Select(c => { Id(c.Id); Id(c.DocumentId); return c with { ProjectId = to }; }).ToList(),
            Sections = batch.Sections.Select(s => { Id(s.Id); Id(s.DocumentId); return s with { ProjectId = to, SourceId = Source(s.SourceId) }; }).ToList(),
            Entities = batch.Entities.Select(e => { Id(e.Id); Id(e.DocumentId); return e with { ProjectId = to }; }).ToList(),
            Relations = batch.Relations.Select(r =>
            {
                Id(r.Id);
                Id(r.DocumentId);
                // A target in another project of the exporting server does not exist here: the next indexing run resolves it again.
                var foreign = r.ResolvedProjectId is not null && r.ResolvedProjectId != from;
                return r with
                {
                    ProjectId = to,
                    ResolvedKey = foreign ? null : r.ResolvedKey,
                    ResolvedProjectId = foreign || r.ResolvedProjectId is null ? null : to,
                    Resolution = foreign ? "pending" : r.Resolution,
                    TargetProjectId = r.TargetProjectId == from ? to : null,
                };
            }).ToList(),
            Embeddings = modelKey is null ? [] : batch.Embeddings.Where(e => e.ModelKey == modelKey).Select(e =>
                e.Vector.Length == e.Dimensions && e.Dimensions == dimensions && e.Vector.All(float.IsFinite)
                    ? e
                    : throw Damaged("A vector of the bundle does not fit the model.")).ToList(),
            Meta = batch.Meta.Select(m => new KeyValuePair<string, string>(MetaKey(m.Key, from, to, sources), m.Value)).ToList(),
        };

        string Source(string value) => Guid.TryParse(value, out var id) && sources.TryGetValue(id, out var mapped)
            ? mapped.ToString()
            : throw Damaged("A document of the bundle belongs to no source folder of the manifest.");
    }

    private static string MetaKey(string key, string from, string to, IReadOnlyDictionary<Guid, Guid> sources)
    {
        if (key == "linker:mentions:" + from) return "linker:mentions:" + to;
        var last = key.LastIndexOf(':');
        if (key.StartsWith("corpus-state:", StringComparison.Ordinal) && Guid.TryParseExact(key[(last + 1)..], "N", out var folder)
            && sources.TryGetValue(folder, out var mapped))
            return key[..(last + 1)] + mapped.ToString("N");
        throw Damaged("The bundle holds metadata that does not belong to its project.");
    }

    internal static bool SafeRelativePath(string path) =>
        path.Length > 0 && !Path.IsPathRooted(path) && path[0] is not ('/' or '\\') && !(path.Length > 1 && path[1] == ':')
        && !path.Split('/', '\\').Contains("..") && !path.Contains('\0');

    private static void Id(long id)
    {
        if (id is <= 0 or > KnowledgeIds.LocalMask) throw Damaged("A row id of the bundle is out of range.");
    }

    private static ProjectBundleException Damaged(string message) => new(ProjectBundleException.Damaged, message);
}
