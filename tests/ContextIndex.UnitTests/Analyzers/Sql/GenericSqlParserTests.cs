// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Sql;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.UnitTests.Analyzers.Sql;

/// <summary>Exercises the generic parser directly (without ScriptDom) on syntax it must handle in fallback mode.</summary>
public sealed class GenericSqlParserTests
{
    private static DocumentAnalysis Generic(string sql, Certainty certainty = Certainty.Verified)
    {
        sql = sql.ReplaceLineEndings("\n");
        var builder = new SqlFactBuilder(certainty, 0);
        var diagnostics = new List<AnalysisDiagnostic>();
        GenericSqlParser.Analyze(sql, SqlTokenizer.Tokenize(sql), builder, diagnostics);
        Assert.Empty(diagnostics);
        var analysis = new DocumentAnalysis();
        builder.AppendTo(analysis);
        analysis.Deduplicate();
        return analysis;
    }

    [Fact]
    public void TSql_trigger_with_table_before_timing()
    {
        const string sql = """
            CREATE TRIGGER sales.trg_Audit ON sales.Orders
            AFTER INSERT, DELETE
            AS
            BEGIN
                INSERT INTO audit.Log (Id) SELECT i.Id FROM inserted i;
                DELETE x FROM sales.Pending x JOIN deleted d ON d.Id = x.Id;
                EXEC audit.usp_Notify @Kind = 'order';
            END
            """;
        var analysis = Generic(sql);
        const string trigger = "trigger:sales.trg_audit";

        Assert.Equal((1, 8), (analysis.Entity(trigger).StartLine, analysis.Entity(trigger).EndLine));
        var onTable = analysis.Relation(trigger, "table:sales.orders", RelationKinds.OnTable);
        Assert.Equal(("insert,delete", "after", Certainty.Verified), (onTable.Prop("events"), onTable.Prop("timing"), onTable.Certainty));

        var log = analysis.Relation(trigger, "table:audit.log", RelationKinds.Writes);
        Assert.Equal((5, Certainty.Inferred, "insert"), (log.Line, log.Certainty, log.Prop("operations")));
        var pending = analysis.Relation(trigger, "table:sales.pending", RelationKinds.Writes);
        Assert.Equal((6, "delete"), (pending.Line, pending.Prop("operations")));
        analysis.NoRelation(trigger, "table:sales.pending", RelationKinds.Reads);
        var call = analysis.Relation(trigger, "procedure:audit.usp_notify", RelationKinds.Calls);
        Assert.Equal((7, Certainty.Inferred), (call.Line, call.Certainty));
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey is "table:inserted" or "table:deleted");
    }

    [Fact]
    public void Oracle_style_trigger_with_update_of_columns()
    {
        const string sql = """
            CREATE OR REPLACE TRIGGER hr.emp_bi
            BEFORE INSERT OR UPDATE OF salary, grade ON hr.employees
            FOR EACH ROW
            BEGIN
              SELECT hr.emp_seq.NEXTVAL INTO :NEW.id FROM dual;
              UPDATE hr.audit_counts SET n = n + 1;
            END;
            """;
        var analysis = Generic(sql);
        const string trigger = "trigger:hr.emp_bi";

        var entity = analysis.Entity(trigger);
        Assert.Equal(("insert,update", "before", "row", "hr.employees"), (entity.Prop("events"), entity.Prop("timing"), entity.Prop("level"), entity.Prop("table")));
        Assert.Equal("BEFORE INSERT OR UPDATE ON hr.employees", entity.Signature);
        analysis.Relation(trigger, "table:hr.employees", RelationKinds.OnTable);
        Assert.Equal(6, analysis.Relation(trigger, "table:hr.audit_counts", RelationKinds.Writes).Line);
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey == "table:dual");
    }

    [Fact]
    public void TSql_procedure_without_parentheses_ctes_truncate_and_function_from()
    {
        const string sql = """
            CREATE PROCEDURE dbo.usp_Purge @Days int, @DryRun bit = 0
            AS
            BEGIN
                WITH old AS (SELECT Id FROM dbo.Events WHERE Created < DATEADD(day, -@Days, GETDATE()))
                DELETE FROM old;
                TRUNCATE TABLE dbo.EventCache;
                SELECT EXTRACT(YEAR FROM x.At) FROM dbo.Calendar x, dbo.Holidays AS h, dbo.Weekends;
            END
            """;
        var analysis = Generic(sql, Certainty.Documented);
        const string procedure = "procedure:dbo.usp_purge";

        var entity = analysis.Entity(procedure);
        Assert.Equal(("dbo.usp_Purge(@Days int, @DryRun bit = 0)", Certainty.Documented), (entity.Signature, entity.Certainty));
        Assert.Equal(
            [("table:dbo.events", 4), ("table:dbo.calendar", 7), ("table:dbo.holidays", 7), ("table:dbo.weekends", 7)],
            analysis.RelationsFrom(procedure, RelationKinds.Reads).Select(r => (r.ToKey, r.Line)).ToArray());
        var truncate = analysis.Relation(procedure, "table:dbo.eventcache", RelationKinds.Writes);
        Assert.Equal((6, Certainty.Inferred, "truncate"), (truncate.Line, truncate.Certainty, truncate.Prop("operations")));
        Assert.Single(analysis.RelationsFrom(procedure, RelationKinds.Writes));
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey is "table:old" or "table:x");
    }

    [Fact]
    public void Alter_table_adds_columns_and_unique_constraints()
    {
        const string sql = """
            CREATE TABLE inventory.items (id int PRIMARY KEY, code varchar(20));
            ALTER TABLE inventory.items ADD COLUMN IF NOT EXISTS weight numeric(8,3) NOT NULL DEFAULT 0, ADD CONSTRAINT items_code_uq UNIQUE (code);
            CREATE TABLE "Quoted Schema"."Item Tags" ("Item Id" int REFERENCES inventory.items, tag text);
            """;
        var analysis = Generic(sql);

        var weight = analysis.Entity("column:inventory.items.weight");
        Assert.Equal(("table:inventory.items", "numeric(8,3)", "0", "false", 2),
            (weight.ContainerKey, weight.Prop("dataType"), weight.Prop("default"), weight.Prop("nullable"), weight.StartLine));
        Assert.Equal("true", analysis.Entity("column:inventory.items.code").Prop("unique"));

        var tags = analysis.Entity("table:quoted schema.item tags");
        Assert.Equal(("Item Tags", "Quoted Schema.Item Tags", "Quoted Schema"), (tags.Name, tags.QualifiedName, tags.Prop("schema")));
        var fk = analysis.Entity("foreign_key:quoted schema.item tags.fk_item id");
        Assert.Equal("id", fk.Prop("referencedColumns"));
        analysis.Relation("column:quoted schema.item tags.item id", "column:inventory.items.id", RelationKinds.ForeignKey);
    }
}
