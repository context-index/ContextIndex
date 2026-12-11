// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Common;

/// <summary>Semantic role of a documentation table column, recognized from English and German header names.</summary>
public enum TableHeaderRole
{
    Unknown,
    ColumnName,
    DataType,
    Nullable,
    Required,
    PrimaryKey,
    ForeignKey,
    KeyFlag,
    Description,
    From,
    To,
    RelationKind,
}

/// <summary>Classifies table header cells (EN/DE synonyms, case- and punctuation-insensitive).</summary>
public static class TableHeaders
{
    private static readonly Dictionary<string, TableHeaderRole> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["column"] = TableHeaderRole.ColumnName, ["column name"] = TableHeaderRole.ColumnName, ["columnname"] = TableHeaderRole.ColumnName,
        ["name"] = TableHeaderRole.ColumnName, ["field"] = TableHeaderRole.ColumnName, ["field name"] = TableHeaderRole.ColumnName,
        ["feld"] = TableHeaderRole.ColumnName, ["feldname"] = TableHeaderRole.ColumnName, ["spalte"] = TableHeaderRole.ColumnName,
        ["spaltenname"] = TableHeaderRole.ColumnName, ["attribut"] = TableHeaderRole.ColumnName, ["attribute"] = TableHeaderRole.ColumnName,
        ["type"] = TableHeaderRole.DataType, ["data type"] = TableHeaderRole.DataType, ["datatype"] = TableHeaderRole.DataType,
        ["datentyp"] = TableHeaderRole.DataType, ["typ"] = TableHeaderRole.DataType, ["sql type"] = TableHeaderRole.DataType,
        ["nullable"] = TableHeaderRole.Nullable, ["null"] = TableHeaderRole.Nullable, ["null?"] = TableHeaderRole.Nullable,
        ["allow null"] = TableHeaderRole.Nullable, ["nullwerte"] = TableHeaderRole.Nullable, ["optional"] = TableHeaderRole.Nullable,
        ["required"] = TableHeaderRole.Required, ["mandatory"] = TableHeaderRole.Required, ["not null"] = TableHeaderRole.Required,
        ["pflicht"] = TableHeaderRole.Required, ["pflichtfeld"] = TableHeaderRole.Required,
        ["pk"] = TableHeaderRole.PrimaryKey, ["primary key"] = TableHeaderRole.PrimaryKey, ["primärschlüssel"] = TableHeaderRole.PrimaryKey,
        ["primaerschluessel"] = TableHeaderRole.PrimaryKey,
        ["fk"] = TableHeaderRole.ForeignKey, ["foreign key"] = TableHeaderRole.ForeignKey, ["fremdschlüssel"] = TableHeaderRole.ForeignKey,
        ["fremdschluessel"] = TableHeaderRole.ForeignKey, ["references"] = TableHeaderRole.ForeignKey, ["reference"] = TableHeaderRole.ForeignKey,
        ["referenz"] = TableHeaderRole.ForeignKey, ["verweis"] = TableHeaderRole.ForeignKey, ["referenziert"] = TableHeaderRole.ForeignKey,
        ["key"] = TableHeaderRole.KeyFlag, ["keys"] = TableHeaderRole.KeyFlag, ["schlüssel"] = TableHeaderRole.KeyFlag, ["schluessel"] = TableHeaderRole.KeyFlag,
        ["description"] = TableHeaderRole.Description, ["beschreibung"] = TableHeaderRole.Description, ["bemerkung"] = TableHeaderRole.Description,
        ["comment"] = TableHeaderRole.Description, ["kommentar"] = TableHeaderRole.Description, ["notes"] = TableHeaderRole.Description,
        ["remarks"] = TableHeaderRole.Description, ["erläuterung"] = TableHeaderRole.Description, ["purpose"] = TableHeaderRole.Description,
        ["from"] = TableHeaderRole.From, ["source"] = TableHeaderRole.From, ["von"] = TableHeaderRole.From, ["quelle"] = TableHeaderRole.From,
        ["caller"] = TableHeaderRole.From, ["consumer"] = TableHeaderRole.From,
        ["to"] = TableHeaderRole.To, ["target"] = TableHeaderRole.To, ["nach"] = TableHeaderRole.To, ["ziel"] = TableHeaderRole.To,
        ["callee"] = TableHeaderRole.To, ["provider"] = TableHeaderRole.To, ["depends on"] = TableHeaderRole.To, ["abhängig von"] = TableHeaderRole.To,
        ["relationship"] = TableHeaderRole.RelationKind, ["relation"] = TableHeaderRole.RelationKind, ["beziehung"] = TableHeaderRole.RelationKind,
        ["relation type"] = TableHeaderRole.RelationKind, ["art"] = TableHeaderRole.RelationKind, ["kind"] = TableHeaderRole.RelationKind,
        ["interaction"] = TableHeaderRole.RelationKind,
    };

    public static TableHeaderRole Classify(string header)
    {
        var cleaned = new string(header.Trim().Trim('*', '_', '`', ':', ' ').Where(c => !char.IsControl(c)).ToArray());
        return Synonyms.TryGetValue(cleaned, out var role) ? role : TableHeaderRole.Unknown;
    }

    /// <summary>True for affirmative cell values such as yes/ja/x/✓/true/1.</summary>
    public static bool IsAffirmative(string value) =>
        value.Trim().ToLowerInvariant() is "yes" or "y" or "ja" or "j" or "x" or "✓" or "✔" or "true" or "1" or "wahr" or "pk" or "fk";

    /// <summary>True for negative cell values such as no/nein/-/false/0/empty.</summary>
    public static bool IsNegative(string value) =>
        value.Trim().ToLowerInvariant() is "" or "no" or "n" or "nein" or "-" or "–" or "—" or "false" or "0" or "falsch";
}
