// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace ContextIndex.Analyzers.Sql;

/// <summary>A top-level statement's line range and chunk heading (lines local to the parsed text).</summary>
internal sealed record SqlStatementSpan(int StartLine, int EndLine, string? Heading, bool StartsNewChunk);

/// <summary>Extracts DDL facts and routine body references from a T-SQL script parsed by ScriptDom.</summary>
internal sealed class ScriptDomSqlExtractor
{
    private readonly string sql;
    private readonly SqlFactBuilder builder;

    private ScriptDomSqlExtractor(string sql, SqlFactBuilder builder)
    {
        this.sql = sql;
        this.builder = builder;
    }

    /// <summary>Parses with the newest available T-SQL grammar (quoted identifiers on).</summary>
    public static (TSqlScript? Script, IList<ParseError> Errors) Parse(string sql)
    {
        var parser = new TSql180Parser(initialQuotedIdentifiers: true);
        using var reader = new StringReader(sql);
        var fragment = parser.Parse(reader, out var errors);
        return (fragment as TSqlScript, errors ?? []);
    }

    public static void Extract(TSqlScript script, string sql, SqlFactBuilder builder, List<SqlStatementSpan>? spans)
    {
        var extractor = new ScriptDomSqlExtractor(sql, builder);
        foreach (var batch in script.Batches)
        {
            foreach (var statement in batch.Statements)
            {
                extractor.HandleStatement(statement);
                spans?.Add(extractor.SpanOf(statement));
            }
        }
    }

    private SqlStatementSpan SpanOf(TSqlStatement statement)
    {
        var described = DefinitionWithin(statement) ?? statement;
        var heading = SqlStatementDescriber.Describe(SqlTokenizer.Tokenize(sql, described.StartOffset, described.StartOffset + described.FragmentLength, described.StartLine));
        return new SqlStatementSpan(statement.StartLine, EndLine(statement), heading, SqlScriptAnalyzer.StartsNewChunk(heading));
    }

    /// <summary>For IF/BEGIN…END/TRY wrappers, the first object definition inside (used for the chunk heading).</summary>
    private static TSqlStatement? DefinitionWithin(TSqlStatement statement) => statement switch
    {
        IfStatement s => DefinitionWithin(s.ThenStatement) ?? (s.ElseStatement is null ? null : DefinitionWithin(s.ElseStatement)),
        BeginEndBlockStatement s => s.StatementList?.Statements.Select(DefinitionWithin).FirstOrDefault(d => d is not null),
        TryCatchStatement s => s.TryStatements?.Statements.Select(DefinitionWithin).FirstOrDefault(d => d is not null),
        CreateTableStatement or AlterTableStatement or CreateIndexStatement or TriggerStatementBody or ProcedureStatementBody
            or FunctionStatementBody or ViewStatementBody or SequenceStatement => statement,
        _ => null,
    };

    private void HandleStatement(TSqlStatement? statement)
    {
        switch (statement)
        {
            case CreateTableStatement s: HandleCreateTable(s); break;
            case AlterTableAddTableElementStatement s: HandleAlterTableAdd(s); break;
            case CreateIndexStatement s: HandleCreateIndex(s); break;
            case TriggerStatementBody s: HandleTrigger(s); break;
            case ProcedureStatementBody s: HandleProcedure(s); break;
            case FunctionStatementBody s: HandleFunction(s); break;
            case ViewStatementBody s: HandleView(s); break;
            case CreateSequenceStatement s:
                if (NameOf(s.Name) is { } sequence) builder.AddSequence(sequence, s.StartLine, EndLine(s));
                break;
            case IfStatement s:
                HandleStatement(s.ThenStatement);
                HandleStatement(s.ElseStatement);
                break;
            case BeginEndBlockStatement s:
                foreach (var inner in s.StatementList?.Statements ?? []) HandleStatement(inner);
                break;
            case TryCatchStatement s:
                foreach (var inner in s.TryStatements?.Statements ?? []) HandleStatement(inner);
                break;
        }
    }

    // ---------------------------------------------------------------- tables

    private void HandleCreateTable(CreateTableStatement s)
    {
        var table = NameOf(s.SchemaObjectName);
        if (table is null || table.IsTemporary) return;
        builder.AddTable(table, s.StartLine, EndLine(s));
        if (s.Definition is not null) HandleTableDefinition(table, s.Definition);
    }

    private void HandleAlterTableAdd(AlterTableAddTableElementStatement s)
    {
        var table = NameOf(s.SchemaObjectName);
        if (table is null || table.IsTemporary || s.Definition is null) return;
        HandleTableDefinition(table, s.Definition);
    }

