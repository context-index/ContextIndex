// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Sql;

/// <summary>Column facts collected while parsing; finalized when the analysis is built.</summary>
internal sealed class SqlColumnFact
{
    public required string Name { get; init; }
    public required int Line { get; init; }
    public string? DataType { get; set; }
    /// <summary>Explicit NULL/NOT NULL; null when the script does not say.</summary>
    public bool? Nullable { get; set; }
    public bool Identity { get; set; }
    public string? Default { get; set; }
    public bool Unique { get; set; }
    public string? Computed { get; set; }
    public string? Description { get; set; }
}

/// <summary>
/// Collects SQL facts from one parser (ScriptDom or the generic parser) and turns them into entities and relations.
/// All line numbers passed in are local to the parsed text; the builder applies the fragment line offset.
/// </summary>
internal sealed class SqlFactBuilder(Certainty structural, int lineOffset)
{
    private sealed record TableFact(string Key, SqlObjectName Name, int StartLine, int EndLine, bool Temporary);

    private sealed record PrimaryKeyFact(SqlObjectName Table, string? ConstraintName, IReadOnlyList<string> Columns, int Line, bool? Clustered);

    private sealed record ForeignKeyFact(SqlObjectName Table, string? ConstraintName, IReadOnlyList<string> Columns,
        SqlObjectName ReferencedTable, IReadOnlyList<string> ReferencedColumns, string? OnDelete, string? OnUpdate, int Line);

    private sealed record ReferenceFact(string FromKey, string RelationKind, string TargetKind, SqlObjectName Target, int Line,
        Certainty Certainty, string? Operation);

    private readonly List<TableFact> tables = [];
    private readonly Dictionary<string, TableFact> tablesByKey = new(StringComparer.Ordinal);
    private readonly List<(SqlObjectName Table, SqlColumnFact Column)> columns = [];
    private readonly Dictionary<string, SqlColumnFact> columnsByKey = new(StringComparer.Ordinal);
    private readonly List<PrimaryKeyFact> primaryKeys = [];
    private readonly List<ForeignKeyFact> foreignKeys = [];
    private readonly List<ExtractedEntity> entities = [];
    private readonly List<ExtractedRelation> relations = [];
    private readonly List<ReferenceFact> references = [];
    private readonly Dictionary<string, string> viewKeysByName = new(StringComparer.Ordinal);

    public Certainty Structural { get; } = structural;

    public int LineOffset { get; } = lineOffset;

    public static string TableKey(SqlObjectName name) => EntityKey.Table(name.KeyText);

    public static string ColumnKey(SqlObjectName table, string column) => EntityKey.Column(table.KeyText, SqlObjectName.QuotePart(column));

    public string AddTable(SqlObjectName name, int startLine, int endLine, bool temporary = false)
    {
        var key = TableKey(name);
        if (!tablesByKey.ContainsKey(key))
        {
            var fact = new TableFact(key, name, startLine, Math.Max(startLine, endLine), temporary);
            tables.Add(fact);
            tablesByKey[key] = fact;
        }
        return key;
    }

    public void AddColumn(SqlObjectName table, SqlColumnFact column)
    {
        var key = ColumnKey(table, column.Name);
        if (columnsByKey.ContainsKey(key)) return;
        columnsByKey[key] = column;
        columns.Add((table, column));
    }

    public SqlColumnFact? FindColumn(SqlObjectName table, string column) =>
        columnsByKey.GetValueOrDefault(ColumnKey(table, column));

    public void AddPrimaryKey(SqlObjectName table, string? constraintName, IReadOnlyList<string> keyColumns, int line, bool? clustered = null)
    {
        if (keyColumns.Count == 0) return;
        primaryKeys.Add(new PrimaryKeyFact(table, Clean(constraintName), keyColumns, line, clustered));
    }

    public void AddForeignKey(SqlObjectName table, string? constraintName, IReadOnlyList<string> keyColumns, SqlObjectName referencedTable,
        IReadOnlyList<string> referencedColumns, string? onDelete, string? onUpdate, int line)
    {
        if (keyColumns.Count == 0) return;
        foreignKeys.Add(new ForeignKeyFact(table, Clean(constraintName), keyColumns, referencedTable, referencedColumns,
            onDelete is null ? null : SqlText.NormalizeAction(onDelete), onUpdate is null ? null : SqlText.NormalizeAction(onUpdate), line));
    }

