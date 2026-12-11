// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Entity lookup by name. On large projects (900 000 entities) a name filter used to read every entity row of the project (the project
/// index, then each row for <c>name_lower LIKE '%…%' OR key LIKE '%…%'</c>) and to sort all matches before the limit: 17 seconds with a
/// cold cache, 2.5 seconds warm. Names are now matched in the name index alone (an index-only scan: <c>instr</c> over the lower-case names),
/// keys only when asked for, and a ranked lookup (<see cref="EntityQuery.RankByName"/>) orders the candidates from the index
/// (<c>ix_kn_entities_name_rank</c>, knowledge schema version 4: name, project, kind and certainty) before it reads the rows of the
/// page it returns.
/// </summary>
public sealed partial class SqliteKnowledgeStore
{
    /// <summary>Covering index of ranked name lookups (knowledge schema version 4).</summary>
    internal const string NameRankIndex = "ix_kn_entities_name_rank";
    /// <summary>The version-1 name index: (name_lower, project_id), used while a database has not been upgraded to version 4.</summary>
    private const string NameIndex = "ix_kn_entities_name";
    private volatile bool hasNameRankIndex;

    public async Task<IReadOnlyList<EntityRecord>> FindEntitiesAsync(EntityQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0) return [];
        return await ReadInterruptiblyAsync<IReadOnlyList<EntityRecord>>(async connection =>
        {
            var nameIndex = await HasNameRankIndexAsync(connection, cancellationToken) ? NameRankIndex : NameIndex;
            var ranked = query.RankByName && NameTerm(query) is not null && query.Keys is not { Count: > 0 } && query.DocumentId is null
                         && query.ContainerKey is null && query.Evidence is not { IsEmpty: false };
            return ranked
                ? await FindRankedAsync(connection, query, nameIndex, cancellationToken)
                : await FindFilteredAsync(connection, query, nameIndex, cancellationToken);
        }, cancellationToken);
    }

    private static string? NameTerm(EntityQuery query) =>
        !string.IsNullOrEmpty(query.ExactName) ? query.ExactName.ToLowerInvariant()
        : !string.IsNullOrEmpty(query.NameContains) ? query.NameContains.ToLowerInvariant() : null;

    /// <summary>Whether the database has the version-4 name index (remembered once found; older databases are checked again).</summary>
    private async Task<bool> HasNameRankIndexAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        if (hasNameRankIndex) return true;
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'index' AND name = $name";
        command.Parameters.AddWithValue("$name", NameRankIndex);
        return hasNameRankIndex = await command.ExecuteScalarAsync(cancellationToken) is not null;
    }

    /// <summary>
    /// Ids of the entities whose name (or, with <see cref="EntityQuery.NameContainsMatchesKeys"/>, key) matches, read from the name index
    /// and the key index only. Returns null without a name filter.
    /// </summary>
    private static string? CandidateIds(SqliteCommand command, EntityQuery query, string nameIndex, bool withKinds)
    {
        var projects = AddList(command, "$cp", query.ProjectIds.Cast<object>());
        // The kind is part of the version-4 index; with the version-1 index it is checked on the rows.
        var kinds = withKinds && query.Kinds is { Count: > 0 } ? " AND kind IN (" + AddList(command, "$ck", query.Kinds.Cast<object>()) + ")" : "";
        if (!string.IsNullOrEmpty(query.ExactName))
        {
            command.Parameters.AddWithValue("$exact", query.ExactName.ToLowerInvariant());
            return $"SELECT id FROM kn_entities INDEXED BY {nameIndex} WHERE name_lower = $exact AND project_id IN ({projects}){kinds}";
        }
        if (string.IsNullOrEmpty(query.NameContains)) return null;
        command.Parameters.AddWithValue("$contains", query.NameContains.ToLowerInvariant());
        var sql = $"SELECT id FROM kn_entities INDEXED BY {nameIndex} WHERE instr(name_lower, $contains) > 0 AND project_id IN ({projects}){kinds}";
        if (!query.NameContainsMatchesKeys) return sql;
        command.Parameters.AddWithValue("$containsLike", "%" + EscapeLike(query.NameContains.ToLowerInvariant()) + "%");
        return sql + $" UNION SELECT id FROM kn_entities INDEXED BY ix_kn_entities_key WHERE key LIKE $containsLike ESCAPE '\\' AND project_id IN ({projects})";
    }

    /// <summary>Every filter of <paramref name="query"/>, ordered by certainty and key (relationships, explorer, resolution, plain lookups).</summary>
    private static async Task<IReadOnlyList<EntityRecord>> FindFilteredAsync(SqliteConnection connection, EntityQuery query, string nameIndex,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        var candidates = CandidateIds(command, query, nameIndex, withKinds: nameIndex == NameRankIndex);
        // The candidates drive the join (CROSS JOIN keeps that order): otherwise SQLite walks every entity of the project.
        var sql = new StringBuilder(candidates is null
            ? $"SELECT {EntityColumns} FROM kn_entities e JOIN kn_documents d ON d.id = e.document_id WHERE e.project_id IN ("
            : $"SELECT {EntityColumns} FROM ({candidates}) m CROSS JOIN kn_entities e ON e.id = m.id JOIN kn_documents d ON d.id = e.document_id WHERE e.project_id IN (");
        sql.Append(AddList(command, "$p", query.ProjectIds.Cast<object>())).Append(')');
        if (query.Keys is { Count: > 0 }) sql.Append(" AND e.key IN (").Append(AddList(command, "$k", query.Keys.Cast<object>())).Append(')');
        if (query.Kinds is { Count: > 0 }) sql.Append(" AND e.kind IN (").Append(AddList(command, "$t", query.Kinds.Cast<object>())).Append(')');
        if (query.DocumentId is { } documentId) { sql.Append(" AND e.document_id = $doc"); command.Parameters.AddWithValue("$doc", documentId); }
        if (query.ContainerKey is { } container) { sql.Append(" AND e.container_key = $container"); command.Parameters.AddWithValue("$container", container); }
        AppendEvidence(sql, command, query.Evidence);
        sql.Append(" ORDER BY e.certainty, e.key, e.id LIMIT $limit OFFSET $offset");
        command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 20000));
        command.Parameters.AddWithValue("$offset", Math.Max(0, query.Offset));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.EntityRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    /// <summary>
    /// <see cref="EntityQuery.RankByName"/>: the page of ids in rank order from the name index (index-only with version 4), then the rows
    /// of that page with their documents. Sorting every match with its document (thousands of rows for a short name) is avoided.
    /// </summary>
    private static async Task<IReadOnlyList<EntityRecord>> FindRankedAsync(SqliteConnection connection, EntityQuery query, string nameIndex,
        CancellationToken cancellationToken)
    {
        var term = NameTerm(query)!;
        var ids = new List<long>();
        await using (var command = connection.CreateCommand())
        {
            var projects = AddList(command, "$p", query.ProjectIds.Cast<object>());
            var kinds = query.Kinds is { Count: > 0 } ? " AND kind IN (" + AddList(command, "$t", query.Kinds.Cast<object>()) + ")" : "";
            command.Parameters.AddWithValue("$term", term);
            var kindTier = EntityNameRanking.KindTierSql("kind");
            var sql = new StringBuilder();
            if (!string.IsNullOrEmpty(query.ExactName))
            {
                sql.Append(
                    $"SELECT id, 0 AS tier, {kindTier} AS kt, length(name_lower) AS len, certainty FROM kn_entities INDEXED BY {nameIndex} " +
                    $"WHERE name_lower = $term AND project_id IN ({projects}){kinds}");
            }
            else
            {
                sql.Append(
                    $"SELECT id, CASE WHEN name_lower = $term THEN 0 WHEN substr(name_lower, 1, length($term)) = $term THEN 1 ELSE 2 END AS tier, " +
                    $"{kindTier} AS kt, length(name_lower) AS len, certainty FROM kn_entities INDEXED BY {nameIndex} " +
                    $"WHERE instr(name_lower, $term) > 0 AND project_id IN ({projects}){kinds}");
                if (query.NameContainsMatchesKeys)
                {
                    // Rows whose key matches but whose name does not (members of a matching container, qualified names) come last.
                    command.Parameters.AddWithValue("$termLike", "%" + EscapeLike(term) + "%");
                    sql.Append(
                        $" UNION ALL SELECT e.id, 3, {EntityNameRanking.KindTierSql("e.kind")}, length(e.name_lower), e.certainty " +
                        $"FROM (SELECT id FROM kn_entities INDEXED BY ix_kn_entities_key WHERE key LIKE $termLike ESCAPE '\\' AND project_id IN ({projects})) k " +
                        $"CROSS JOIN kn_entities e ON e.id = k.id WHERE instr(e.name_lower, $term) = 0{kinds}");
                }
            }
            command.CommandText = $"SELECT id FROM ({sql}) ORDER BY tier, kt, len, certainty, id LIMIT $limit OFFSET $offset";
            command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 20000));
            command.Parameters.AddWithValue("$offset", Math.Max(0, query.Offset));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) ids.Add(reader.GetInt64(0));
        }
        if (ids.Count == 0) return [];
        await using var rows = connection.CreateCommand();
        rows.CommandText = $"SELECT {EntityColumns} FROM kn_entities e JOIN kn_documents d ON d.id = e.document_id WHERE e.id IN ({AddList(rows, "$id", ids.Cast<object>())})";
        var position = new Dictionary<long, int>(ids.Count);
        for (var i = 0; i < ids.Count; i++) position[ids[i]] = i;
        return (await ReadAsync<KnowledgeRows.EntityRow>(rows, cancellationToken)).Select(r => r.ToRecord()).OrderBy(r => position[r.Id]).ToList();
    }

}
