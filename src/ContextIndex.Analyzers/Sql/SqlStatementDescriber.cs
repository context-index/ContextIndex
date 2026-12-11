// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Sql;

/// <summary>Builds short chunk headings such as <c>CREATE TABLE sales.Orders</c> from a statement's tokens.</summary>
internal static class SqlStatementDescriber
{
    private static readonly HashSet<string> ObjectKinds = new(StringComparer.OrdinalIgnoreCase)
    { "TABLE", "VIEW", "INDEX", "TRIGGER", "PROCEDURE", "PROC", "FUNCTION", "SEQUENCE", "SCHEMA", "TYPE", "DATABASE", "EXTENSION", "ROLE", "USER", "SYNONYM", "DOMAIN" };

    private static readonly HashSet<string> SkippedModifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "OR", "REPLACE", "ALTER", "UNIQUE", "CLUSTERED", "NONCLUSTERED", "TEMP", "TEMPORARY", "GLOBAL", "LOCAL", "UNLOGGED",
        "VIRTUAL", "RECURSIVE", "FULLTEXT", "SPATIAL", "BITMAP", "CONSTRAINT", "SECURE", "TRANSIENT", "EDITIONABLE", "NONEDITIONABLE",
        "FORCE", "NO", "EXTERNAL", "FOREIGN",
    };

    private static readonly HashSet<string> KnownVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "WITH", "SET", "DECLARE", "GRANT", "REVOKE", "DENY", "USE", "PRINT", "IF", "BEGIN", "COMMIT", "ROLLBACK", "COMMENT",
        "COPY", "VACUUM", "ANALYZE", "PRAGMA", "RAISERROR", "THROW", "WHILE", "RETURN", "VALUES", "LOCK", "REINDEX", "CLUSTER",
        "REFRESH", "RENAME", "OPTIMIZE", "SHOW", "DESCRIBE", "EXPLAIN", "DO", "SAVEPOINT", "RELEASE", "START", "END",
    };

    public static string? Describe(IReadOnlyList<SqlToken> tokens)
    {
        if (tokens.Count == 0 || tokens[0].Kind != SqlTokenKind.Word) return null;
        var c = new TokenCursor(tokens);
        var verb = c.Next()!.Value.Text.ToUpperInvariant();
        switch (verb)
        {
            case "CREATE":
            case "ALTER":
            case "DROP":
                {
                    var materialized = false;
                    while (c.Current is { Kind: SqlTokenKind.Word } m && !ObjectKinds.Contains(m.Text))
                    {
                        if (m.Is("MATERIALIZED")) materialized = true;
                        else if (m.Is("DEFINER") || m.Is("ALGORITHM") || m.Is("SQL"))
                        {
                            // MySQL: DEFINER = `user`@`host`, ALGORITHM = MERGE, SQL SECURITY INVOKER
                            c.Position++;
                            while (!c.AtEnd && !(c.Current is { Kind: SqlTokenKind.Word } w && (ObjectKinds.Contains(w.Text) || w.Is("ALGORITHM") || w.Is("SQL"))))
                                c.Position++;
                            continue;
                        }
                        else if (!SkippedModifiers.Contains(m.Text)) break;
                        c.Position++;
                    }
                    if (c.Current is not { Kind: SqlTokenKind.Word } kindToken || !ObjectKinds.Contains(kindToken.Text)) return verb;
                    c.Position++;
                    var kind = kindToken.Text.ToUpperInvariant() switch
                    {
                        "PROC" => "PROCEDURE",
                        var k => k,
                    };
                    if (materialized) kind = "MATERIALIZED " + kind;
                    c.AcceptSequence("IF", "NOT", "EXISTS");
                    c.AcceptSequence("IF", "EXISTS");
                    c.Accept("CONCURRENTLY");
                    c.AcceptSequence("IF", "NOT", "EXISTS");
                    c.Accept("ONLY");
                    if (kind == "INDEX" && c.IsKeyword("ON"))
                    {
                        c.Position++;
                        c.Accept("ONLY");
                        return c.ParseName() is { } table ? $"{verb} INDEX ON {table.Display}" : $"{verb} INDEX";
                    }
                    return c.ParseName() is { } name ? $"{verb} {kind} {name.Display}" : $"{verb} {kind}";
                }
            case "INSERT":
            case "MERGE":
            case "REPLACE":
                {
                    while (c.Current is { Kind: SqlTokenKind.Word } m && (m.Is("INTO") || m.Is("OR") || m.Is("IGNORE") || m.Is("REPLACE") || m.Is("LOW_PRIORITY")))
                        c.Position++;
                    return c.ParseName() is { } target ? $"{verb} INTO {target.Display}" : verb;
                }
            case "UPDATE":
                {
                    c.Accept("ONLY");
                    return c.ParseName() is { } target ? $"UPDATE {target.Display}" : verb;
                }
            case "DELETE":
                {
                    c.Accept("FROM");
                    c.Accept("ONLY");
                    return c.ParseName() is { } target ? $"DELETE FROM {target.Display}" : verb;
                }
            case "TRUNCATE":
                {
                    c.Accept("TABLE");
                    return c.ParseName() is { } target ? $"TRUNCATE TABLE {target.Display}" : verb;
                }
            case "EXEC":
            case "EXECUTE":
            case "CALL":
                return c.ParseName() is { } proc ? $"{verb} {proc.Display}" : verb;
            default:
                return KnownVerbs.Contains(verb) ? verb : null;
        }
    }
}
