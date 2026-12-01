// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Knowledge;

/// <summary>Well-known entity kinds. Plugins may introduce additional lowercase kinds.</summary>
public static class EntityKinds
{
    public const string Application = "application";
    public const string Document = "document";
    public const string Section = "section";
    public const string Feature = "feature";
    public const string Module = "module";
    public const string Service = "service";
    public const string Namespace = "namespace";
    public const string Class = "class";
    public const string Interface = "interface";
    public const string Struct = "struct";
    public const string Record = "record";
    public const string Enum = "enum";
    public const string Mixin = "mixin";
    public const string Extension = "extension";
    public const string Widget = "widget";
    public const string Method = "method";
    public const string Constructor = "constructor";
    public const string Property = "property";
    public const string Field = "field";
    public const string Function = "function";
    public const string Endpoint = "endpoint";
    public const string Package = "package";
    public const string Library = "library";
    public const string Database = "database";
    public const string Schema = "schema";
    public const string Table = "table";
    public const string View = "view";
    public const string Column = "column";
    public const string PrimaryKey = "primary_key";
    public const string ForeignKey = "foreign_key";
    public const string Index = "index";
    public const string Trigger = "trigger";
    public const string Procedure = "procedure";
    public const string SqlFunction = "sql_function";
    public const string Sequence = "sequence";
    public const string Diagram = "diagram";
    public const string DiagramNode = "diagram_node";
    /// <summary>A value of a JSON document addressed by its JSON Pointer (<c>/cases/12/result</c>): type, line range, size and value hash.</summary>
    public const string JsonValue = "json_value";
    /// <summary>
    /// A file referenced from documentation or found in a documentation folder: PDF, Word, PowerPoint, Excel or an image. Its properties name the
    /// format, media type, size, the number of pages, slides or sheets, and for images the dimensions (<c>attachment:source/path</c>).
    /// </summary>
    public const string Attachment = "attachment";
    /// <summary>A page, slide or sheet of an attachment (contained in it; its lines are those of the part's extracted text).</summary>
    public const string AttachmentPart = "attachment_part";

    /// <summary>Kinds that represent named types and share the <c>type:</c> key prefix.</summary>
    public static readonly IReadOnlySet<string> TypeKinds = new HashSet<string>(StringComparer.Ordinal)
    { Class, Interface, Struct, Record, Enum, Mixin, Extension, Widget };

    public static readonly IReadOnlySet<string> DatabaseKinds = new HashSet<string>(StringComparer.Ordinal)
    { Database, Schema, Table, View, Column, PrimaryKey, ForeignKey, Index, Trigger, Procedure, SqlFunction, Sequence };
}

/// <summary>Well-known relation kinds. Direction is always "from depends on / points to target".</summary>
public static class RelationKinds
{
    /// <summary>Structural containment (table contains column, class contains method, document contains section).</summary>
    public const string Contains = "contains";
    public const string LinksTo = "links_to";
    public const string Mentions = "mentions";
    public const string Describes = "describes";
    public const string DependsOn = "depends_on";
    public const string References = "references";
    /// <summary>Foreign key: from referencing table/column to referenced table/column.</summary>
    public const string ForeignKey = "foreign_key";
    /// <summary>Trigger or index defined on a table/view.</summary>
    public const string OnTable = "on_table";
    public const string Reads = "reads";
    public const string Writes = "writes";
    public const string Calls = "calls";
    public const string Inherits = "inherits";
    public const string Implements = "implements";
    public const string Uses = "uses";
    public const string Imports = "imports";
    public const string Exposes = "exposes";
    public const string MapsTo = "maps_to";
    public const string FlowsTo = "flows_to";
    public const string PartOf = "part_of";
    public const string Depicts = "depicts";
    public const string StateOf = "state_of";
    /// <summary>A document shows an image inline (Markdown <c>![alt](diagram.png)</c>, HTML <c>&lt;img&gt;</c>); the alt text is the relation's <c>text</c>.</summary>
    public const string Embeds = "embeds";

    /// <summary>
    /// Relation kinds along which a change of the target propagates to the source (the source depends on the target).
    /// <see cref="Contains"/> is intentionally excluded: containment is handled separately by impact analysis.
    /// </summary>
    public static readonly IReadOnlySet<string> DependencyKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        DependsOn, References, ForeignKey, OnTable, Reads, Writes, Calls, Inherits, Implements, Uses, Imports,
        MapsTo, FlowsTo, LinksTo, Mentions, Describes, Depicts, StateOf, Exposes, PartOf, Embeds,
    };
}
