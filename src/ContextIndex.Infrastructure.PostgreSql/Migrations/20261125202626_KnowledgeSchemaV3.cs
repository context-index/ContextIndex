// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>
/// Knowledge schema version 3 of the shared knowledge tables: the covering indexes of the project statistics (project databases get the
/// same indexes from <c>PostgresKnowledgeSchema.V3</c>).
/// </summary>
public partial class _20261125202626_KnowledgeSchemaV3 : Migration
{
    // FROZEN: the exact SQL this migration runs (the knowledge schema's V3 step plus the version). Never edit it (MigrationHistoryTests
    // compares its hash); schema changes belong in a new migration or knowledge schema step (docs/UPGRADING.md).
    private const string FrozenV3 = """
        CREATE INDEX IF NOT EXISTS ix_kn_documents_project_kind_stats ON kn_documents(project_id, kind) INCLUDE (size_bytes, indexed_at);
        CREATE INDEX IF NOT EXISTS ix_kn_relations_project_kind_certainty ON kn_relations(project_id, kind, certainty);
        UPDATE kn_meta SET value = '3' WHERE key = 'schema_version' AND value = '2';
        """;
    private const string FrozenDropV3 = """
        DROP INDEX IF EXISTS ix_kn_relations_project_kind_certainty;
        DROP INDEX IF EXISTS ix_kn_documents_project_kind_stats;
        UPDATE kn_meta SET value = '2' WHERE key = 'schema_version' AND value = '3';
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FrozenV3);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FrozenDropV3);
    }
}