    private void HandleTableDefinition(SqlObjectName table, TableDefinition definition)
    {
        foreach (var column in definition.ColumnDefinitions) HandleColumn(table, column);

        foreach (var constraint in definition.TableConstraints)
        {
            switch (constraint)
            {
                case UniqueConstraintDefinition u:
                    var columns = u.Columns.Select(ColumnName).OfType<string>().ToList();
                    if (u.IsPrimaryKey) builder.AddPrimaryKey(table, u.ConstraintIdentifier?.Value, columns, u.StartLine, u.Clustered);
                    else builder.AddUnique(table, columns);
                    break;
                case ForeignKeyConstraintDefinition f:
                    AddForeignKey(table, f, f.Columns.Select(c => c.Value).ToList());
                    break;
                case DefaultConstraintDefinition d when d.Column is not null:
                    if (builder.FindColumn(table, d.Column.Value) is { } target) target.Default ??= ExpressionText(d.Expression);
                    break;
            }
        }

        foreach (var index in definition.Indexes)
        {
            if (index.Name is null) continue;
            builder.AddIndex(table, index.Name.Value, index.Columns.Select(ColumnName).OfType<string>().ToList(), index.Unique,
                ClusteredOf(index.IndexType), index.StartLine, EndLine(index),
                index.IncludeColumns.Select(c => c.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value).OfType<string>().ToList(),
                filter: index.FilterPredicate is null ? null : Text(index.FilterPredicate));
        }
    }

    private void HandleColumn(SqlObjectName table, ColumnDefinition column)
    {
        var fact = new SqlColumnFact { Name = column.ColumnIdentifier.Value, Line = column.StartLine };
        builder.AddColumn(table, fact);
        if (column.DataType is not null) fact.DataType = Text(column.DataType);
        if (column.ComputedColumnExpression is not null) fact.Computed = ExpressionText(column.ComputedColumnExpression);
        if (column.IdentityOptions is not null) fact.Identity = true;
        if (column.DefaultConstraint is not null) fact.Default = ExpressionText(column.DefaultConstraint.Expression);

        foreach (var constraint in column.Constraints)
        {
            switch (constraint)
            {
                case NullableConstraintDefinition n:
                    fact.Nullable = n.Nullable;
                    break;
                case UniqueConstraintDefinition u when u.IsPrimaryKey:
                    builder.AddPrimaryKey(table, u.ConstraintIdentifier?.Value, [fact.Name], u.StartLine, u.Clustered);
                    break;
                case UniqueConstraintDefinition:
                    fact.Unique = true;
                    break;
                case ForeignKeyConstraintDefinition f:
                    AddForeignKey(table, f, f.Columns.Count > 0 ? f.Columns.Select(c => c.Value).ToList() : [fact.Name]);
                    break;
                case DefaultConstraintDefinition d:
                    fact.Default ??= ExpressionText(d.Expression);
                    break;
            }
        }

        if (column.Index is { Name: not null } inline)
        {
            builder.AddIndex(table, inline.Name.Value, [fact.Name], inline.Unique, ClusteredOf(inline.IndexType), inline.StartLine, EndLine(inline));
        }
    }

    private void AddForeignKey(SqlObjectName table, ForeignKeyConstraintDefinition f, IReadOnlyList<string> columns)
    {
        var referenced = NameOf(f.ReferenceTableName);
        if (referenced is null) return;
        builder.AddForeignKey(table, f.ConstraintIdentifier?.Value, columns, referenced,
            f.ReferencedTableColumns.Select(c => c.Value).ToList(), ActionOf(f.DeleteAction), ActionOf(f.UpdateAction), f.StartLine);
    }

    private void HandleCreateIndex(CreateIndexStatement s)
    {
        var table = NameOf(s.OnName);
        if (table is null || table.IsTemporary || s.Name is null) return;
        builder.AddIndex(table, s.Name.Value, s.Columns.Select(ColumnName).OfType<string>().ToList(), s.Unique, s.Clustered,
            s.StartLine, EndLine(s),
            s.IncludeColumns.Select(c => c.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value).OfType<string>().ToList(),
            filter: s.FilterPredicate is null ? null : Text(s.FilterPredicate));
    }

    // ---------------------------------------------------------------- triggers, routines, views

    private void HandleTrigger(TriggerStatementBody s)
    {
        var name = NameOf(s.Name);
        if (name is null) return;
        var table = s.TriggerObject is { TriggerScope: TriggerScope.Normal } target ? NameOf(target.Name) : null;
        var events = s.TriggerActions
            .Select(a => a.TriggerActionType switch
            {
                TriggerActionType.Insert => "insert",
                TriggerActionType.Update => "update",
                TriggerActionType.Delete => "delete",
                _ => null,
            })
            .OfType<string>().Distinct().ToList();
        var timing = s.TriggerType switch
        {
            TriggerType.After => "after",
            TriggerType.InsteadOf => "instead of",
            TriggerType.For => "for",
            _ => null,
        };
        var key = builder.AddTrigger(name, table, events, timing, s.StartLine, EndLine(s));
        if (s.StatementList is not null) AddBodyReferences(key, s.StatementList);
    }

