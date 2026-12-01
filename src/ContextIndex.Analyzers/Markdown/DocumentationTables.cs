// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Markdown;

/// <summary>A table found in documentation, reduced to plain cell text with exact line numbers.</summary>
/// <param name="StartLine">1-based first line (header row).</param>
/// <param name="EndLine">1-based last line.</param>
/// <param name="Header">Header cell texts.</param>
/// <param name="Rows">Data rows.</param>
internal sealed record DocTable(int StartLine, int EndLine, IReadOnlyList<string> Header, IReadOnlyList<DocTableRow> Rows)
{
    public IReadOnlyList<TableHeaderRole> Roles { get; } = Header.Select(TableHeaders.Classify).ToArray();

    public int IndexOf(TableHeaderRole role)
    {
        for (var i = 0; i < Roles.Count; i++) if (Roles[i] == role) return i;
        return -1;
    }

    public bool Has(TableHeaderRole role) => IndexOf(role) >= 0;

    /// <summary>Has a column name role and at least one column attribute (type, nullability, keys or description).</summary>
    public bool IsColumnDefinition => Has(TableHeaderRole.ColumnName) && (HasStrongColumnAttributes || Has(TableHeaderRole.Description));

    /// <summary>Has a column attribute that only makes sense for database columns (type, nullability, keys).</summary>
    public bool HasStrongColumnAttributes => Roles.Any(r => r is TableHeaderRole.DataType or TableHeaderRole.Nullable or TableHeaderRole.Required
        or TableHeaderRole.PrimaryKey or TableHeaderRole.ForeignKey or TableHeaderRole.KeyFlag);

    public bool IsRelationship => Has(TableHeaderRole.From) && Has(TableHeaderRole.To);
}

/// <summary>A data row of a <see cref="DocTable"/>.</summary>
internal sealed record DocTableRow(int Line, IReadOnlyList<string> Cells)
{
    public string Cell(int index) => index >= 0 && index < Cells.Count ? Cells[index].Trim() : "";
}

/// <summary>A database table name found in the text preceding a column definition table.</summary>
/// <param name="Name">Name as written (quotes removed), e.g. <c>dbo.Orders</c>.</param>
/// <param name="Line">1-based line of the context.</param>
/// <param name="Explicit">True for explicit forms such as "Table: dbo.Orders"; false for a bare identifier heading.</param>
internal sealed record TableNameMatch(string Name, int Line, bool Explicit)
{
    public bool Qualified => EntityKey.SplitSqlName(Name).Count > 1;
}

/// <summary>A documented foreign key target.</summary>
internal sealed record ForeignKeyTarget(string Table, string? Column)
{
    public override string ToString() => Column is null ? Table : Table + "." + Column;
}

/// <summary>
/// Extracts facts from structured documentation tables: column definition tables (with a table name taken from the
/// preceding context) and relationship tables (From/To/Kind). Header names are recognized via <see cref="TableHeaders"/>.
/// </summary>
internal static partial class DocumentationTables
{
    private const string Part = @"(?:\[[^\]]+\]|[\p{L}_][\p{L}\p{N}_$#@]*)";
    private const string Name = Part + @"(?:\." + Part + @"){0,2}";
    private const string Article = @"(?:(?:the|die|der|des)\s+)?";
    private const string TableWord = @"(?:(?:db|database|datenbank|sql)[- ]?)?(?:table|tabelle)";
    private const string OpenQuote = "[„\"“'‚«»`]";
    private const string CloseQuote = "[“\"”'‘»«`]";

