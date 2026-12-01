// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>
/// Knowledge schema version 4 of the shared knowledge tables: the indexes for entity name searches on large projects (project databases get
/// the same indexes from <c>PostgresKnowledgeSchema.V4</c>).
/// </summary>
public partial class _20261126172608_KnowledgeSchemaV4 : Migration
{
    // FROZEN: the exact SQL this migration runs (the knowledge schema's V4 step plus the version). Never edit it (MigrationHistoryTests
    // compares its hash); schema changes belong in a new migration or knowledge schema step (docs/UPGRADING.md).
    private const string FrozenV4 = """
        CREATE INDEX IF NOT EXISTS ix_kn_entities_name_rank ON kn_entities(name_lower, project_id) INCLUDE (kind, certainty);
        DO $$
        BEGIN
            CREATE EXTENSION IF NOT EXISTS pg_trgm;
            CREATE INDEX IF NOT EXISTS ix_kn_entities_name_trgm ON kn_entities USING gin (name_lower gin_trgm_ops);
        EXCEPTION WHEN OTHERS THEN
            RAISE NOTICE 'pg_trgm is not available (%): entity name searches scan the name index', SQLERRM;
        END $$;
        UPDATE kn_meta SET value = '4' WHERE key = 'schema_version' AND value = '3';
        """;
    private const string FrozenDropV4 = """
        DROP INDEX IF EXISTS ix_kn_entities_name_trgm;
        DROP INDEX IF EXISTS ix_kn_entities_name_rank;
        UPDATE kn_meta SET value = '3' WHERE key = 'schema_version' AND value = '4';
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FrozenV4);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FrozenDropV4);
    }
}
