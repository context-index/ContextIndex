// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;

namespace ContextIndex.UnitTests.Analyzers.Sql;

public sealed class GenericDialectTests
{
    [Fact]
    public async Task PostgreSql_falls_back_with_an_info_diagnostic()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql);

        var info = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Equal("sql", info.AnalyzerId);
        Assert.Equal(5, info.Line);
        Assert.Contains("generic SQL parser", info.Message, StringComparison.Ordinal);
        Assert.Equal("billing.customers", analysis.Title);
        analysis.AssertNoPipelineFacts();
    }

    [Fact]
    public async Task PostgreSql_tables_columns_and_keys()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql);

        var customers = analysis.Entity("table:billing.customers");
        Assert.Equal((2, 7), (customers.StartLine, customers.EndLine));
        Assert.Equal("billing", customers.Prop("schema"));
        Assert.Equal(Certainty.Verified, customers.Certainty);

        var id = analysis.Entity("column:billing.customers.id");
        Assert.Equal("table:billing.customers", id.ContainerKey);
        Assert.Equal(3, id.StartLine);
        Assert.Equal("serial", id.Prop("dataType"));
        Assert.Equal("true", id.Prop("identity"));
        Assert.Equal("true", id.Prop("primaryKey"));
        Assert.Equal("serial NOT NULL", id.Signature);
        Assert.Equal(3, analysis.Entity("primary_key:billing.customers.pk").StartLine);

        Assert.Equal("text[]", analysis.Entity("column:billing.customers.tags").Prop("dataType"));
        Assert.Equal("'{}'::text[]", analysis.Entity("column:billing.customers.tags").Prop("default"));
        var createdAt = analysis.Entity("column:billing.customers.created_at");
        Assert.Equal("timestamp with time zone", createdAt.Prop("dataType"));
        Assert.Equal("now()", createdAt.Prop("default"));
        Assert.Equal("false", createdAt.Prop("nullable"));
        Assert.Equal("true", analysis.Entity("column:billing.customers.email").Prop("unique"));

        Assert.Equal("numeric(12,2)", analysis.Entity("column:billing.invoices.amount").Prop("dataType"));
        Assert.Equal("'open'::character varying", analysis.Entity("column:billing.invoices.status").Prop("default"));
        Assert.Equal("true", analysis.Entity("column:billing.invoices.id").Prop("primaryKey"));
        var named = analysis.Entity("primary_key:billing.invoices.invoices_pkey");
        Assert.Equal((14, "table:billing.invoices", "id"), (named.StartLine, named.ContainerKey, named.Prop("columns")));
        Assert.Equal("invoice_id, position", analysis.Entity("primary_key:billing.invoice_items.pk").Prop("columns"));
    }

    [Fact]
    public async Task PostgreSql_foreign_keys_with_referential_actions()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql);

        var inline = analysis.Entity("foreign_key:billing.invoices.fk_customer_id");
        Assert.Equal("table:billing.invoices", inline.ContainerKey);
        Assert.Equal(11, inline.StartLine);
        Assert.Equal("cascade", inline.Prop("onDelete"));
        Assert.Equal("billing.customers", inline.Prop("referencedTable"));
        Assert.Equal(11, analysis.Relation("table:billing.invoices", "table:billing.customers", RelationKinds.ForeignKey).Line);
        analysis.Relation("column:billing.invoices.customer_id", "column:billing.customers.id", RelationKinds.ForeignKey);

        var tableLevel = analysis.Entity("foreign_key:billing.invoice_items.invoice_items_invoice_fk");
        Assert.Equal(22, tableLevel.StartLine);
        Assert.Equal("cascade", tableLevel.Prop("onDelete"));
        Assert.Equal("no action", tableLevel.Prop("onUpdate"));
        Assert.Equal(22, analysis.Relation("column:billing.invoice_items.invoice_id", "column:billing.invoices.id", RelationKinds.ForeignKey).Line);
    }

    [Fact]
    public async Task PostgreSql_indexes()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql);

        var index = analysis.Entity("index:billing.invoices.ix_invoices_customer");
        Assert.Equal((26, "table:billing.invoices"), (index.StartLine, index.ContainerKey));
        Assert.Equal("customer_id", index.Prop("columns"));
        Assert.Equal("btree", index.Prop("method"));
        Assert.Equal("false", index.Prop("unique"));
        analysis.Relation(index.Key, "table:billing.invoices", RelationKinds.OnTable);

        var expression = analysis.Entity("index:billing.customers.ux_customers_email");
        Assert.Equal(27, expression.StartLine);
        Assert.Equal("true", expression.Prop("unique"));
        Assert.Equal("lower(email)", expression.Prop("columns"));
    }

    [Fact]
    public async Task PostgreSql_function_trigger_and_materialized_view()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql);
        const string function = "sql_function:billing.fn_invoice_audit";
        const string trigger = "trigger:trg_invoices_audit";
        const string view = "view:billing.customer_totals";

        var fn = analysis.Entity(function);
        Assert.Equal(EntityKinds.SqlFunction, fn.Kind);
        Assert.Equal((29, 40), (fn.StartLine, fn.EndLine));
        Assert.Equal("plpgsql", fn.Prop("language"));
        Assert.Equal("trigger", fn.Prop("returns"));
        Assert.Equal("billing.fn_invoice_audit() RETURNS trigger", fn.Signature);

        // Dollar-quoted body: keyword scanning, inferred; SELECT ... INTO v_count is a variable, not a table.
        var reads = analysis.Relation(function, "table:billing.invoice_items", RelationKinds.Reads);
        Assert.Equal((34, Certainty.Inferred), (reads.Line, reads.Certainty));
        var writes = analysis.Relation(function, "table:billing.audit_log", RelationKinds.Writes);
        Assert.Equal((35, Certainty.Inferred, "insert"), (writes.Line, writes.Certainty, writes.Prop("operations")));
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey.Contains("v_count", StringComparison.Ordinal));

        var trg = analysis.Entity(trigger);
        Assert.Equal((42, 44), (trg.StartLine, trg.EndLine));
        Assert.Equal("row", trg.Prop("level"));
        var onTable = analysis.Relation(trigger, "table:billing.invoices", RelationKinds.OnTable);
        Assert.Equal(("insert,update", "after", Certainty.Verified), (onTable.Prop("events"), onTable.Prop("timing"), onTable.Certainty));
        var calls = analysis.Relation(trigger, function, RelationKinds.Calls);
        Assert.Equal((44, Certainty.Verified), (calls.Line, calls.Certainty));

        Assert.Equal("true", analysis.Entity(view).Prop("materialized"));
        Assert.Equal(
            [("table:billing.invoices", 48), ("table:billing.customers", 51)],
            analysis.RelationsFrom(view, RelationKinds.Reads).Select(r => (r.ToKey, r.Line)).ToArray());
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey == "table:totals");
    }

    [Fact]
    public async Task PostgreSql_chunks_one_per_statement()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql);

        Assert.Equal(
            [
                (1, 7, "CREATE TABLE billing.customers"),
                (9, 15, "CREATE TABLE billing.invoices"),
                (17, 24, "CREATE TABLE billing.invoice_items"),
                (26, 27, "CREATE INDEX ix_invoices_customer"),
                (29, 40, "CREATE FUNCTION billing.fn_invoice_audit"),
                (42, 44, "CREATE TRIGGER trg_invoices_audit"),
                (46, 52, "CREATE MATERIALIZED VIEW billing.customer_totals"),
            ],
            analysis.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)).ToArray());
    }

    [Fact]
    public async Task PgDump_style_alter_table_only_adds_keys()
    {
        const string sql = """
            CREATE TABLE public.accounts (
                id integer NOT NULL,
                owner_id integer
            );

            ALTER TABLE ONLY public.accounts
                ADD CONSTRAINT accounts_pkey PRIMARY KEY (id);

            ALTER TABLE ONLY public.accounts
                ADD CONSTRAINT accounts_owner_fk FOREIGN KEY (owner_id) REFERENCES public.users(id) ON DELETE SET NULL;
            """;
        var analysis = await SqlTestSupport.AnalyzeFileAsync(sql);

        var pk = analysis.Entity("primary_key:public.accounts.accounts_pkey");
        Assert.Equal((7, "table:public.accounts", "id"), (pk.StartLine, pk.ContainerKey, pk.Prop("columns")));
        Assert.Equal("true", analysis.Entity("column:public.accounts.id").Prop("primaryKey"));
        var fk = analysis.Entity("foreign_key:public.accounts.accounts_owner_fk");
        Assert.Equal((10, "set null"), (fk.StartLine, fk.Prop("onDelete")));
        Assert.Equal(10, analysis.Relation("table:public.accounts", "table:public.users", RelationKinds.ForeignKey).Line);
        analysis.Relation("column:public.accounts.owner_id", "column:public.users.id", RelationKinds.ForeignKey);
    }

    [Fact]
    public async Task Sqlite_autoincrement_and_trigger_body()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.Sqlite);

        var id = analysis.Entity("column:notes.id");
        Assert.Equal(("INTEGER", "true", "true", 3), (id.Prop("dataType"), id.Prop("identity"), id.Prop("primaryKey"), id.StartLine));
        var fk = analysis.Entity("foreign_key:notes.fk_folder_id");
        Assert.Equal(("set null", "id", 6), (fk.Prop("onDelete"), fk.Prop("referencedColumns"), fk.StartLine));
        analysis.Relation("column:notes.folder_id", "column:folders.id", RelationKinds.ForeignKey);
        Assert.Equal("CURRENT_TIMESTAMP", analysis.Entity("column:notes.updated_at").Prop("default"));
        Assert.Equal("table:notes", analysis.Entity("index:notes.idx_notes_folder").ContainerKey);

        const string trigger = "trigger:notes_touch";
        Assert.Equal((17, 22), (analysis.Entity(trigger).StartLine, analysis.Entity(trigger).EndLine));
        var onTable = analysis.Relation(trigger, "table:notes", RelationKinds.OnTable);
        Assert.Equal(("update", "after"), (onTable.Prop("events"), onTable.Prop("timing")));
        var update = analysis.Relation(trigger, "table:folders", RelationKinds.Writes);
        Assert.Equal((20, Certainty.Inferred, "update"), (update.Line, update.Certainty, update.Prop("operations")));
        var insert = analysis.Relation(trigger, "table:note_history", RelationKinds.Writes);
        Assert.Equal((21, Certainty.Inferred), (insert.Line, insert.Certainty));

        Assert.Equal(
            [("table:notes", 26), ("table:folders", 26)],
            analysis.RelationsFrom("view:recent_notes", RelationKinds.Reads).Select(r => (r.ToKey, r.Line)).ToArray());
        Assert.Equal(
            [(1, 8), (10, 13), (15, 15), (17, 22), (24, 27)],
            analysis.Chunks!.Select(c => (c.StartLine, c.EndLine)).ToArray());
    }

    [Fact]
    public async Task MySql_backticks_auto_increment_inline_keys_and_delimiter_procedure()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.MySql);

        Assert.Equal("generic", analysis.Metadata["sql.parser"]);
        Assert.Equal("shop.products", analysis.Title);
        var id = analysis.Entity("column:shop.products.id");
        Assert.Equal(("INT UNSIGNED", "true", "true", "false"), (id.Prop("dataType"), id.Prop("identity"), id.Prop("primaryKey"), id.Prop("nullable")));
        Assert.Equal(6, analysis.Entity("primary_key:shop.products.pk").StartLine);

        var sku = analysis.Entity("column:shop.products.sku");
        Assert.Equal(("Stock keeping unit", "true"), (sku.Description, sku.Prop("unique")));
        Assert.Equal("CURRENT_TIMESTAMP", analysis.Entity("column:shop.products.updated_at").Prop("default"));

        var index = analysis.Entity("index:shop.products.idx_products_price");
        Assert.Equal((8, "table:shop.products", "price"), (index.StartLine, index.ContainerKey, index.Prop("columns")));

        var fk = analysis.Entity("foreign_key:shop.stock.fk_stock_product");
        Assert.Equal((14, "cascade", "shop.products"), (fk.StartLine, fk.Prop("onDelete"), fk.Prop("referencedTable")));
        analysis.Relation("column:shop.stock.product_id", "column:shop.products.id", RelationKinds.ForeignKey);

        const string procedure = "procedure:shop.restock";
        var proc = analysis.Entity(procedure);
        Assert.Equal((18, 25, "shop.restock(IN p_id INT, IN p_qty INT)"), (proc.StartLine, proc.EndLine, proc.Signature));
        var writes = analysis.Relation(procedure, "table:shop.stock", RelationKinds.Writes);
        Assert.Equal((20, Certainty.Inferred, "update,insert"), (writes.Line, writes.Certainty, writes.Prop("operations")));
        var call = analysis.Relation(procedure, "procedure:shop.log_restock", RelationKinds.Calls);
        Assert.Equal((24, Certainty.Inferred), (call.Line, call.Certainty));

        Assert.Equal(
            [(1, 9, "CREATE TABLE shop.products"), (11, 15, "CREATE TABLE shop.stock"), (18, 25, "CREATE PROCEDURE shop.restock")],
            analysis.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)).ToArray());
    }

    [Fact]
    public async Task Mixed_TSql_keeps_structural_facts_for_statements_ScriptDom_can_parse()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.MixedTSql);

        Assert.Equal("scriptdom+generic", analysis.Metadata["sql.parser"]);
        var info = Assert.Single(analysis.Diagnostics);
        Assert.Equal((DiagnosticSeverity.Info, 3), (info.Severity, info.Line));
        Assert.Equal("true", analysis.Entity("column:dbo.broken.id").Prop("identity"));

        const string procedure = "procedure:dbo.usp_touch";
        var writes = analysis.Relation(procedure, "table:dbo.accounts", RelationKinds.Writes);
        Assert.Equal((8, Certainty.Verified), (writes.Line, writes.Certainty));
        analysis.NoRelation(procedure, "table:dbo.accounts", RelationKinds.Reads);
        var reads = analysis.Relation(procedure, "table:dbo.ledger", RelationKinds.Reads);
        Assert.Equal((9, Certainty.Verified), (reads.Line, reads.Certainty));
    }

    [Fact]
    public async Task Documented_context_keeps_body_references_inferred()
    {
        var analysis = await SqlTestSupport.AnalyzeFileAsync(SqlScripts.PostgreSql, context: SqlTestSupport.Context(Certainty.Documented));

        Assert.Equal(Certainty.Documented, analysis.Entity("table:billing.invoices").Certainty);
        Assert.Equal(Certainty.Documented, analysis.Entity("sql_function:billing.fn_invoice_audit").Certainty);
        Assert.Equal(Certainty.Documented,
            analysis.Relation("table:billing.invoices", "table:billing.customers", RelationKinds.ForeignKey).Certainty);
        Assert.Equal(Certainty.Documented,
            analysis.Relation("trigger:trg_invoices_audit", "sql_function:billing.fn_invoice_audit", RelationKinds.Calls).Certainty);
        Assert.Equal(Certainty.Inferred,
            analysis.Relation("sql_function:billing.fn_invoice_audit", "table:billing.audit_log", RelationKinds.Writes).Certainty);
        Assert.All(analysis.Relations.Where(r => r.Kind is RelationKinds.Reads or RelationKinds.Writes),
            r => Assert.Equal(Certainty.Inferred, r.Certainty));
    }
}
