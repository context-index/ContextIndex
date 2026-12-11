// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>Adds a nullable explicit target project to the shared knowledge tables.</summary>
[DbContext(typeof(ContextIndexDbContext))]
[Migration("20261202120001_KnowledgeSchemaV5")]
public sealed class _20261202120001_KnowledgeSchemaV5 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE kn_relations ADD COLUMN target_project_id text NULL;
        UPDATE kn_meta SET value = '5' WHERE key = 'schema_version' AND value = '4';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE kn_relations DROP COLUMN target_project_id;
        UPDATE kn_meta SET value = '4' WHERE key = 'schema_version' AND value = '5';
        """);
}
