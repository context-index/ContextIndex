// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class UsageBuckets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_usage_buckets",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Sequence = table.Column<long>(type: "INTEGER", nullable: false),
                HourStart = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Counters = table.Column<string>(type: "TEXT", nullable: false),
                PreviousHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Hash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Mac = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                BatchId = table.Column<string>(type: "TEXT", maxLength: 36, nullable: true),
                SentAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_usage_buckets", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_usage_buckets_SentAt_Sequence",
            table: "ci_usage_buckets",
            columns: new[] { "SentAt", "Sequence" });

        migrationBuilder.CreateIndex(
            name: "IX_ci_usage_buckets_Sequence",
            table: "ci_usage_buckets",
            column: "Sequence",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_usage_buckets");
    }
}
