// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261126221636_LargeFileLimits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "MaxFileSizeKb",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Reason",
            table: "ci_index_diagnostics",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "SizeBytes",
            table: "ci_index_diagnostics",
            type: "bigint",
            nullable: true);

        // Large files: a source folder that still has the old default of 2 MB never chose a limit; it inherits the project's or the server's
        // (256 MB by default) from now on. Larger files are no longer skipped silently.
        migrationBuilder.Sql("UPDATE ci_source_folders SET \"MaxFileSizeKb\" = 0 WHERE \"MaxFileSizeKb\" = 2048;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE ci_source_folders SET \"MaxFileSizeKb\" = 2048 WHERE \"MaxFileSizeKb\" = 0;");

        migrationBuilder.DropColumn(
            name: "MaxFileSizeKb",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "Reason",
            table: "ci_index_diagnostics");

        migrationBuilder.DropColumn(
            name: "SizeBytes",
            table: "ci_index_diagnostics");
    }
}
