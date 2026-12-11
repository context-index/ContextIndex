// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261127234347_UsageSentReportHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_usage_sent_reports",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                BatchId = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                Schema = table.Column<int>(type: "integer", nullable: false),
                Buckets = table.Column<int>(type: "integer", nullable: false),
                Payload = table.Column<string>(type: "text", nullable: false),
                PayloadBytes = table.Column<int>(type: "integer", nullable: false),
                Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                StatusCode = table.Column<int>(type: "integer", nullable: false),
                Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Duplicate = table.Column<bool>(type: "boolean", nullable: false),
                Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_usage_sent_reports", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_usage_sent_reports_SentAt",
            table: "ci_usage_sent_reports",
            column: "SentAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_usage_sent_reports");
    }
}
