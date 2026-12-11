// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Storage;

/// <summary>
/// The order of <see cref="EntityQuery.RankByName"/> shared by the knowledge stores: how a name matches (<see cref="MatchTier"/>), then
/// definitions of named things before their members (<see cref="KindTier"/>), then shorter names. Both stores build the same SQL from
/// these lists, so SQLite and PostgreSQL return the same candidates.
/// </summary>
public static class EntityNameRanking
{
    /// <summary>Kinds that define a named thing (types, modules, services, endpoints, tables, ...): ranked before members.</summary>
    public static IReadOnlyList<string> DefinitionKinds { get; } =
    [
        EntityKinds.Application, EntityKinds.Feature, EntityKinds.Service, EntityKinds.Module, EntityKinds.Endpoint, EntityKinds.Class,
        EntityKinds.Interface, EntityKinds.Struct, EntityKinds.Record, EntityKinds.Enum, EntityKinds.Mixin, EntityKinds.Extension,
        EntityKinds.Widget, EntityKinds.Package, EntityKinds.Library, EntityKinds.Database, EntityKinds.Schema, EntityKinds.Table,
        EntityKinds.View, EntityKinds.Procedure, EntityKinds.SqlFunction, EntityKinds.Trigger, EntityKinds.Sequence,
    ];

    /// <summary>Kinds of documentation structure (documents, sections, diagrams): ranked after code and schema entities.</summary>
    public static IReadOnlyList<string> ProseKinds { get; } = [EntityKinds.Document, EntityKinds.Section, EntityKinds.Diagram, EntityKinds.DiagramNode];

    /// <summary>0 for <see cref="DefinitionKinds"/>, 2 for <see cref="ProseKinds"/>, 1 for every other kind (members, columns, ...).</summary>
    public static int KindTier(string? kind) =>
        kind is null ? 1 : DefinitionKinds.Contains(kind, StringComparer.Ordinal) ? 0 : ProseKinds.Contains(kind, StringComparer.Ordinal) ? 2 : 1;

    /// <summary>
    /// 0: the same name (case-insensitive), 1: a name starting with <paramref name="term"/>, 2: a name containing it, 3: neither (a match of the
    /// key only).
    /// </summary>
    public static int MatchTier(string name, string term)
    {
        if (string.Equals(name, term, StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.StartsWith(term, StringComparison.OrdinalIgnoreCase)) return 1;
        return name.Contains(term, StringComparison.OrdinalIgnoreCase) ? 2 : 3;
    }

    /// <summary>SQL expression of <see cref="KindTier"/> over <paramref name="column"/> (the kinds are constants, never user input).</summary>
    public static string KindTierSql(string column) =>
        $"CASE WHEN {column} IN ({Literals(DefinitionKinds)}) THEN 0 WHEN {column} IN ({Literals(ProseKinds)}) THEN 2 ELSE 1 END";

    private static string Literals(IEnumerable<string> values) => string.Join(", ", values.Select(v => "'" + v.Replace("'", "''", StringComparison.Ordinal) + "'"));
}