    /// <summary>Marks a single-column UNIQUE constraint on the column.</summary>
    public void AddUnique(SqlObjectName table, IReadOnlyList<string> keyColumns)
    {
        if (keyColumns.Count != 1) return;
        var column = FindColumn(table, keyColumns[0]);
        if (column is not null) column.Unique = true;
    }

    public string AddIndex(SqlObjectName table, string name, IReadOnlyList<string> indexColumns, bool unique, bool? clustered,
        int startLine, int endLine, IReadOnlyList<string>? include = null, string? method = null, string? filter = null)
    {
        var tableKey = TableKey(table);
        var key = EntityKey.Index(table.KeyText, SqlObjectName.QuotePart(name));
        entities.Add(new ExtractedEntity
        {
            Key = key,
            Kind = EntityKinds.Index,
            Name = name,
            QualifiedName = table.Display + "." + name,
            StartLine = startLine + LineOffset,
            EndLine = Math.Max(startLine, endLine) + LineOffset,
            Certainty = Structural,
            ContainerKey = tableKey,
            Signature = (unique ? "UNIQUE " : "") + "INDEX " + name + " ON " + table.Display + " (" + SqlText.ColumnList(indexColumns) + ")",
            Properties = AnalysisFactory.Props(
                ("table", table.Display),
                ("unique", unique ? "true" : "false"),
                ("clustered", clustered is null ? null : clustered.Value ? "true" : "false"),
                ("columns", SqlText.ColumnList(indexColumns)),
                ("include", include is { Count: > 0 } ? SqlText.ColumnList(include) : null),
                ("method", method),
                ("filter", filter)),
        });
        relations.Add(new ExtractedRelation
        {
            FromKey = key,
            ToKey = tableKey,
            Kind = RelationKinds.OnTable,
            Certainty = Structural,
            Line = startLine + LineOffset,
        });
        return key;
    }

    public string AddTrigger(SqlObjectName name, SqlObjectName? table, IReadOnlyList<string> events, string? timing,
        int startLine, int endLine, string? level = null)
    {
        var key = EntityKey.Trigger(name.KeyText);
        var eventList = events.Count == 0 ? null : string.Join(',', events.Select(e => e.ToLowerInvariant()));
        entities.Add(new ExtractedEntity
        {
            Key = key,
            Kind = EntityKinds.Trigger,
            Name = name.BaseName,
            QualifiedName = name.Display,
            StartLine = startLine + LineOffset,
            EndLine = Math.Max(startLine, endLine) + LineOffset,
            Certainty = Structural,
            Signature = table is null ? null : string.Join(' ', new[] { timing?.ToUpperInvariant(), eventList?.ToUpperInvariant().Replace(",", " OR ", StringComparison.Ordinal), "ON", table.Display }.Where(s => !string.IsNullOrEmpty(s))),
            Properties = AnalysisFactory.Props(
                ("schema", name.Schema),
                ("table", table?.Display),
                ("events", eventList),
                ("timing", timing?.ToLowerInvariant()),
                ("level", level?.ToLowerInvariant())),
        });
        if (table is not null)
        {
            relations.Add(new ExtractedRelation
            {
                FromKey = key,
                ToKey = TableKey(table),
                Kind = RelationKinds.OnTable,
                Certainty = Structural,
                Line = startLine + LineOffset,
                Properties = AnalysisFactory.Props(("events", eventList), ("timing", timing?.ToLowerInvariant())),
            });
        }
        return key;
    }

    /// <summary>Adds a procedure, SQL function or view and returns its key.</summary>
    public string AddRoutine(string kind, SqlObjectName name, int startLine, int endLine, string? signature = null,
        params (string Key, string? Value)[] properties)
    {
        var key = kind switch
        {
            EntityKinds.Procedure => EntityKey.Procedure(name.KeyText),
            EntityKinds.SqlFunction => EntityKey.SqlFunction(name.KeyText),
            EntityKinds.View => EntityKey.View(name.KeyText),
            _ => kind + ":" + name.Normalized,
        };
        if (kind == EntityKinds.View) viewKeysByName[name.Normalized] = key;
        var props = new List<(string, string?)> { ("schema", name.Schema) };
        props.AddRange(properties);
        entities.Add(new ExtractedEntity
        {
            Key = key,
            Kind = kind,
            Name = name.BaseName,
            QualifiedName = name.Display,
            StartLine = startLine + LineOffset,
            EndLine = Math.Max(startLine, endLine) + LineOffset,
            Certainty = Structural,
            Signature = signature,
            Properties = AnalysisFactory.Props([.. props]),
        });
        return key;
    }

