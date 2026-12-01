// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Analyzers.Sql;

/// <summary>Well-known system objects that are not project dependencies.</summary>
internal static class SqlSystemObjects
{
    private static readonly HashSet<string> SystemProcedures = new(StringComparer.OrdinalIgnoreCase)
    {
        "sp_executesql", "sp_rename", "sp_addextendedproperty", "sp_updateextendedproperty", "sp_dropextendedproperty",
        "sp_getapplock", "sp_releaseapplock", "sp_set_session_context", "sp_describe_first_result_set", "sp_refreshview",
        "sp_recompile", "sp_send_dbmail", "sp_xml_preparedocument", "sp_xml_removedocument", "sp_help", "sp_helptext",
        "sp_who", "sp_who2", "sp_lock", "sp_configure", "sp_msforeachtable", "sp_msforeachdb", "sp_start_job", "xp_cmdshell",
    };

    private static readonly HashSet<string> BuiltInTableFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "string_split", "generate_series", "openjson", "openrowset", "openquery", "opendatasource", "openxml",
        "unnest", "json_table", "jsonb_to_recordset", "json_to_recordset", "jsonb_array_elements", "json_array_elements",
    };

    private static readonly HashSet<string> MethodNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "value", "query", "exist", "nodes", "modify", "GetAncestor", "GetDescendant", "GetLevel", "GetReparentedValue",
        "IsDescendantOf", "ToString", "Parse", "Read", "Write", "GetRoot",
    };

    public static bool IsSystemProcedure(SqlObjectName name) =>
        SystemProcedures.Contains(name.BaseName) || string.Equals(name.Schema, "sys", StringComparison.OrdinalIgnoreCase);

    public static bool IsBuiltInTableFunction(SqlObjectName name) =>
        BuiltInTableFunctions.Contains(name.BaseName) || string.Equals(name.Schema, "sys", StringComparison.OrdinalIgnoreCase);

    /// <summary>xml/hierarchyid/spatial type methods that look like <c>schema.function()</c> calls.</summary>
    public static bool IsTypeMethod(string name) =>
        MethodNames.Contains(name) || (name.Length > 2 && name.StartsWith("ST", StringComparison.Ordinal) && char.IsUpper(name[2]));
}
