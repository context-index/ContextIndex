// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>
/// Consolidated view of a database table: definitions (DDL and documentation), merged columns, keys, indexes,
/// triggers, code/SQL that reads or writes it and documentation that describes it — each with provenance.
/// </summary>
public sealed class TableDetailsService(IKnowledgeIndexReader reader, ProjectScopeService projectScope, IUsageRecorder usage)
{
    private static readonly string[] TableKinds = [EntityKinds.Table, EntityKinds.View];

    public Task<TableDetails> GetAsync(AccessScope scope, string tableName, IReadOnlyList<string>? projectFilter, bool includeInferred, CancellationToken cancellationToken) =>
        GetAsync(scope, tableName, projectFilter, new GraphFilter { IncludeInferred = includeInferred }, cancellationToken);

    public async Task<TableDetails> GetAsync(AccessScope scope, string tableName, IReadOnlyList<string>? projectFilter, GraphFilter filter, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, projectFilter, false, cancellationToken);
        // Ambiguous names throw AmbiguousEntityException carrying the candidate keys.
        var evidence = GraphFilters.Evidence(filter);
        var maxCertainty = GraphFilters.MaxCertainty(filter);
        var (key, records) = await new EntityResolution(reader, evidence).ResolveAsync(projects, tableName, TableKinds, cancellationToken);
        if (!TableKinds.Contains(records[0].Kind))
            throw new NotFoundException(ServiceMessages.Format(ServiceMessages.EntityNotATable, tableName, records[0].Kind));

        var columnRecords = await reader.FindEntitiesAsync(new EntityQuery
        {
            ProjectIds = projects, ContainerKey = key, Kinds = [EntityKinds.Column, EntityKinds.PrimaryKey, EntityKinds.ForeignKey, EntityKinds.Index], Evidence = evidence, Limit = 5000,
        }, cancellationToken);
        var columnKeys = columnRecords.Where(c => c.Kind == EntityKinds.Column).Select(c => c.Key).Distinct().ToList();
        var relationKeys = new List<string> { key };
        relationKeys.AddRange(columnKeys);
        var relations = new List<RelationRecord>();
        foreach (var batch in relationKeys.Chunk(400))
        {
            relations.AddRange(RelationVisibility.Redact(await reader.GetRelationsAsync(new RelationQuery
            {
                ProjectIds = projects, Keys = batch, Direction = RelationDirection.Both, MaxCertainty = maxCertainty, Evidence = evidence, Limit = 5000,
            }, cancellationToken), scope));
        }

        var columns = columnRecords.Where(c => c.Kind == EntityKinds.Column)
            .GroupBy(c => c.Key, StringComparer.Ordinal)
            .Select(g => MergeColumn(g.ToList(), relations))
            .OrderBy(c => c.PrimaryKey ? 0 : 1).ThenBy(c => FirstLine(columnRecords, c.Name)).ToList();