    [GeneratedRegex("^" + Article + TableWord + @"\s*[:：]\s*" + OpenQuote + "?(?<name>" + Name + ")" + CloseQuote + "?(?<rest>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ColonFormRegex();

    [GeneratedRegex("^" + Article + TableWord + @"\s+" + OpenQuote + "(?<name>" + Name + ")" + CloseQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuotedFormRegex();

    [GeneratedRegex("^" + Article + TableWord + @"\s+(?<name>" + Name + ")(?<rest>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BareFormRegex();

    [GeneratedRegex("^" + Article + OpenQuote + "?(?<name>" + Name + ")" + CloseQuote + @"?(?:\s+|-)(?:table|tabelle)\b(?<rest>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SuffixFormRegex();

    [GeneratedRegex("^" + OpenQuote + "?(?<name>" + Name + ")" + CloseQuote + @"?(?:\s*\([^()]*\))?\s*:?$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierHeadingRegex();

    [GeneratedRegex(@"^\s*(?:$|[(\-–—,;:/]|\.\s*$)", RegexOptions.CultureInvariant)]
    private static partial Regex AcceptableRestRegex();

    [GeneratedRegex(@"^(?<name>.*?\S)\s*\((?<annotation>[^()]*)\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex NameAnnotationRegex();

    [GeneratedRegex(@"^(?<type>.*?\S)\s+(?<not>not\s+)?null$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TypeNullabilityRegex();

    [GeneratedRegex(@"\bpk\b|primary|primär|primaer", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrimaryKeyMarkerRegex();

    [GeneratedRegex(@"\bfk\b|foreign\s*key|fremdschl(?:ü|ue)ssel|→|->|⇒|=>|➔|➜|⟶|\breferences\b|\breferenziert\b|\bverweist\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForeignKeyMarkerRegex();

    [GeneratedRegex(@"→|->|⇒|=>|➔|➜|⟶", RegexOptions.CultureInvariant)]
    private static partial Regex ArrowRegex();

    [GeneratedRegex(@"\b(?:fk|pk|foreign\s+key|primary\s+key|fremdschlüssel|fremdschluessel|references?|referenziert|referenz|verweist|verweis|ref|to|auf|zu|nach|on|siehe|see|table|tabelle|column|spalte)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForeignKeyNoiseRegex();

    [GeneratedRegex(@"(?<table>" + Name + @")(?:\s*\(\s*(?<column>" + Part + @")\s*\))?", RegexOptions.CultureInvariant)]
    private static partial Regex ForeignKeyTargetRegex();

    /// <summary>Words that are never table names ("The following table", "Die folgende Tabelle").</summary>
    private static readonly HashSet<string> NonNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "following", "folgende", "folgenden", "nachfolgende", "nachfolgenden", "untenstehende", "obige", "obigen", "this", "that",
        "these", "those", "diese", "dieser", "dieses", "the", "a", "an", "ein", "eine", "einer", "below", "above", "next", "previous",
        "same", "each", "jede", "jeder", "nächste", "vorherige", "corresponding", "entsprechende", "related", "zugehörige", "jeweilige",
        "new", "neue", "neuen", "of", "der", "die", "das", "von", "with", "mit", "and", "und", "for", "für", "in", "im", "is", "ist",
        "see", "siehe", "example", "beispiel", "sample", "result", "ergebnis", "summary", "another", "weitere", "other", "andere",
    };

    /// <summary>Section headings that describe a part of a table rather than the table itself.</summary>
    private static readonly HashSet<string> GenericHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        "columns", "column", "spalten", "spalte", "fields", "field", "felder", "feld", "attributes", "attribute", "attributes",
        "schema", "structure", "struktur", "aufbau", "definition", "definitions", "definitionen", "overview", "übersicht", "uebersicht",
        "details", "keys", "key", "schlüssel", "schluessel", "indexes", "indices", "indizes", "index", "constraints", "datenmodell",
        "data model", "beschreibung", "description", "table", "tables", "tabelle", "tabellen", "parameters", "parameter", "properties",
        "property", "eigenschaften", "options", "optionen", "settings", "einstellungen", "configuration", "konfiguration", "arguments",
        "argumente", "values", "werte", "members", "layout", "inhalt", "content", "contents", "data", "daten", "columns and types",
        "spaltenbeschreibung", "feldbeschreibung", "fields and types", "relations", "relationships", "beziehungen", "foreign keys",
        "fremdschlüssel", "primary key", "primärschlüssel", "notes", "hinweise", "remarks", "bemerkungen", "example", "examples",
        "beispiel", "beispiele", "summary", "zusammenfassung", "introduction", "einleitung", "general", "allgemein", "allgemeines",
        "request", "response", "returns", "rückgabe", "input", "output", "eingabe", "ausgabe", "glossary", "glossar", "changelog",
        "history", "historie", "änderungen", "changes", "version", "versions", "todo", "faq", "references", "referenzen", "links",
    };

    private static readonly HashSet<string> ParenthesisNonColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "optional", "nullable", "cascade", "soft", "logical", "logisch", "logische", "on delete cascade", "n:1", "1:n", "1:1", "m:n",
    };

    /// <summary>True for headings such as "Columns" or "Spalten" that describe a part of the enclosing section's subject.</summary>
    public static bool IsGenericHeading(string title)
    {
        var cleaned = title.Trim().TrimEnd(':').Trim();
        return GenericHeadings.Contains(cleaned) || TableHeaders.Classify(cleaned) != TableHeaderRole.Unknown;
    }

    /// <summary>
    /// Recognizes a table name in a context line: "Table: dbo.Orders", "Tabelle: Orders", "Table `sales.Orders`",
    /// "Tabelle „Orders“", "Orders table", "Tabelle Orders" and, for headings, a bare (schema.)identifier such as
    /// "dbo.Orders" or "sales.Orders (Bestellungen)".
    /// </summary>
    public static TableNameMatch? MatchTableName(string text, int line, bool isHeading)
    {
        var value = text.Trim().Trim('*', '_').Trim();
        if (value.Length == 0 || value.Length > 200) return null;

        var colon = ColonFormRegex().Match(value);
        if (colon.Success && AcceptableRest(colon.Groups["rest"].Value)) return Accept(colon.Groups["name"].Value, line, true);
        var quoted = QuotedFormRegex().Match(value);
        if (quoted.Success) return Accept(quoted.Groups["name"].Value, line, true);
        var bare = BareFormRegex().Match(value);
        if (bare.Success && AcceptableRest(bare.Groups["rest"].Value)) return Accept(bare.Groups["name"].Value, line, true);
        var suffix = SuffixFormRegex().Match(value);
        if (suffix.Success && AcceptableRest(suffix.Groups["rest"].Value)) return Accept(suffix.Groups["name"].Value, line, true);

        if (!isHeading || IsGenericHeading(value)) return null;
        var identifier = IdentifierHeadingRegex().Match(value);
        return identifier.Success ? Accept(identifier.Groups["name"].Value, line, false) : null;

        static TableNameMatch? Accept(string name, int line, bool isExplicit)
        {
            var cleaned = name.Trim().Trim('`', '"', '\'').Trim();
            if (cleaned.Length < 2 || NonNames.Contains(cleaned) || GenericHeadings.Contains(cleaned)) return null;
            return new TableNameMatch(cleaned, line, isExplicit);
        }
    }

    private static bool AcceptableRest(string rest) => AcceptableRestRegex().IsMatch(rest);

    /// <summary>Parses a foreign key target such as "dbo.Customers.Id", "Customers(Id)", "→ Customers.Id" or "FK to Customers (Id)".</summary>
    public static ForeignKeyTarget? ParseForeignKeyTarget(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = ArrowRegex().Replace(text, " ");
        value = ForeignKeyNoiseRegex().Replace(value, " ").Trim().Trim(',', ';', ':', '.', '-', '`', '"', '\'').Trim();
        if (value.Length == 0 || TableHeaders.IsAffirmative(value) || TableHeaders.IsNegative(value)) return null;
        var match = ForeignKeyTargetRegex().Match(value);
        if (!match.Success) return null;
        var table = match.Groups["table"].Value;
        if (TableHeaders.IsAffirmative(table) || NonNames.Contains(table)) return null;
        var column = match.Groups["column"].Success ? match.Groups["column"].Value.Trim() : null;
        if (column is not null && !ParenthesisNonColumns.Contains(column)) return new ForeignKeyTarget(DisplayName(table), Unbracket(column));

        var parts = EntityKey.SplitSqlName(table);
        return parts.Count switch
        {
            >= 3 => new ForeignKeyTarget(string.Join('.', parts.Take(parts.Count - 1)), parts[^1]),
            2 => new ForeignKeyTarget(parts[0], parts[1]),
            1 => new ForeignKeyTarget(parts[0], null),
            _ => null,
        };
    }

    /// <summary>Maps a relationship cell ("uses", "ruft auf", "liest", ...) to a relation kind. Defaults to depends_on.</summary>
    public static string MapRelationKind(string? text)
    {
        var value = (text ?? "").Trim().ToLowerInvariant();
        if (value.Length == 0) return RelationKinds.DependsOn;
        var asConstant = value.Replace(' ', '_').Replace('-', '_');
        if (RelationKinds.DependencyKinds.Contains(asConstant) || asConstant == RelationKinds.Contains) return asConstant;
        if (ContainsAny(value, "foreign key", "fremdschlüssel", "fremdschluessel") || value is "fk") return RelationKinds.ForeignKey;
        if (ContainsAny(value, "depend", "abhängig", "abhaengig", "hängt ab", "haengt ab", "benötigt", "requires", "needs")) return RelationKinds.DependsOn;
        if (ContainsAny(value, "implement")) return RelationKinds.Implements;
        if (ContainsAny(value, "inherit", "extends", "erbt", "erweitert", "derives")) return RelationKinds.Inherits;
        if (ContainsAny(value, "flows", "flow to", "sends", "sendet", "fließt", "fliesst", "liefert", "publishes", "publiziert")) return RelationKinds.FlowsTo;
        if (ContainsAny(value, "reference", "refers", "referenziert", "verweist")) return RelationKinds.References;
        if (ContainsAny(value, "read", "liest", "lesen", "queries", "abfrag")) return RelationKinds.Reads;
        if (ContainsAny(value, "write", "schreibt", "schreiben", "updates", "aktualisiert", "inserts", "speichert")) return RelationKinds.Writes;
        if (ContainsAny(value, "call", "ruft", "aufruf", "invokes", "invoke")) return RelationKinds.Calls;
        if (ContainsAny(value, "use", "nutzt", "verwendet", "benutzt", "nutzen", "verwenden")) return RelationKinds.Uses;
        if (ContainsAny(value, "part of", "teil von", "gehört zu")) return RelationKinds.PartOf;
        if (ContainsAny(value, "describes", "beschreibt")) return RelationKinds.Describes;
        if (ContainsAny(value, "maps", "mapped", "abgebildet")) return RelationKinds.MapsTo;
        return RelationKinds.DependsOn;

        static bool ContainsAny(string value, params string[] needles) =>
            needles.Any(n => value.Contains(n, StringComparison.Ordinal));
    }

    /// <summary>Adds table and column entities plus documented foreign keys for a column definition table.</summary>
    public static void AddColumnDefinitions(DocumentAnalysis analysis, DocTable table, TableNameMatch name, Certainty certainty, string? description)
    {
        var tableName = DisplayName(name.Name);
        var tableKey = EntityKey.Table(name.Name);
        var parts = EntityKey.SplitSqlName(name.Name);
        analysis.Entities.Add(new ExtractedEntity
        {
            Key = tableKey,
            Kind = EntityKinds.Table,
            Name = parts.Count > 0 ? parts[^1] : tableName,
            QualifiedName = tableName,
            StartLine = Math.Min(name.Line, table.StartLine),
            EndLine = table.EndLine,
            Certainty = certainty,
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
        });

        int nameIdx = table.IndexOf(TableHeaderRole.ColumnName), typeIdx = table.IndexOf(TableHeaderRole.DataType),
            nullIdx = table.IndexOf(TableHeaderRole.Nullable), requiredIdx = table.IndexOf(TableHeaderRole.Required),
            pkIdx = table.IndexOf(TableHeaderRole.PrimaryKey), fkIdx = table.IndexOf(TableHeaderRole.ForeignKey),
            keyIdx = table.IndexOf(TableHeaderRole.KeyFlag), descIdx = table.IndexOf(TableHeaderRole.Description);

        foreach (var row in table.Rows)
        {
            var columnName = ColumnName(row.Cell(nameIdx), out var annotation);
            if (columnName is null) continue;

            var dataType = row.Cell(typeIdx).Trim('`').Trim();
            bool? nullable = null;
            var typeNull = TypeNullabilityRegex().Match(dataType);
            if (typeNull.Success)
            {
                nullable = !typeNull.Groups["not"].Success;
                dataType = typeNull.Groups["type"].Value.Trim();
            }
            nullable = NullableFrom(row.Cell(nullIdx)) ?? RequiredToNullable(row.Cell(requiredIdx)) ?? nullable;

            bool? primaryKey = null;
            if (pkIdx >= 0) primaryKey = IsPrimaryKeyCell(row.Cell(pkIdx));
            var keyCell = row.Cell(keyIdx);
            if (keyIdx >= 0 && PrimaryKeyMarkerRegex().IsMatch(keyCell)) primaryKey = true;
            if (annotation is not null && PrimaryKeyMarkerRegex().IsMatch(annotation)) primaryKey = true;
            if (primaryKey is null && keyIdx >= 0) primaryKey = false;

            var foreignKey = ForeignKeyFrom(row.Cell(fkIdx), keyCell, annotation, out var target);
            var columnDescription = row.Cell(descIdx);
            var columnDisplay = Unbracket(columnName);
            var columnKey = EntityKey.Column(name.Name, columnName);

            analysis.Entities.Add(new ExtractedEntity
            {
                Key = columnKey,
                Kind = EntityKinds.Column,
                Name = columnDisplay,
                QualifiedName = tableName + "." + columnDisplay,
                StartLine = row.Line,
                EndLine = row.Line,
                Certainty = certainty,
                ContainerKey = tableKey,
                Signature = dataType.Length > 0 ? dataType : null,
                Description = columnDescription.Length > 0 ? columnDescription : null,
                Properties = AnalysisFactory.Props(
                    ("dataType", dataType),
                    ("nullable", BoolText(nullable)),
                    ("primaryKey", BoolText(primaryKey)),
                    ("foreignKey", target?.ToString() ?? (foreignKey ? "true" : null)),
                    ("description", columnDescription)),
            });

            if (target is null) continue;
            var via = AnalysisFactory.Props(("via", "documentation-table"));
            if (target.Column is not null)
            {
                analysis.Relations.Add(new ExtractedRelation
                {
                    FromKey = columnKey,
                    ToKey = EntityKey.Column(target.Table, target.Column),
                    Kind = RelationKinds.ForeignKey,
                    Certainty = certainty,
                    Line = row.Line,
                    Properties = via,
                });
            }
            analysis.Relations.Add(new ExtractedRelation
            {
                FromKey = tableKey,
                ToKey = EntityKey.Table(target.Table),
                Kind = RelationKinds.ForeignKey,
                Certainty = certainty,
                Line = row.Line,
                Properties = via,
            });
        }
    }

    /// <summary>Adds relations for a relationship table (From/To with optional relation kind and description).</summary>
    public static void AddRelationships(DocumentAnalysis analysis, DocTable table, Certainty certainty)
    {
        int fromIdx = table.IndexOf(TableHeaderRole.From), toIdx = table.IndexOf(TableHeaderRole.To),
            kindIdx = table.IndexOf(TableHeaderRole.RelationKind), descIdx = table.IndexOf(TableHeaderRole.Description);
        foreach (var row in table.Rows)
        {
            var label = row.Cell(kindIdx);
            var kind = MapRelationKind(label);
            var description = row.Cell(descIdx);
            foreach (var from in SplitValues(row.Cell(fromIdx)))
            {
                var fromKey = ReferenceKeys.Parse(from);
                if (fromKey is null) continue;
                foreach (var to in SplitValues(row.Cell(toIdx)))
                {
                    var toKey = ReferenceKeys.Parse(to);
                    if (toKey is null || toKey == fromKey) continue;
                    analysis.Relations.Add(new ExtractedRelation
                    {
                        FromKey = fromKey,
                        ToKey = toKey,
                        Kind = kind,
                        Certainty = certainty,
                        Line = row.Line,
                        Description = description.Length > 0 ? description : null,
                        Properties = AnalysisFactory.Props(("label", label)),
                    });
                }
            }
        }
    }

    /// <summary>Splits a cell holding several values ("A, B", "A; B", "A&lt;br&gt;B"). Negative placeholders are dropped.</summary>
    public static IEnumerable<string> SplitValues(string cell) =>
        cell.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(v => !TableHeaders.IsNegative(v));

    private static string? ColumnName(string cell, out string? annotation)
    {
        annotation = null;
        var value = ReferenceKeys.Clean(cell);
        var match = NameAnnotationRegex().Match(value);
        if (match.Success)
        {
            annotation = match.Groups["annotation"].Value;
            value = ReferenceKeys.Clean(match.Groups["name"].Value);
        }
        if (value.Length == 0 || TableHeaders.IsNegative(value) || !value.Any(char.IsLetterOrDigit)) return null;
        return value;
    }

    private static bool? NullableFrom(string cell)
    {
        var value = cell.Trim().ToLowerInvariant();
        if (value.Length == 0) return null;
        if (value.StartsWith("not null", StringComparison.Ordinal) || value.StartsWith("nicht null", StringComparison.Ordinal)) return false;
        if (value is "null" or "nullable" or "optional") return true;
        if (TableHeaders.IsAffirmative(value)) return true;
        if (TableHeaders.IsNegative(value)) return false;
        return null;
    }

    private static bool? RequiredToNullable(string cell)
    {
        var value = cell.Trim().ToLowerInvariant();
        if (value.Length == 0) return null;
        if (value is "not null" or "required" or "pflicht" or "mandatory") return false;
        if (value is "optional" or "null" or "nullable") return true;
        if (TableHeaders.IsAffirmative(value)) return false;
        if (TableHeaders.IsNegative(value)) return true;
        return null;
    }

    private static bool? IsPrimaryKeyCell(string cell)
    {
        if (cell.Length == 0) return false;
        if (TableHeaders.IsAffirmative(cell) || PrimaryKeyMarkerRegex().IsMatch(cell)) return true;
        return TableHeaders.IsNegative(cell) ? false : null;
    }

    private static bool ForeignKeyFrom(string fkCell, string keyCell, string? annotation, out ForeignKeyTarget? target)
    {
        target = null;
        var isForeignKey = false;
        if (fkCell.Length > 0 && !TableHeaders.IsNegative(fkCell))
        {
            isForeignKey = true;
            if (!TableHeaders.IsAffirmative(fkCell)) target = ParseForeignKeyTarget(fkCell);
        }
        foreach (var candidate in new[] { keyCell, annotation })
        {
            if (target is not null || string.IsNullOrWhiteSpace(candidate)) continue;
            var marker = ForeignKeyMarkerRegex().Match(candidate);
            if (!marker.Success) continue;
            isForeignKey = true;
            target = ParseForeignKeyTarget(candidate[(marker.Index + marker.Length)..]);
        }
        return isForeignKey;
    }

    private static string? BoolText(bool? value) => value switch { true => "true", false => "false", null => null };

    /// <summary>Removes SQL quoting: <c>[dbo].[Orders]</c> → <c>dbo.Orders</c>.</summary>
    public static string DisplayName(string name)
    {
        var parts = EntityKey.SplitSqlName(name);
        return parts.Count == 0 ? name.Trim() : string.Join('.', parts);
    }

    private static string Unbracket(string name) => DisplayName(name);
}