    public void AddSequence(SqlObjectName name, int startLine, int endLine)
    {
        entities.Add(new ExtractedEntity
        {
            Key = EntityKinds.Sequence + ":" + name.Normalized,
            Kind = EntityKinds.Sequence,
            Name = name.BaseName,
            QualifiedName = name.Display,
            StartLine = startLine + LineOffset,
            EndLine = Math.Max(startLine, endLine) + LineOffset,
            Certainty = Structural,
            Properties = AnalysisFactory.Props(("schema", name.Schema)),
        });
    }

    /// <summary>
    /// Adds a body reference: <paramref name="relationKind"/> is reads/writes/calls, <paramref name="targetKind"/> is
    /// table, procedure or sql_function. Table targets that name a view defined in the same script resolve to the view.
    /// </summary>
    public void AddReference(string fromKey, string relationKind, string targetKind, SqlObjectName target, int line,
        Certainty certainty, string? operation = null)
    {
        if (target.IsTemporary || target.IsVariable) return;
        references.Add(new ReferenceFact(fromKey, relationKind, targetKind, target, line, certainty, operation));
    }

    /// <summary>Adds a structural relation (line is local and gets the fragment offset).</summary>
    public void AddRelation(string fromKey, string toKey, string kind, int line, Certainty certainty,
        IReadOnlyDictionary<string, string>? properties = null)
    {
        relations.Add(new ExtractedRelation
        {
            FromKey = fromKey,
            ToKey = toKey,
            Kind = kind,
            Certainty = certainty,
            Line = line + LineOffset,
            Properties = properties,
        });
    }

    /// <summary>Materializes all collected facts into <paramref name="analysis"/>.</summary>
    public void AppendTo(DocumentAnalysis analysis)
    {
        var pkColumnsByTable = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var pkColumnKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pk in primaryKeys)
        {
            pkColumnsByTable.TryAdd(TableKey(pk.Table), pk.Columns);
            foreach (var c in pk.Columns) pkColumnKeys.Add(ColumnKey(pk.Table, c));
        }

