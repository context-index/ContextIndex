// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Sql;

namespace ContextIndex.UnitTests.Analyzers.Sql;

public sealed class SqlTokenizerTests
{
    [Fact]
    public void Tokenizes_quoted_identifiers_strings_and_comments_with_lines()
    {
        const string sql = "SELECT [Order Id], \"Name\", `key`, 'it''s', E'a\\'b', N'x' -- comment\n/* outer /* nested */ still */ FROM t1.x::text[] WHERE @p = $1 AND 1.5e3 <> .5";
        var tokens = SqlTokenizer.Tokenize(sql);

        Assert.Equal(
            [
                (SqlTokenKind.Word, "SELECT", 1),
                (SqlTokenKind.QuotedIdentifier, "Order Id", 1),
                (SqlTokenKind.Punctuation, ",", 1),
                (SqlTokenKind.QuotedIdentifier, "Name", 1),
                (SqlTokenKind.Punctuation, ",", 1),
                (SqlTokenKind.QuotedIdentifier, "key", 1),
                (SqlTokenKind.Punctuation, ",", 1),
                (SqlTokenKind.String, "it's", 1),
                (SqlTokenKind.Punctuation, ",", 1),
                (SqlTokenKind.String, "a'b", 1),
                (SqlTokenKind.Punctuation, ",", 1),
                (SqlTokenKind.String, "x", 1),
                (SqlTokenKind.Word, "FROM", 2),
                (SqlTokenKind.Word, "t1", 2),
                (SqlTokenKind.Punctuation, ".", 2),
                (SqlTokenKind.Word, "x", 2),
                (SqlTokenKind.Operator, "::", 2),
                (SqlTokenKind.Word, "text", 2),
                (SqlTokenKind.Punctuation, "[", 2),
                (SqlTokenKind.Punctuation, "]", 2),
                (SqlTokenKind.Word, "WHERE", 2),
                (SqlTokenKind.Variable, "@p", 2),
                (SqlTokenKind.Operator, "=", 2),
                (SqlTokenKind.Variable, "$1", 2),
                (SqlTokenKind.Word, "AND", 2),
                (SqlTokenKind.Number, "1.5e3", 2),
                (SqlTokenKind.Operator, "<>", 2),
                (SqlTokenKind.Number, ".5", 2),
            ],
            tokens.Select(t => (t.Kind, t.Value, t.Line)).ToArray());
    }

    [Fact]
    public void Dollar_quoted_bodies_are_single_tokens_with_content_range()
    {
        const string sql = "AS $fn$\nBEGIN\n  RETURN 1; -- $$ inside\nEND;\n$fn$ LANGUAGE plpgsql; SELECT $$a;b$$";
        var tokens = SqlTokenizer.Tokenize(sql);

        var body = tokens[1];
        Assert.Equal(SqlTokenKind.DollarString, body.Kind);
        Assert.Equal((1, 5), (body.Line, body.EndLine));
        Assert.Equal("\nBEGIN\n  RETURN 1; -- $$ inside\nEND;\n", sql[body.ContentStart..body.ContentEnd]);
        Assert.Equal((SqlTokenKind.Word, "LANGUAGE", 5), (tokens[2].Kind, tokens[2].Text, tokens[2].Line));
        Assert.Equal((SqlTokenKind.DollarString, "a;b"), (tokens[^1].Kind, tokens[^1].Value));

        var inner = SqlTokenizer.Tokenize(sql, body.ContentStart, body.ContentEnd, body.Line);
        Assert.Equal(("RETURN", 3), (inner[1].Text, inner[1].Line));
    }

    [Fact]
    public void Splits_statements_on_semicolons_go_lines_and_delimiters_but_not_inside_blocks()
    {
        const string sql = """
            CREATE TABLE a (id int); CREATE TABLE b (id int)
            GO
            CREATE TRIGGER t AFTER INSERT ON a FOR EACH ROW
            BEGIN
                UPDATE b SET id = CASE WHEN NEW.id > 0 THEN 1 ELSE 0 END;
                INSERT INTO b VALUES (NEW.id);
            END;
            BEGIN TRANSACTION;
            DELIMITER //
            CREATE PROCEDURE p() BEGIN IF 1 = 1 THEN SELECT 1; END IF; SELECT 2; END //
            DELIMITER ;
            CREATE TABLE c (id int)
            CREATE TABLE d (id int)
            """;
        var statements = SqlStatementSplitter.Split(SqlTokenizer.Tokenize(sql.ReplaceLineEndings("\n")));

        Assert.Equal(
            [
                (1, 1, "CREATE TABLE a"),
                (1, 1, "CREATE TABLE b"),
                (3, 7, "CREATE TRIGGER t"),
                (8, 8, "BEGIN"),
                (10, 10, "CREATE PROCEDURE p"),
                (12, 12, "CREATE TABLE c"),
                (13, 13, "CREATE TABLE d"),
            ],
            statements.Select(s => (s.StartLine, s.EndLine, SqlStatementDescriber.Describe(s.Tokens))).ToArray());
    }
}
