// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Sql;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Sql;

public sealed class SqlServerScriptTests
{
    [Fact]
    public void Analyzer_metadata_and_file_matching()
    {
        var analyzer = new SqlAnalyzer();
        Assert.Equal("sql", analyzer.Id);
        Assert.Equal("SQL (T-SQL ScriptDom + generic DDL)", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(100, analyzer.Priority);
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("db/schema.sql", ".sql", 10, SourceKind.Code)));
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("db/SCHEMA.SQL", ".SQL", 10, SourceKind.Code)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("docs/schema.md", ".md", 10, SourceKind.Documentation)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("db/schema.sqlite", ".sqlite", 10, SourceKind.Code)));
    }

    [Fact]
    public async Task Tables_use_the_name_as_written_and_report_title()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);

        Assert.Equal("scriptdom", analysis.Metadata["sql.parser"]);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        Assert.Equal("sales.Customers", analysis.Title);
        analysis.AssertNoPipelineFacts();

        var customers = analysis.Entity("table:sales.customers");
        Assert.Equal(EntityKinds.Table, customers.Kind);
        Assert.Equal("Customers", customers.Name);
        Assert.Equal("sales.Customers", customers.QualifiedName);
        Assert.Equal((6, 11), (customers.StartLine, customers.EndLine));
        Assert.Equal("sales", customers.Prop("schema"));
        Assert.Equal(Certainty.Verified, customers.Certainty);
        Assert.Null(customers.ContainerKey);

        Assert.Equal((14, 20), (analysis.Entity("table:sales.orders").StartLine, analysis.Entity("table:sales.orders").EndLine));
        Assert.Equal((23, 30), (analysis.Entity("table:sales.orderlines").StartLine, analysis.Entity("table:sales.orderlines").EndLine));
        Assert.Equal(3, analysis.Entities.Count(e => e.Kind == EntityKinds.Table));
    }

    [Fact]
    public async Task Columns_carry_type_nullability_identity_default_and_key_flags()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);

        var id = analysis.Entity("column:sales.customers.customerid");
        Assert.Equal(EntityKinds.Column, id.Kind);
        Assert.Equal("table:sales.customers", id.ContainerKey);
        Assert.Equal("CustomerId", id.Name);
        Assert.Equal("sales.Customers.CustomerId", id.QualifiedName);
        Assert.Equal(7, id.StartLine);
        Assert.Equal("INT NOT NULL", id.Signature);
        Assert.Equal("INT", id.Prop("dataType"));
        Assert.Equal("false", id.Prop("nullable"));
        Assert.Equal("true", id.Prop("identity"));
        Assert.Equal("true", id.Prop("primaryKey"));

        var email = analysis.Entity("column:sales.customers.email");
        Assert.Equal("NVARCHAR(256)", email.Prop("dataType"));
        Assert.Equal("true", email.Prop("unique"));
        Assert.Null(email.Prop("primaryKey"));

        var displayName = analysis.Entity("column:sales.customers.displayname");
        Assert.Equal("NVARCHAR(100) NULL", displayName.Signature);
        Assert.Equal("true", displayName.Prop("nullable"));

        Assert.Equal("SYSUTCDATETIME()", analysis.Entity("column:sales.customers.createdat").Prop("default"));
        Assert.Equal("'new'", analysis.Entity("column:sales.orders.status").Prop("default"));

        var total = analysis.Entity("column:sales.orders.total");
        Assert.Equal("DECIMAL(18,2)", total.Prop("dataType"));
        Assert.Equal("0", total.Prop("default"));
        Assert.Equal(18, total.StartLine);

        Assert.Equal("true", analysis.Entity("column:sales.orderlines.orderid").Prop("primaryKey"));
        Assert.Equal("true", analysis.Entity("column:sales.orderlines.lineno").Prop("primaryKey"));
        Assert.Null(analysis.Entity("column:sales.orderlines.productid").Prop("primaryKey"));
        Assert.Equal(13, analysis.Entities.Count(e => e.Kind == EntityKinds.Column));
    }

    [Fact]
    public async Task Primary_keys_inline_and_table_level()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);

        var inline = analysis.Entity("primary_key:sales.customers.pk_customers");
        Assert.Equal(EntityKinds.PrimaryKey, inline.Kind);
        Assert.Equal("table:sales.customers", inline.ContainerKey);
        Assert.Equal("PK_Customers", inline.Name);
        Assert.Equal(7, inline.StartLine);
        Assert.Equal("CustomerId", inline.Prop("columns"));
        Assert.Equal("true", inline.Prop("clustered"));

        var orders = analysis.Entity("primary_key:sales.orders.pk_orders");
        Assert.Equal(19, orders.StartLine);
        Assert.Equal("OrderId", orders.Prop("columns"));

        var composite = analysis.Entity("primary_key:sales.orderlines.pk_orderlines");
        Assert.Equal("table:sales.orderlines", composite.ContainerKey);
        Assert.Equal(29, composite.StartLine);
        Assert.Equal("OrderId, LineNo", composite.Prop("columns"));
        Assert.Equal("PRIMARY KEY (OrderId, LineNo)", composite.Signature);
    }

    [Fact]
    public async Task Foreign_keys_inline_and_alter_table_with_table_and_column_relations()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);

        var inline = analysis.Entity("foreign_key:sales.orders.fk_customerid");
        Assert.Equal(EntityKinds.ForeignKey, inline.Kind);
        Assert.Equal("table:sales.orders", inline.ContainerKey);
        Assert.Equal(16, inline.StartLine);
        Assert.Equal("CustomerId", inline.Prop("columns"));
        Assert.Equal("sales.Customers", inline.Prop("referencedTable"));
        Assert.Equal("CustomerId", inline.Prop("referencedColumns"));
        Assert.Null(inline.Prop("onDelete"));
        Assert.Equal(16, analysis.Relation("table:sales.orders", "table:sales.customers", RelationKinds.ForeignKey).Line);
        Assert.Equal(Certainty.Verified,
            analysis.Relation("column:sales.orders.customerid", "column:sales.customers.customerid", RelationKinds.ForeignKey).Certainty);

        var altered = analysis.Entity("foreign_key:sales.orderlines.fk_orderlines_orders");
        Assert.Equal("table:sales.orderlines", altered.ContainerKey);
        Assert.Equal("FK_OrderLines_Orders", altered.Name);
        Assert.Equal(34, altered.StartLine);
        Assert.Equal("cascade", altered.Prop("onDelete"));
        Assert.Equal("sales.Orders", altered.Prop("referencedTable"));
        var tableFk = analysis.Relation("table:sales.orderlines", "table:sales.orders", RelationKinds.ForeignKey);
        Assert.Equal(34, tableFk.Line);
        Assert.Equal("cascade", tableFk.Prop("onDelete"));
        Assert.Equal(34, analysis.Relation("column:sales.orderlines.orderid", "column:sales.orders.orderid", RelationKinds.ForeignKey).Line);
    }

    [Fact]
    public async Task Indexes_are_contained_by_their_table()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);

        var index = analysis.Entity("index:sales.orders.ix_orders_customerid");
        Assert.Equal(EntityKinds.Index, index.Kind);
        Assert.Equal("table:sales.orders", index.ContainerKey);
        Assert.Equal(38, index.StartLine);
        Assert.Equal("false", index.Prop("unique"));
        Assert.Equal("false", index.Prop("clustered"));
        Assert.Equal("CustomerId", index.Prop("columns"));
        Assert.Equal("Status", index.Prop("include"));
        Assert.Equal(38, analysis.Relation(index.Key, "table:sales.orders", RelationKinds.OnTable).Line);

        var unique = analysis.Entity("index:sales.customers.ux_customers_email");
        Assert.Equal("true", unique.Prop("unique"));
        Assert.Null(unique.Prop("clustered"));
        Assert.Equal(41, unique.StartLine);
        analysis.Relation(unique.Key, "table:sales.customers", RelationKinds.OnTable);
    }

    [Fact]
    public async Task Trigger_relates_to_its_table_and_body_tables()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);
        const string trigger = "trigger:sales.trg_orderlines_total";

        var entity = analysis.Entity(trigger);
        Assert.Equal(EntityKinds.Trigger, entity.Kind);
        Assert.Equal("trg_OrderLines_Total", entity.Name);
        Assert.Equal((45, 59), (entity.StartLine, entity.EndLine));

        var onTable = analysis.Relation(trigger, "table:sales.orderlines", RelationKinds.OnTable);
        Assert.Equal("insert,update", onTable.Prop("events"));
        Assert.Equal("after", onTable.Prop("timing"));
        Assert.Equal(45, onTable.Line);

        // UPDATE o ... FROM [sales].[Orders] AS o: the alias resolves to the written table, which is not also a read.
        var writes = analysis.Relation(trigger, "table:sales.orders", RelationKinds.Writes);
        Assert.Equal(51, writes.Line);
        Assert.Equal("update", writes.Prop("operations"));
        analysis.NoRelation(trigger, "table:sales.orders", RelationKinds.Reads);
        Assert.Equal(55, analysis.Relation(trigger, "table:sales.orderlines", RelationKinds.Reads).Line);
        Assert.Equal(56, analysis.Relation(trigger, "table:catalog.products", RelationKinds.Reads).Line);
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey.Contains("inserted", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Procedure_body_excludes_ctes_temp_tables_and_system_procedures()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);
        const string procedure = "procedure:sales.usp_closeorder";

        var entity = analysis.Entity(procedure);
        Assert.Equal(EntityKinds.Procedure, entity.Kind);
        Assert.Equal((62, 80), (entity.StartLine, entity.EndLine));
        Assert.Equal("sales.usp_CloseOrder(@OrderId INT, @Reason NVARCHAR(200) = NULL)", entity.Signature);

        Assert.Equal(69, analysis.Relation(procedure, "table:sales.orderlines", RelationKinds.Reads).Line);
        var audit = analysis.Relation(procedure, "table:audit.orderevents", RelationKinds.Writes);
        Assert.Equal(73, audit.Line);
        Assert.Equal("insert", audit.Prop("operations"));
        Assert.Equal(76, analysis.Relation(procedure, "table:sales.orders", RelationKinds.Writes).Line);
        var call = analysis.Relation(procedure, "procedure:sales.usp_recalculatetotals", RelationKinds.Calls);
        Assert.Equal(78, call.Line);
        Assert.Equal(Certainty.Verified, call.Certainty);

        var targets = analysis.Relations.Where(r => r.FromKey == procedure).Select(r => r.ToKey).ToList();
        Assert.DoesNotContain(targets, k => k.Contains("openlines", StringComparison.Ordinal));
        Assert.DoesNotContain(targets, k => k.Contains("#lines", StringComparison.Ordinal));
        Assert.DoesNotContain(targets, k => k.Contains("sp_executesql", StringComparison.Ordinal));
        Assert.Equal(4, targets.Count);
    }

    [Fact]
    public async Task View_references_are_reads()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);
        const string view = "view:sales.vw_ordersummary";

        Assert.Equal(EntityKinds.View, analysis.Entity(view).Kind);
        Assert.Equal(
            [("table:sales.orders", 86), ("table:sales.customers", 87), ("table:sales.orderlines", 88)],
            analysis.RelationsFrom(view, RelationKinds.Reads).Select(r => (r.ToKey, r.Line)).ToArray());
        Assert.Empty(analysis.RelationsFrom(view, RelationKinds.Writes));
    }

    [Fact]
    public async Task Chunks_follow_statements_and_keep_preceding_comments()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer);

        Assert.NotNull(analysis.Chunks);
        Assert.Equal(
            [
                (1, 2, "SET"),
                (5, 11, "CREATE TABLE sales.Customers"),
                (14, 20, "CREATE TABLE sales.Orders"),
                (23, 30, "CREATE TABLE sales.OrderLines"),
                (33, 35, "ALTER TABLE sales.OrderLines"),
                (38, 38, "CREATE INDEX IX_Orders_CustomerId"),
                (41, 41, "CREATE INDEX UX_Customers_Email"),
                (44, 59, "CREATE TRIGGER sales.trg_OrderLines_Total"),
                (62, 80, "CREATE PROCEDURE sales.usp_CloseOrder"),
                (83, 88, "CREATE VIEW sales.vw_OrderSummary"),
            ],
            analysis.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)).ToArray());

        var lines = SqlScripts.SqlServer.ReplaceLineEndings("\n").Split('\n');
        var customers = analysis.Chunks![1];
        Assert.StartsWith("-- Customers who can place orders.", customers.Text, StringComparison.Ordinal);
        Assert.Equal(string.Join('\n', lines[4..11]), customers.Text);
    }

    [Fact]
    public async Task Documented_context_propagates_to_all_structural_facts()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.SqlServer, context: SqlTestSupport.Context(Certainty.Documented));

        Assert.NotEmpty(analysis.Entities);
        Assert.All(analysis.Entities, e => Assert.Equal(Certainty.Documented, e.Certainty));
        Assert.All(analysis.Relations, r => Assert.Equal(Certainty.Documented, r.Certainty));
    }

    [Fact]
    public async Task Unqualified_names_do_not_invent_a_schema_and_alter_table_adds_primary_key()
    {
        const string sql = """
            CREATE TABLE Orders (Id int NOT NULL, Code varchar(10) NOT NULL)
            CREATE TABLE Shipments (Id int NOT NULL PRIMARY KEY, OrderId int NOT NULL)
            ALTER TABLE Orders ADD CONSTRAINT PK_Orders PRIMARY KEY (Id)
            ALTER TABLE Shipments ADD FOREIGN KEY (OrderId) REFERENCES Orders
            """;
        var analysis = await SqlTestSupport.AnalyzeFileAsync(sql);

        Assert.Equal("scriptdom", analysis.Metadata["sql.parser"]);
        var orders = analysis.Entity("table:orders");
        Assert.Equal("Orders", orders.QualifiedName);
        Assert.Null(orders.Properties);
        Assert.DoesNotContain(analysis.Entities, e => e.Key.Contains("dbo", StringComparison.Ordinal));

        var pk = analysis.Entity("primary_key:orders.pk_orders");
        Assert.Equal("table:orders", pk.ContainerKey);
        Assert.Equal(3, pk.StartLine);
        Assert.Equal("true", analysis.Entity("column:orders.id").Prop("primaryKey"));
        Assert.Equal("false", analysis.Entity("column:orders.id").Prop("nullable"));
        Assert.Equal("primary_key:shipments.pk", analysis.Entity("primary_key:shipments.pk").Key);

        // REFERENCES without a column list resolves to the referenced table's primary key.
        var fk = analysis.Entity("foreign_key:shipments.fk_orderid");
        Assert.Equal("Id", fk.Prop("referencedColumns"));
        Assert.Equal(4, analysis.Relation("column:shipments.orderid", "column:orders.id", RelationKinds.ForeignKey).Line);
    }
}