        foreach (var table in tables)
        {
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = table.Key,
                Kind = EntityKinds.Table,
                Name = table.Name.BaseName,
                QualifiedName = table.Name.Display,
                StartLine = table.StartLine + LineOffset,
                EndLine = table.EndLine + LineOffset,
                Certainty = Structural,
                Properties = AnalysisFactory.Props(
                    ("schema", table.Name.Schema),
                    ("database", table.Name.Database),
                    ("temporary", table.Temporary ? "true" : null)),
            });
        }

        foreach (var (table, column) in columns)
        {
            var key = ColumnKey(table, column.Name);
            var primaryKey = pkColumnKeys.Contains(key);
            var nullable = column.Nullable ?? !(primaryKey || column.Identity);
            var signature = column.DataType is not null
                ? column.DataType + (nullable ? " NULL" : " NOT NULL")
                : column.Computed is not null ? "AS " + column.Computed : null;
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = key,
                Kind = EntityKinds.Column,
                Name = column.Name,
                QualifiedName = table.Display + "." + column.Name,
                StartLine = column.Line + LineOffset,
                EndLine = column.Line + LineOffset,
                Certainty = Structural,
                ContainerKey = TableKey(table),
                Signature = signature,
                Description = column.Description,
                Properties = AnalysisFactory.Props(
                    ("dataType", column.DataType),
                    ("nullable", nullable ? "true" : "false"),
                    ("identity", column.Identity ? "true" : null),
                    ("default", column.Default),
                    ("primaryKey", primaryKey ? "true" : null),
                    ("unique", column.Unique ? "true" : null),
                    ("computed", column.Computed)),
            });
        }

        foreach (var pk in primaryKeys)
        {
            var tableKey = TableKey(pk.Table);
            var suffix = pk.ConstraintName?.ToLowerInvariant() ?? "pk";
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = EntityKinds.PrimaryKey + ":" + pk.Table.Normalized + "." + suffix,
                Kind = EntityKinds.PrimaryKey,
                Name = pk.ConstraintName ?? "PRIMARY KEY",
                QualifiedName = pk.Table.Display + "." + (pk.ConstraintName ?? "pk"),
                StartLine = pk.Line + LineOffset,
                EndLine = pk.Line + LineOffset,
                Certainty = Structural,
                ContainerKey = tableKey,
                Signature = "PRIMARY KEY (" + SqlText.ColumnList(pk.Columns) + ")",
                Properties = AnalysisFactory.Props(
                    ("table", pk.Table.Display),
                    ("columns", SqlText.ColumnList(pk.Columns)),
                    ("clustered", pk.Clustered is null ? null : pk.Clustered.Value ? "true" : "false")),
            });
        }

        foreach (var fk in foreignKeys)
        {
            var tableKey = TableKey(fk.Table);
            var referencedKey = TableKey(fk.ReferencedTable);
            var referencedColumns = fk.ReferencedColumns;
            if (referencedColumns.Count == 0 && pkColumnsByTable.TryGetValue(referencedKey, out var pkColumns) && pkColumns.Count == fk.Columns.Count)
                referencedColumns = pkColumns;
            var name = fk.ConstraintName ?? "fk_" + string.Join('_', fk.Columns);
            var fkKey = EntityKinds.ForeignKey + ":" + fk.Table.Normalized + "." + name.ToLowerInvariant();
            var signature = "FOREIGN KEY (" + SqlText.ColumnList(fk.Columns) + ") REFERENCES " + fk.ReferencedTable.Display
                + (referencedColumns.Count > 0 ? " (" + SqlText.ColumnList(referencedColumns) + ")" : "")
                + (fk.OnDelete is null ? "" : " ON DELETE " + fk.OnDelete.ToUpperInvariant())
                + (fk.OnUpdate is null ? "" : " ON UPDATE " + fk.OnUpdate.ToUpperInvariant());
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = fkKey,
                Kind = EntityKinds.ForeignKey,
                Name = name,
                QualifiedName = fk.Table.Display + "." + name,
                StartLine = fk.Line + LineOffset,
                EndLine = fk.Line + LineOffset,
                Certainty = Structural,
                ContainerKey = tableKey,
                Signature = signature,
                Properties = AnalysisFactory.Props(
                    ("table", fk.Table.Display),
                    ("columns", SqlText.ColumnList(fk.Columns)),
                    ("referencedTable", fk.ReferencedTable.Display),
                    ("referencedColumns", referencedColumns.Count > 0 ? SqlText.ColumnList(referencedColumns) : null),
                    ("onDelete", fk.OnDelete),
                    ("onUpdate", fk.OnUpdate)),
            });
            var relationProps = AnalysisFactory.Props(("constraint", name), ("onDelete", fk.OnDelete), ("onUpdate", fk.OnUpdate));
            analysis.Relations.Add(new ExtractedRelation
            {
                FromKey = tableKey,
                ToKey = referencedKey,
                Kind = RelationKinds.ForeignKey,
                Certainty = Structural,
                Line = fk.Line + LineOffset,
                Description = signature,
                Properties = relationProps,
            });
            if (referencedColumns.Count == fk.Columns.Count)
            {
                for (var i = 0; i < fk.Columns.Count; i++)
                {
                    analysis.Relations.Add(new ExtractedRelation
                    {
                        FromKey = ColumnKey(fk.Table, fk.Columns[i]),
                        ToKey = ColumnKey(fk.ReferencedTable, referencedColumns[i]),
                        Kind = RelationKinds.ForeignKey,
                        Certainty = Structural,
                        Line = fk.Line + LineOffset,
                        Properties = relationProps,
                    });
                }
            }
        }

        analysis.Entities.AddRange(entities);
        analysis.Relations.AddRange(relations);

        foreach (var group in references.GroupBy(r => (r.FromKey, r.RelationKind, ToKey: ResolveTarget(r))))
        {
            var best = group.OrderBy(r => r.Certainty).ThenBy(r => r.Line).First();
            var operations = group.Select(r => r.Operation).Where(o => o is not null).Distinct(StringComparer.Ordinal).ToArray();
            analysis.Relations.Add(new ExtractedRelation
            {
                FromKey = group.Key.FromKey,
                ToKey = group.Key.ToKey,
                Kind = group.Key.RelationKind,
                Certainty = best.Certainty,
                Line = best.Line + LineOffset,
                Properties = AnalysisFactory.Props(("operations", operations.Length == 0 ? null : string.Join(',', operations))),
            });
        }
    }

    private string ResolveTarget(ReferenceFact reference) => reference.TargetKind switch
    {
        EntityKinds.Procedure => EntityKey.Procedure(reference.Target.KeyText),
        EntityKinds.SqlFunction => EntityKey.SqlFunction(reference.Target.KeyText),
        _ => viewKeysByName.TryGetValue(reference.Target.Normalized, out var viewKey) ? viewKey : TableKey(reference.Target),
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