    private void HandleProcedure(ProcedureStatementBody s)
    {
        var name = NameOf(s.ProcedureReference?.Name);
        if (name is null) return;
        var signature = name.Display + "(" + string.Join(", ", s.Parameters.Select(Text)) + ")";
        var key = builder.AddRoutine(EntityKinds.Procedure, name, s.StartLine, EndLine(s), signature);
        if (s.StatementList is not null) AddBodyReferences(key, s.StatementList);
    }

    private void HandleFunction(FunctionStatementBody s)
    {
        var name = NameOf(s.Name);
        if (name is null) return;
        var returns = s.ReturnType switch
        {
            ScalarFunctionReturnType scalar => Text(scalar.DataType),
            TableValuedFunctionReturnType or SelectFunctionReturnType => "TABLE",
            _ => null,
        };
        var signature = name.Display + "(" + string.Join(", ", s.Parameters.Select(Text)) + ")" + (returns is null ? "" : " RETURNS " + returns);
        var key = builder.AddRoutine(EntityKinds.SqlFunction, name, s.StartLine, EndLine(s), signature, ("returns", returns));
        if (s.ReturnType is SelectFunctionReturnType select) AddBodyReferences(key, select.SelectStatement);
        if (s.StatementList is not null) AddBodyReferences(key, s.StatementList);
    }

    private void HandleView(ViewStatementBody s)
    {
        var name = NameOf(s.SchemaObjectName);
        if (name is null) return;
        var key = builder.AddRoutine(EntityKinds.View, name, s.StartLine, EndLine(s), null, ("materialized", s.IsMaterialized ? "true" : null));
        if (s.SelectStatement is not null) AddBodyReferences(key, s.SelectStatement);
    }

    private void AddBodyReferences(string fromKey, TSqlFragment body)
    {
        var visitor = new BodyVisitor();
        body.Accept(visitor);

        bool Excluded(SqlObjectName name) => name.Parts.Count == 1
            && (visitor.CteNames.Contains(name.BaseName) || name.BaseName.Equals("inserted", StringComparison.OrdinalIgnoreCase)
                || name.BaseName.Equals("deleted", StringComparison.OrdinalIgnoreCase));

        foreach (var reference in visitor.Named)
        {
            if (visitor.Targets.Contains(reference) || NameOf(reference.SchemaObject) is not { } name || Excluded(name)) continue;
            builder.AddReference(fromKey, RelationKinds.Reads, EntityKinds.Table, name, reference.StartLine, builder.Structural);
        }
        foreach (var (target, line, operation) in visitor.Writes)
        {
            if (NameOf(target) is not { } name || Excluded(name)) continue;
            builder.AddReference(fromKey, RelationKinds.Writes, EntityKinds.Table, name, line, builder.Structural, operation);
        }
        foreach (var (target, line) in visitor.ProcedureCalls)
        {
            if (NameOf(target) is not { } name || SqlSystemObjects.IsSystemProcedure(name)) continue;
            builder.AddReference(fromKey, RelationKinds.Calls, EntityKinds.Procedure, name, line, builder.Structural);
        }
        foreach (var (name, line) in visitor.FunctionCalls)
        {
            if (SqlSystemObjects.IsBuiltInTableFunction(name)) continue;
            builder.AddReference(fromKey, RelationKinds.Calls, EntityKinds.SqlFunction, name, line, builder.Structural);
        }
    }

