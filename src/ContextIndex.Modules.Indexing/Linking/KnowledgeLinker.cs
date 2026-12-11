// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Linking;

/// <summary>
/// Progress of <see cref="KnowledgeLinker.LinkProjectAsync"/> for the run's linking bar: first the mention scan (no total), then the references
/// (relations) of the project, each counted once its resolution is up to date (unchanged ones while they are checked, changed ones once written).
/// </summary>
public interface ILinkProgress
{
    /// <summary>The linker reads the documents for names of known entities.</summary>
    void FindingMentions();

    /// <summary>The linker resolves <paramref name="total"/> references.</summary>
    void Resolving(long total);

    /// <summary><paramref name="count"/> more references are resolved.</summary>
    void Resolved(long count);
}

/// <summary>
/// The outcome of linking a project. <paramref name="Dropped"/> counts the relations whose analyzer named a linked project as the target (plugin API 1.7)
/// and whose key does not exist there: they are not created (see <see cref="KnowledgeResolutions.TargetMissing"/>), and are counted per origin
/// (<c>corpus:&lt;analyzer id&gt;</c> or <c>file</c>) in <paramref name="DroppedByOrigin"/>.
/// </summary>
public sealed record LinkResult(int RelationsResolved, int Unresolved, int Ambiguous, int MentionsCreated, int DocumentsScanned,
    int Dropped = 0, IReadOnlyDictionary<string, int>? DroppedByOrigin = null)
{
    /// <summary>Value equality: the per-origin counts are compared by content, not by reference.</summary>
    public bool Equals(LinkResult? other) =>
        other is not null && RelationsResolved == other.RelationsResolved && Unresolved == other.Unresolved && Ambiguous == other.Ambiguous
        && MentionsCreated == other.MentionsCreated && DocumentsScanned == other.DocumentsScanned && Dropped == other.Dropped
        && SameOrigins(DroppedByOrigin, other.DroppedByOrigin);

    public override int GetHashCode() => HashCode.Combine(RelationsResolved, Unresolved, Ambiguous, MentionsCreated, DocumentsScanned, Dropped);

    private static bool SameOrigins(IReadOnlyDictionary<string, int>? left, IReadOnlyDictionary<string, int>? right)
    {
        left ??= new Dictionary<string, int>();
        right ??= new Dictionary<string, int>();
        return left.Count == right.Count && left.All(o => right.TryGetValue(o.Key, out var count) && count == o.Value);
    }
}

/// <summary>
/// Cross-document and cross-project linking after indexing:
/// (1) resolves relation targets (exact key, unique name, ambiguous, unresolved, external) within the project
///     and its linked projects; (2) infers potential "mentions" from documentation text and "depicts" edges from
///     diagram nodes. Inferred facts are always stored with <see cref="Certainty.Inferred"/>.
/// </summary>
public sealed partial class KnowledgeLinker(IKnowledgeIndexWriter writer, IProjectsDb projectsDb, ILogger<KnowledgeLinker> logger)
{
    public const string MentionsOrigin = "linker:mentions";
    private const int MaxMentionsPerDocument = 200;
    private static readonly string[] MentionDocumentKinds = ["markdown", "text", "html", "svg", "mermaid"];

    private static readonly HashSet<string> MentionKinds = new(StringComparer.Ordinal)
    {
        EntityKinds.Table, EntityKinds.View, EntityKinds.Procedure, EntityKinds.SqlFunction, EntityKinds.Trigger,
        EntityKinds.Feature, EntityKinds.Service, EntityKinds.Module, EntityKinds.Application,
        EntityKinds.Class, EntityKinds.Interface, EntityKinds.Record, EntityKinds.Struct, EntityKinds.Enum, EntityKinds.Widget,
    };

    private static readonly HashSet<string> PhraseKinds = new(StringComparer.Ordinal)
    { EntityKinds.Feature, EntityKinds.Service, EntityKinds.Module, EntityKinds.Application };

