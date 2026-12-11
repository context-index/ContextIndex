// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Sql;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.UnitTests.Analyzers.Sql;

public sealed class SqlFragmentTests
{
    [Theory]
    [InlineData("sql")]
    [InlineData("SQL")]
    [InlineData("tsql")]
    [InlineData("t-sql")]
    [InlineData("mssql")]
    [InlineData("sqlserver")]
    [InlineData("postgresql")]
    [InlineData("postgres")]
    [InlineData("pgsql")]
    [InlineData("plpgsql")]
    [InlineData("psql")]
    [InlineData("mysql")]
    [InlineData("mariadb")]
    [InlineData("sqlite")]
    [InlineData("plsql")]
    [InlineData("oracle")]
    [InlineData(" sql ")]
    [InlineData("sql {.numberLines}")]
    public void Recognizes_sql_language_tags(string tag) => Assert.True(SqlFragment.IsSqlLanguage(tag));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("csharp")]
    [InlineData("mermaid")]
    [InlineData("sqlx")]
    [InlineData("nosql")]
    public void Rejects_other_language_tags(string? tag) => Assert.False(SqlFragment.IsSqlLanguage(tag));

    [Fact]
    public void Fragment_facts_are_offset_to_host_lines_and_use_context_certainty()
    {
        const string sql = """
            CREATE TABLE sales.Orders (
                OrderId int NOT NULL PRIMARY KEY,
                CustomerId int NOT NULL REFERENCES sales.Customers (CustomerId)
            );
            CREATE INDEX IX_Orders_Customer ON sales.Orders (CustomerId);
            """;
        var analysis = SqlFragment.Analyze(SqlTestSupport.Context(Certainty.Documented), sql, firstLine: 41);

        Assert.Null(analysis.Title);
        Assert.Null(analysis.Chunks);
        Assert.Empty(analysis.Diagnostics);
        var table = analysis.Entity("table:sales.orders");
        Assert.Equal((41, 44, Certainty.Documented), (table.StartLine, table.EndLine, table.Certainty));
        Assert.Equal(42, analysis.Entity("column:sales.orders.orderid").StartLine);
        Assert.Equal(42, analysis.Entity("primary_key:sales.orders.pk").StartLine);
        Assert.Equal(43, analysis.Entity("foreign_key:sales.orders.fk_customerid").StartLine);
        var fk = analysis.Relation("table:sales.orders", "table:sales.customers", RelationKinds.ForeignKey);
        Assert.Equal((43, Certainty.Documented), (fk.Line, fk.Certainty));
        Assert.Equal(45, analysis.Entity("index:sales.orders.ix_orders_customer").StartLine);
        Assert.All(analysis.Entities, e => Assert.Equal(Certainty.Documented, e.Certainty));
        analysis.AssertNoPipelineFacts();
    }

    [Fact]
    public void PostgreSql_fragment_offsets_diagnostics_and_dollar_quoted_bodies()
    {
        const string sql = """
            CREATE TABLE app.users (
                id bigserial PRIMARY KEY,
                email text NOT NULL
            );

            CREATE FUNCTION app.deactivate(p_id bigint) RETURNS void
            LANGUAGE plpgsql AS $body$
            BEGIN
                UPDATE app.users SET email = NULL WHERE id = p_id;
                DELETE FROM app.sessions WHERE user_id = p_id;
            END;
            $body$;
            """;
        var analysis = SqlFragment.Analyze(SqlTestSupport.Context(Certainty.Documented), sql, firstLine: 100);

        var info = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.InRange(info.Line!.Value, 100, 112);

        Assert.Equal(100, analysis.Entity("table:app.users").StartLine);
        Assert.Equal("true", analysis.Entity("column:app.users.id").Prop("identity"));
        var function = analysis.Entity("sql_function:app.deactivate");
        Assert.Equal((105, 111, Certainty.Documented), (function.StartLine, function.EndLine, function.Certainty));
        Assert.Equal("app.deactivate(p_id bigint) RETURNS void", function.Signature);

        var update = analysis.Relation("sql_function:app.deactivate", "table:app.users", RelationKinds.Writes);
        Assert.Equal((108, Certainty.Inferred, "update"), (update.Line, update.Certainty, update.Prop("operations")));
        var delete = analysis.Relation("sql_function:app.deactivate", "table:app.sessions", RelationKinds.Writes);
        Assert.Equal((109, "delete"), (delete.Line, delete.Prop("operations")));
    }

    [Fact]
    public void Fragment_handles_crlf_and_empty_input()
    {
        var crlf = SqlFragment.Analyze(SqlTestSupport.Context(), "CREATE TABLE t (\r\n  id int NOT NULL\r\n);\r\n", firstLine: 5);
        Assert.Equal(6, crlf.Entity("column:t.id").StartLine);
        Assert.Equal(7, crlf.Entity("table:t").EndLine);

        var empty = SqlFragment.Analyze(SqlTestSupport.Context(), "   \n  ", firstLine: 3);
        Assert.Empty(empty.Entities);
        Assert.Empty(empty.Diagnostics);
    }

    [Fact]
    public void Fragment_views_and_procedures_in_tsql()
    {
        const string sql = """
            CREATE VIEW dbo.ActiveCustomers AS
            SELECT c.Id FROM dbo.Customers c WHERE EXISTS (SELECT 1 FROM dbo.Orders o WHERE o.CustomerId = c.Id);
            GO
            CREATE PROCEDURE dbo.Archive AS
                INSERT dbo.CustomerArchive SELECT * FROM dbo.ActiveCustomers;
                TRUNCATE TABLE dbo.Staging;
            """;
        var analysis = SqlFragment.Analyze(SqlTestSupport.Context(Certainty.Documented), sql, firstLine: 10);

        Assert.Equal(
            [("table:dbo.customers", 11), ("table:dbo.orders", 11)],
            analysis.RelationsFrom("view:dbo.activecustomers", RelationKinds.Reads).Select(r => (r.ToKey, r.Line)).ToArray());
        // A reference to a view defined in the same script resolves to the view key.
        Assert.Equal(14, analysis.Relation("procedure:dbo.archive", "view:dbo.activecustomers", RelationKinds.Reads).Line);
        Assert.Equal("insert", analysis.Relation("procedure:dbo.archive", "table:dbo.customerarchive", RelationKinds.Writes).Prop("operations"));
        Assert.Equal(15, analysis.Relation("procedure:dbo.archive", "table:dbo.staging", RelationKinds.Writes).Line);
        Assert.All(analysis.Relations, r => Assert.Equal(Certainty.Documented, r.Certainty));
    }
}