    private sealed class BodyVisitor : TSqlFragmentVisitor
    {
        public List<NamedTableReference> Named { get; } = [];
        public HashSet<TSqlFragment> Targets { get; } = new(ReferenceEqualityComparer.Instance);
        public List<(SchemaObjectName Name, int Line, string Operation)> Writes { get; } = [];
        public HashSet<string> CteNames { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(SchemaObjectName Name, int Line)> ProcedureCalls { get; } = [];
        public List<(SqlObjectName Name, int Line)> FunctionCalls { get; } = [];

        public override void Visit(NamedTableReference node) => Named.Add(node);

        public override void Visit(CommonTableExpression node)
        {
            if (node.ExpressionName?.Value is { } name) CteNames.Add(name);
        }

        public override void Visit(InsertSpecification node) => AddTarget(node.Target, null, "insert");

        public override void Visit(UpdateSpecification node) => AddTarget(node.Target, node.FromClause, "update");

        public override void Visit(DeleteSpecification node) => AddTarget(node.Target, node.FromClause, "delete");

        public override void Visit(MergeSpecification node) => AddTarget(node.Target, null, "merge");

        public override void Visit(OutputIntoClause node) => AddTarget(node.IntoTable, null, "insert");

        public override void Visit(SelectStatement node)
        {
            if (node.Into is not null) Writes.Add((node.Into, node.Into.StartLine, "select into"));
        }

        public override void Visit(TruncateTableStatement node)
        {
            if (node.TableName is not null) Writes.Add((node.TableName, node.TableName.StartLine, "truncate"));
        }

        public override void Visit(ExecuteSpecification node)
        {
            if (node.ExecutableEntity is ExecutableProcedureReference { ProcedureReference.ProcedureReference.Name: { } name })
                ProcedureCalls.Add((name, name.StartLine));
        }

        public override void Visit(SchemaObjectFunctionTableReference node)
        {
            if (NameOf(node.SchemaObject) is { } name) FunctionCalls.Add((name, node.StartLine));
        }

        public override void Visit(FunctionCall node)
        {
            if (node.CallTarget is MultiPartIdentifierCallTarget { MultiPartIdentifier: { Count: 1 } schema }
                && node.FunctionName?.Value is { } function && !SqlSystemObjects.IsTypeMethod(function))
            {
                FunctionCalls.Add((new SqlObjectName([schema.Identifiers[0].Value, function]), node.StartLine));
            }
        }

        private void AddTarget(TableReference? target, FromClause? from, string operation)
        {
            if (target is not NamedTableReference named || named.SchemaObject is null) return;
            Targets.Add(named);
            var name = named.SchemaObject;
            if (name.Identifiers.Count == 1 && from is not null)
            {
                var collector = new NamedCollector();
                from.Accept(collector);
                var aliased = collector.Named.FirstOrDefault(r =>
                    !ReferenceEquals(r, named) && string.Equals(r.Alias?.Value, name.BaseIdentifier.Value, StringComparison.OrdinalIgnoreCase));
                if (aliased?.SchemaObject is not null)
                {
                    Targets.Add(aliased);
                    name = aliased.SchemaObject;
                }
            }
            Writes.Add((name, named.StartLine, operation));
        }
    }

    private sealed class NamedCollector : TSqlFragmentVisitor
    {
        public List<NamedTableReference> Named { get; } = [];

        public override void Visit(NamedTableReference node) => Named.Add(node);
    }

    // ---------------------------------------------------------------- helpers

    private static SqlObjectName? NameOf(MultiPartIdentifier? name) =>
        name is null ? null : SqlObjectName.Create(name.Identifiers.Select(i => i?.Value));

    private static string? ColumnName(ColumnWithSortOrder column) => column.Column?.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value;

    private static bool? ClusteredOf(IndexType? type) => type?.IndexTypeKind switch
    {
        IndexTypeKind.Clustered or IndexTypeKind.ClusteredColumnStore => true,
        IndexTypeKind.NonClustered or IndexTypeKind.NonClusteredHash or IndexTypeKind.NonClusteredColumnStore => false,
        _ => null,
    };

    private static string? ActionOf(DeleteUpdateAction action) => action switch
    {
        DeleteUpdateAction.Cascade => "cascade",
        DeleteUpdateAction.SetNull => "set null",
        DeleteUpdateAction.SetDefault => "set default",
        DeleteUpdateAction.NoAction => "no action",
        _ => null,
    };

    private static string? ExpressionText(TSqlFragment? expression) =>
        expression is null ? null : SqlText.StripEnclosingParentheses(Text(expression));

    /// <summary>Compact source text of a fragment from its tokens (comments dropped, quoted identifiers unquoted).</summary>
    private static string Text(TSqlFragment fragment)
    {
        var stream = fragment.ScriptTokenStream;
        if (stream is null || fragment.FirstTokenIndex < 0 || fragment.LastTokenIndex < fragment.FirstTokenIndex) return "";
        var parts = new List<string>();
        for (var i = fragment.FirstTokenIndex; i <= fragment.LastTokenIndex && i < stream.Count; i++)
        {
            var token = stream[i];
            switch (token.TokenType)
            {
                case TSqlTokenType.WhiteSpace:
                case TSqlTokenType.SingleLineComment:
                case TSqlTokenType.MultilineComment:
                    continue;
                case TSqlTokenType.QuotedIdentifier when token.Text.Length >= 2:
                    parts.Add(token.Text[1..^1]);
                    break;
                default:
                    parts.Add(token.Text);
                    break;
            }
        }
        return SqlText.Join(parts);
    }

    /// <summary>1-based line of the fragment's last character.</summary>
    private static int EndLine(TSqlFragment fragment)
    {
        var stream = fragment.ScriptTokenStream;
        if (stream is not null && fragment.LastTokenIndex >= 0 && fragment.LastTokenIndex < stream.Count)
        {
            var token = stream[fragment.LastTokenIndex];
            var newLines = token.Text?.Count(ch => ch == '\n') ?? 0;
            return token.Line + newLines;
        }
        return fragment.StartLine;
    }
}