        var otherKeys = relations.Select(r => r.FromKey == key || columnKeys.Contains(r.FromKey) ? r.TargetKey : r.FromKey).Distinct().Take(2000).ToList();
        var names = new Dictionary<string, EntityRecord>(StringComparer.Ordinal);
        var namesByProject = new Dictionary<(string Project, string Key), EntityRecord>();
        var nameProjects = projects.Concat(relations.Where(r => r.TargetProjectId is not null && r.ResolvedProjectId is not null)
            .Select(r => r.ResolvedProjectId!)).Distinct(StringComparer.Ordinal).ToList();
        foreach (var batch in otherKeys.Chunk(400))
            foreach (var r in await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = nameProjects, Keys = batch, Limit = 5000 }, cancellationToken))
            {
                if (projects.Contains(r.ProjectId)) names.TryAdd(r.Key, r);
                namesByProject.TryAdd((r.ProjectId, r.Key), r);
            }

        var labels = new GraphFilters.EvidenceIndex();
        labels.AddRange(relations);

        RelationshipItem Item(RelationRecord r, bool outgoing)
        {
            var other = outgoing ? r.TargetKey : r.FromKey;
            var otherProject = r.TargetProjectId is null ? null : outgoing ? r.ResolvedProjectId : r.ProjectId;
            var n = r.TargetProjectId is null ? names.GetValueOrDefault(other)
                : otherProject is null ? null : namesByProject.GetValueOrDefault((otherProject, other));
            return new RelationshipItem
            {
                Kind = r.Kind, Direction = outgoing ? "outgoing" : "incoming", OtherKey = other, OtherProjectId = otherProject, OtherName = n?.Name, OtherKind = n?.Kind ?? EntityKey.KindPrefix(other),
                Certainty = r.Certainty.ToWire(), Resolution = r.Resolution, Evidence = Mapping.Evidence(r), Description = r.Description,
                CrossProject = r.ResolvedProjectId is not null && r.ResolvedProjectId != r.ProjectId,
                UncommittedOnly = labels.Labels(r).UncommittedOnly, LocalOnly = labels.Labels(r).LocalOnly,
            };
        }

        bool IsOwn(string k) => k == key || columnKeys.Contains(k);
        bool TargetsOwn(RelationRecord r) => IsOwn(r.TargetKey) && (r.TargetProjectId is null
            || r.ResolvedProjectId is { } project && (r.TargetKey == key ? records : columnRecords)
                .Any(e => e.ProjectId == project && e.Key == r.TargetKey));
        bool IsOwnSource(RelationRecord r) => IsOwn(r.FromKey) && (r.TargetProjectId is null
            || (r.FromKey == key ? records : columnRecords).Any(e => e.ProjectId == r.ProjectId && e.Key == r.FromKey));
        var outgoingFk = relations.Where(r => r.Kind == RelationKinds.ForeignKey && r.FromKey == key && IsOwnSource(r)).Select(r => Item(r, true)).ToList();
        var incomingFk = relations.Where(r => r.Kind is RelationKinds.ForeignKey or RelationKinds.References && TargetsOwn(r) && (r.TargetProjectId is not null || !IsOwnSource(r))).Select(r => Item(r, false)).ToList();
        var onTable = relations.Where(r => r.Kind == RelationKinds.OnTable && r.TargetKey == key && TargetsOwn(r)).ToList();
        var indexes = onTable.Where(r => EntityKey.KindPrefix(r.FromKey) == "index").Select(r => Item(r, false)).ToList();
        var triggers = onTable.Where(r => EntityKey.KindPrefix(r.FromKey) == "trigger").Select(r => Item(r, false)).ToList();
        var usedBy = relations.Where(r => r.Kind is RelationKinds.Reads or RelationKinds.Writes or RelationKinds.MapsTo or RelationKinds.Uses or RelationKinds.DependsOn or RelationKinds.Calls
                                          && TargetsOwn(r) && (r.TargetProjectId is not null || !IsOwnSource(r)))
            .Select(r => Item(r, false)).DistinctBy(i => (i.OtherKey, i.Kind, i.OtherProjectId)).OrderBy(i => i.OtherKind).ThenBy(i => i.OtherKey).Take(200).ToList();
        var documentation = relations.Where(r => r.Kind is RelationKinds.Describes or RelationKinds.Mentions or RelationKinds.LinksTo or RelationKinds.Depicts
                                                 && TargetsOwn(r))
            .Select(r => Item(r, false)).DistinctBy(i => i.Evidence.DocumentId).Take(100).ToList();

        var notes = new List<string>();
        if (records.Select(r => r.Certainty).Distinct().Count() > 1)
            notes.Add("The table is described by sources of different certainty (e.g. DDL and documentation); columns are merged with provenance.");
        if (maxCertainty < Certainty.Inferred) notes.Add("Inferred (potential) usages are excluded; set includeInferred=true (or minimumCertainty=inferred) to include text mentions and name-based matches.");
        if (maxCertainty == Certainty.Verified) notes.Add("Only verified facts are included (minimumCertainty=verified); documented relationships are excluded.");
        notes.AddRange(GraphFilters.Notes(evidence));
        var uncommitted = new[] { outgoingFk, incomingFk, indexes, triggers, usedBy, documentation }.SelectMany(l => l).Count(i => i.UncommittedOnly);
        if (uncommitted > 0) notes.Add($"{uncommitted} relationship(s) are backed only by uncommitted local changes (uncommittedOnly); set committedOnly=true to exclude them.");
        var conflicts = columns.Where(c => c.Sources.Count > 1 && c.DataType?.Contains(" | ", StringComparison.Ordinal) == true).Select(c => c.Name).ToList();
        if (conflicts.Count > 0) notes.Add($"Conflicting data types between sources for: {string.Join(", ", conflicts)}.");
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "get_table_details", UserId = scope.UserId, ResultCount = columns.Count });
        return new TableDetails
        {
            Table = Mapping.Summarize(records).First(),
            Definitions = records.OrderBy(r => r.Certainty).Select(Mapping.Definition).ToList(),
            Columns = columns,
            ForeignKeys = outgoingFk,
            ReferencedBy = incomingFk,
            Indexes = indexes,
            Triggers = triggers,
            UsedBy = usedBy,
            Documentation = documentation,
            Notes = notes,
        };
    }

    private static int FirstLine(IReadOnlyList<EntityRecord> records, string name) =>
        records.Where(r => r.Kind == EntityKinds.Column && string.Equals(EntityKey.ShortName(r.Key), name.ToLowerInvariant(), StringComparison.Ordinal))
            .Select(r => r.StartLine).DefaultIfEmpty(int.MaxValue).Min();

    private static TableColumnInfo MergeColumn(List<EntityRecord> definitions, IReadOnlyList<RelationRecord> relations)
    {
        var ordered = definitions.OrderBy(d => d.Certainty).ToList();
        var props = ordered.Select(d => Mapping.Properties(d.PropertiesJson) ?? new Dictionary<string, string>()).ToList();
        string? First(string name) => props.Select(p => p.TryGetValue(name, out var v) ? v : null).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var types = props.Select(p => p.TryGetValue("dataType", out var v) ? v : null).Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var key = ordered[0].Key;
        var fk = relations.FirstOrDefault(r => r.Kind == RelationKinds.ForeignKey && r.FromKey == key);
        var nullable = First("nullable");
        var description = ordered.Select(d => d.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)) ?? First("description");
        var name = ordered[0].Name.Contains('.', StringComparison.Ordinal) ? ordered[0].Name[(ordered[0].Name.LastIndexOf('.') + 1)..] : ordered[0].Name;
        return new TableColumnInfo
        {
            Name = name,
            DataType = types.Count == 0 ? null : string.Join(" | ", types),
            Nullable = nullable is null ? null : nullable.Equals("true", StringComparison.OrdinalIgnoreCase),
            PrimaryKey = props.Any(p => p.TryGetValue("primaryKey", out var v) && v.Equals("true", StringComparison.OrdinalIgnoreCase)),
            ForeignKey = fk is not null || props.Any(p => p.TryGetValue("foreignKey", out var v) && !v.Equals("false", StringComparison.OrdinalIgnoreCase)),
            References = fk?.TargetKey,
            Description = description,
            Sources = ordered.Select(d => $"{d.SourceName}/{d.DocumentPath}:{d.StartLine} ({d.Certainty.ToWire()}{(d.Uncommitted ? ", uncommitted" : "")})").Distinct().ToList(),
        };
    }
}