    /// <summary>Common words that are never treated as entity mentions on their own (EN/DE).</summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "data", "date", "time", "name", "type", "user", "users", "file", "files", "item", "items", "list", "value", "values",
        "status", "state", "order", "text", "info", "note", "notes", "table", "index", "view", "page", "model", "base",
        "main", "test", "tests", "id", "key", "keys", "code", "config", "settings", "service", "services", "helper",
        "daten", "datum", "zeit", "benutzer", "datei", "wert", "werte", "tabelle", "seite", "hinweis", "this", "that",
        "with", "from", "into", "when", "then", "else", "true", "false", "null", "none", "void", "task", "result", "error",
        "event", "events", "action", "message", "request", "response", "client", "server", "system", "default",
    };

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{N}_]*(?:\.[\p{L}_][\p{L}\p{N}_]*)*")]
    private static partial Regex TokenRegex();

    /// <summary>Raised when the linker's output for the same knowledge changes: every project is linked in full once more.</summary>
    private const string StateVersion = "3";
    private const string StateKeyPrefix = "linker:state:";

    public async Task<LinkResult> LinkProjectAsync(string projectId, IReadOnlyCollection<long> changedDocuments, bool fullMentionScan, CancellationToken cancellationToken,
        ILinkProgress? progress = null)
    {
        var scope = await ScopeAsync(projectId, cancellationToken);
        // Nothing changed since the last complete link (no changed documents, and no write to the knowledge of the project or of a
        // project it links to): the resolutions and mentions are what this run would write again (watch and scheduled runs).
        if (!fullMentionScan && changedDocuments.Count == 0 && await UnchangedAsync(projectId, scope, cancellationToken) is { } unchanged)
        {
            var references = (long)unchanged.RelationsResolved + unchanged.Unresolved + unchanged.Ambiguous;
            progress?.Resolving(references);
            progress?.Resolved(references);
            return unchanged;
        }

        var resolver = await CreateResolverAsync(projectId, scope, cancellationToken);
        // Mentions first: the relations they write are resolved by the same run (otherwise every new mention stayed "pending" until
        // the next run, which then had to update all of them).
        progress?.FindingMentions();
        var (mentions, scanned) = await InferMentionsAsync(projectId, resolver, changedDocuments, fullMentionScan, cancellationToken);
        var (resolved, unresolved, ambiguous, dropped) = await ResolveProjectAsync(projectId, resolver, scope, cancellationToken, progress);

        // Projects that link to this one may now be able to resolve their targets.
        var dependents = await projectsDb.ProjectLinks.AsNoTracking().Where(l => l.LinkedProjectId == projectId)
            .Select(l => l.ProjectId).Distinct().ToListAsync(cancellationToken);
        foreach (var dependent in dependents)
        {
            var dependentScope = await ScopeAsync(dependent, cancellationToken);
            var dependentResolver = await CreateResolverAsync(dependent, dependentScope, cancellationToken);
            // A relation whose target key disappeared from this project (or appeared in it) is dropped (or revived) here, in the dependent project.
            await ResolveProjectAsync(dependent, dependentResolver, dependentScope, cancellationToken);
        }
        // Read after the last write of this run: a later write to any of these databases makes the next run link again.
        if (await FingerprintAsync(scope, cancellationToken) is { } fingerprint)
        {
            await writer.SetMetaAsync(projectId, StateKeyPrefix + projectId, string.Join('|', fingerprint, resolved.ToString(CultureInfo.InvariantCulture),
                unresolved.ToString(CultureInfo.InvariantCulture), ambiguous.ToString(CultureInfo.InvariantCulture),
                dropped.Total.ToString(CultureInfo.InvariantCulture), EncodeOrigins(dropped.ByOrigin)), cancellationToken);
        }
        return new LinkResult(resolved, unresolved, ambiguous, mentions, scanned, dropped.Total, dropped.ByOrigin);
    }

    /// <summary>The project and the projects it links to (whose entities its relations resolve to).</summary>
    private async Task<List<string>> ScopeAsync(string projectId, CancellationToken cancellationToken)
    {
        var linked = await projectsDb.ProjectLinks.AsNoTracking().Where(l => l.ProjectId == projectId)
            .Select(l => l.LinkedProjectId).ToListAsync(cancellationToken);
        var scope = new List<string> { projectId };
        scope.AddRange(linked.Where(l => l != projectId).Distinct());
        return scope;
    }

    /// <summary>
    /// The state the links of a project depend on: the linker version, the linked projects and the change counter of each project's
    /// database (every write of knowledge raises it, the linker's own included). Null when a counter is unknown (never skipped).
    /// </summary>
    private async Task<string?> FingerprintAsync(List<string> scope, CancellationToken cancellationToken)
    {
        var parts = new List<string> { StateVersion };
        foreach (var project in scope.Take(1).Concat(scope.Skip(1).Order(StringComparer.Ordinal)))
        {
            string? version;
            try
            {
                version = await writer.GetProjectKnowledgeVersionAsync(project, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A linked project without a database (deleted, not yet provisioned): no shortcut.
                logger.LogDebug(ex, "No knowledge version for {Project}", project);
                return null;
            }
            if (version is null) return null;
            parts.Add(project + "=" + version);
        }
        return string.Join(';', parts);
    }

    /// <summary>The result of the last complete link when nothing it depends on changed since, otherwise null.</summary>
    private async Task<LinkResult?> UnchangedAsync(string projectId, List<string> scope, CancellationToken cancellationToken)
    {
        var stored = await writer.GetMetaAsync(projectId, StateKeyPrefix + projectId, cancellationToken);
        var parts = stored?.Split('|');
        if (parts is not { Length: 6 }
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var resolved)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var unresolved)
            || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var ambiguous)
            || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var droppedTotal)) return null;
        if (!string.Equals(parts[0], await FingerprintAsync(scope, cancellationToken), StringComparison.Ordinal)) return null;
        logger.LogDebug("Links of {Project} are up to date: nothing changed since the last link", projectId);
        return new LinkResult(resolved, unresolved, ambiguous, 0, 0, droppedTotal, DecodeOrigins(parts[5]));
    }

    private async Task<EntityResolver> CreateResolverAsync(string projectId, List<string> scope, CancellationToken cancellationToken)
    {
        var catalog = await writer.GetEntityCatalogAsync(scope, cancellationToken);
        return new EntityResolver(catalog, projectId);
    }

    private async Task<(int Resolved, int Unresolved, int Ambiguous, (int Total, IReadOnlyDictionary<string, int> ByOrigin) Dropped)> ResolveProjectAsync(string projectId, EntityResolver resolver, List<string> scope,
        CancellationToken cancellationToken,
        ILinkProgress? progress = null)
    {
        var targets = await writer.GetRelationTargetsAsync(projectId, cancellationToken);
        progress?.Resolving(targets.Count);
        // Unchanged references count as resolved while they are checked, changed ones once their resolution is written.
        var upToDate = 0L;
        var updates = new List<RelationResolution>();
        int resolved = 0, unresolved = 0, ambiguous = 0, dropped = 0;
        var droppedByOrigin = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var newlyDroppedByOrigin = new SortedDictionary<string, int>(StringComparer.Ordinal);
        // Untargeted and explicitly targeted references to the same key can resolve to different projects.
        var linkedProjects = scope.Skip(1).ToHashSet(StringComparer.Ordinal);
        var resolutions = new Dictionary<(string Key, string? Project), (string? Key, string? Project, string Resolution)>();
        foreach (var target in targets)
        {
            var identity = (target.ToKey, target.TargetProjectId);
            if (!resolutions.TryGetValue(identity, out var result))
            {
                result = target.TargetProjectId switch
                {
                    null => resolver.Resolve(target.ToKey),
                    var requested when linkedProjects.Contains(requested) => resolver.Resolve(target.ToKey, requested),
                    _ => (null, null, Resolutions.Unresolved),
                };
                // Plugin API 1.8: an explicit target that does not resolve (the key is missing in the linked project, or the project is not
                // linked any more) is not an unresolved reference but a dropped relation: no relation exists, nothing is shown or counted as
                // unresolved. The row stays inactive so the next link run revives it when the key appears.
                if (target.TargetProjectId is not null && result.Resolution == Resolutions.Unresolved) result = (null, null, Resolutions.TargetMissing);
                resolutions.Add(identity, result);
            }
            var (key, project, resolution) = result;
            switch (resolution)
            {
                case Resolutions.Exact or Resolutions.Name: resolved++; break;
                case Resolutions.Ambiguous: ambiguous++; break;
                case Resolutions.Unresolved: unresolved++; break;
                case Resolutions.TargetMissing:
                    dropped++;
                    droppedByOrigin[target.Origin] = droppedByOrigin.GetValueOrDefault(target.Origin) + 1;
                    if (target.Resolution != Resolutions.TargetMissing)
                        newlyDroppedByOrigin[target.Origin] = newlyDroppedByOrigin.GetValueOrDefault(target.Origin) + 1;
                    break;
            }
            if (!string.Equals(target.ResolvedKey, key, StringComparison.Ordinal)
                || !string.Equals(target.ResolvedProjectId, project, StringComparison.Ordinal)
                || !string.Equals(target.Resolution, resolution, StringComparison.Ordinal))
            {
                updates.Add(new RelationResolution(target.Id, key, project, resolution));
            }
            else if (++upToDate % 1024 == 0) progress?.Resolved(1024);
        }
        progress?.Resolved(upToDate % 1024);
        foreach (var batch in updates.Chunk(1000))
        {
            await writer.UpdateResolutionsAsync(batch, cancellationToken);
            progress?.Resolved(batch.Length);
        }
        logger.LogDebug("Resolved relations of {Project}: {Resolved} resolved, {Unresolved} unresolved, {Ambiguous} ambiguous, {Dropped} dropped ({Updates} updated)",
            projectId, resolved, unresolved, ambiguous, dropped, updates.Count);
        foreach (var (origin, count) in newlyDroppedByOrigin)
            logger.LogWarning("Dropped {Count} relation(s) of {Plugin} in {Project}: the target key does not exist in the linked project",
                count, PluginOf(origin) ?? "the file analyzers", projectId);
        return (resolved, unresolved, ambiguous, (dropped, droppedByOrigin));
    }

    /// <summary>The analyzer (plugin) id of a fact origin (<c>corpus:&lt;id&gt;</c>), or null for the file analyzers.</summary>
    public static string? PluginOf(string origin) => origin.StartsWith("corpus:", StringComparison.Ordinal) ? origin["corpus:".Length..] : null;

    private static string EncodeOrigins(IReadOnlyDictionary<string, int> origins) =>
        string.Join(',', origins.Select(o => Uri.EscapeDataString(o.Key) + "=" + o.Value.ToString(CultureInfo.InvariantCulture)));

    private static IReadOnlyDictionary<string, int> DecodeOrigins(string text)
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.LastIndexOf('=');
            if (separator > 0 && int.TryParse(part[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
                result[Uri.UnescapeDataString(part[..separator])] = count;
        }
        return result;
    }

    private async Task<(int Mentions, int Scanned)> InferMentionsAsync(string projectId, EntityResolver resolver,
        IReadOnlyCollection<long> changedDocuments, bool fullScan, CancellationToken cancellationToken)
    {
        var dictionary = BuildMentionDictionary(resolver.Catalog);
        var namesHash = HashNames(dictionary);
        var metaKey = "linker:mentions:" + projectId;
        var previous = await writer.GetMetaAsync(projectId, metaKey, cancellationToken);
        var full = fullScan || !string.Equals(previous, namesHash, StringComparison.Ordinal);
        if (!full && changedDocuments.Count == 0) return (0, 0);

        var documents = await writer.ListDocumentKeysAsync(projectId, cancellationToken);
        var documentKeys = documents.ToDictionary(d => d.DocumentId, d => d.DocumentKey);
        var definedIn = resolver.Catalog.GroupBy(c => c.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(c => c.DocumentId).ToHashSet(), StringComparer.Ordinal);

        var mentionsByDocument = new Dictionary<long, Dictionary<string, ExtractedRelation>>();
        var scope = full ? null : changedDocuments;
        var phraseStarts = PhraseStarts(dictionary);
        await foreach (var (documentId, startLine, text) in writer.StreamChunkTextsAsync(projectId, scope, MentionDocumentKinds, cancellationToken))
        {
            if (!documentKeys.TryGetValue(documentId, out var documentKey)) continue;
            if (!mentionsByDocument.TryGetValue(documentId, out var found)) mentionsByDocument[documentId] = found = new(StringComparer.Ordinal);
            if (found.Count >= MaxMentionsPerDocument) continue;
            foreach (var (targetKey, line) in FindMentions(text, startLine, dictionary, phraseStarts))
            {
                if (found.Count >= MaxMentionsPerDocument) break;
                if (found.ContainsKey(targetKey)) continue;
                if (definedIn.TryGetValue(targetKey, out var docs) && docs.Contains(documentId)) continue;
                found[targetKey] = new ExtractedRelation
                {
                    FromKey = documentKey, ToKey = targetKey, Kind = RelationKinds.Mentions, Certainty = Certainty.Inferred, Line = line,
                    Properties = new Dictionary<string, string> { ["inference"] = "name-match" },
                };
            }
        }

        // Diagram nodes whose label names a known entity depict it (potential relationship).
        var depicts = new Dictionary<long, List<ExtractedRelation>>();
        foreach (var node in resolver.Catalog.Where(c => c.Kind == EntityKinds.DiagramNode && c.ProjectId == projectId))
        {
            if (scope is not null && !scope.Contains(node.DocumentId)) continue;
            if (!dictionary.TryGetValue(node.Name, out var targets) && !dictionary.TryGetValue(node.Name.ToLowerInvariant(), out targets)) continue;
            if (!depicts.TryGetValue(node.DocumentId, out var list)) depicts[node.DocumentId] = list = [];
            foreach (var target in targets.Take(3))
            {
                list.Add(new ExtractedRelation
                {
                    FromKey = node.Key, ToKey = target, Kind = RelationKinds.Depicts, Certainty = Certainty.Inferred, Line = 1,
                    Properties = new Dictionary<string, string> { ["inference"] = "label-match" },
                });
            }
        }

        var touched = new HashSet<long>(mentionsByDocument.Keys.Concat(depicts.Keys));
        if (scope is not null) touched.UnionWith(scope.Where(documentKeys.ContainsKey));
        else touched.UnionWith(documentKeys.Keys);
        var replacements = touched.Select(id =>
        {
            var relations = new List<ExtractedRelation>();
            if (mentionsByDocument.TryGetValue(id, out var m)) relations.AddRange(m.Values);
            if (depicts.TryGetValue(id, out var d)) relations.AddRange(d);
            // A full scan finds the same mentions in almost every document: those keep their stored (already resolved) rows.
            return new AnalysisReplacement(id, MentionsOrigin, [], relations) { SkipIfUnchanged = true };
        }).ToList();
        foreach (var batch in replacements.Chunk(200))
            await writer.ReplaceAnalysisAsync(batch, cancellationToken);
        await writer.SetMetaAsync(projectId, metaKey, namesHash, cancellationToken);
        return (replacements.Sum(r => r.Relations.Count), touched.Count);
    }

    /// <summary>Surface form → entity keys. Identifiers are matched case-sensitively, phrases case-insensitively (lowercase).</summary>
    internal static Dictionary<string, List<string>> BuildMentionDictionary(IEnumerable<EntityCatalogItem> catalog)
    {
        var dictionary = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string form, string key)
        {
            if (!dictionary.TryGetValue(form, out var list)) dictionary[form] = list = [];
            if (!list.Contains(key, StringComparer.Ordinal)) list.Add(key);
        }
        foreach (var item in catalog)
        {
            if (!MentionKinds.Contains(item.Kind)) continue;
            var name = item.Name.Trim();
            if (name.Length < 4 || StopWords.Contains(name)) continue;
            if (PhraseKinds.Contains(item.Kind) && name.Contains(' ', StringComparison.Ordinal))
            {
                var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length is >= 2 and <= 5) Add(string.Join(' ', words).ToLowerInvariant(), item.Key);
                continue;
            }
            if (name.Contains(' ', StringComparison.Ordinal)) continue;
            if (IsIdentifierLike(name)) Add(name, item.Key);
            // Qualified SQL names ("sales.Orders") are high-precision and matched case-insensitively.
            if (item.Kind is EntityKinds.Table or EntityKinds.View or EntityKinds.Procedure && item.Key.IndexOf('.', StringComparison.Ordinal) > 0)
            {
                var qualified = item.Key[(item.Key.IndexOf(':', StringComparison.Ordinal) + 1)..];
                Add(qualified, item.Key);
            }
        }
        // Drop very ambiguous forms.
        foreach (var form in dictionary.Where(kv => kv.Value.Count > 3).Select(kv => kv.Key).ToList()) dictionary.Remove(form);
        return dictionary;
    }

    /// <summary>The first words of the multi-word forms of a mention dictionary: only phrases starting with one of them can match.</summary>
    internal static HashSet<string> PhraseStarts(IReadOnlyDictionary<string, List<string>> dictionary)
    {
        var starts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var form in dictionary.Keys)
        {
            var space = form.IndexOf(' ', StringComparison.Ordinal);
            if (space > 0) starts.Add(form[..space]);
        }
        return starts;
    }

    /// <param name="phraseStarts">
    /// <see cref="PhraseStarts"/> of <paramref name="dictionary"/> (computed once per scan): phrases are only built at words that start
    /// one, which yields the same mentions without joining up to four phrases at every word. Null: every word is tried.
    /// </param>
    internal static IEnumerable<(string Key, int Line)> FindMentions(string text, int startLine, IReadOnlyDictionary<string, List<string>> dictionary,
        IReadOnlySet<string>? phraseStarts = null)
    {
        var line = startLine;
        var lastIndex = 0;
        var words = new List<(string Word, int Line)>();
        var phrases = phraseStarts is not { Count: 0 };
        foreach (Match match in TokenRegex().Matches(text))
        {
            for (var i = lastIndex; i < match.Index; i++) if (text[i] == '\n') line++;
            lastIndex = match.Index;
            var token = match.Value;
            var lower = token.ToLowerInvariant();
            if (dictionary.TryGetValue(token, out var keys) || dictionary.TryGetValue(lower, out keys) && token.Contains('.', StringComparison.Ordinal))
            {
                foreach (var key in keys) yield return (key, line);
            }
            if (phrases) words.Add((lower, line));
        }
        // Multi-word phrases (feature/service/module/application names).
        for (var i = 0; i < words.Count; i++)
        {
            if (phraseStarts is not null && !phraseStarts.Contains(words[i].Word)) continue;
            for (var n = 2; n <= 5 && i + n <= words.Count; n++)
            {
                var phrase = string.Join(' ', words.Skip(i).Take(n).Select(w => w.Word));
                if (dictionary.TryGetValue(phrase, out var keys))
                {
                    foreach (var key in keys) yield return (key, words[i].Line);
                }
            }
        }
    }

    private static bool IsIdentifierLike(string name)
    {
        if (name.Contains('_', StringComparison.Ordinal) || name.Contains('.', StringComparison.Ordinal) || name.Any(char.IsDigit)) return true;
        // An uppercase letter after the first position (PascalCase / camelCase) or an all-caps acronym of 4+ letters.
        for (var i = 1; i < name.Length; i++) if (char.IsUpper(name[i])) return true;
        return name.Length >= 6 && char.IsUpper(name[0]);
    }

    private static string HashNames(Dictionary<string, List<string>> dictionary)
    {
        var sb = new StringBuilder();
        foreach (var kv in dictionary.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            sb.Append(kv.Key).Append('=').AppendJoin(',', kv.Value.OrderBy(v => v, StringComparer.Ordinal)).Append('\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}
