// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class SearchQualityDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_search_quality_days",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Day = table.Column<int>(type: "INTEGER", nullable: false),
                Channel = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                Mode = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                Success = table.Column<bool>(type: "INTEGER", nullable: false),
                ZeroResults = table.Column<bool>(type: "INTEGER", nullable: false),
                LowConfidence = table.Column<bool>(type: "INTEGER", nullable: false),
                Degraded = table.Column<bool>(type: "INTEGER", nullable: false),
                Count = table.Column<long>(type: "INTEGER", nullable: false),
                Durations = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_search_quality_days", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_usage_events_query_text",
            table: "ci_usage_events",
            columns: new[] { "Operation", "Timestamp", "Channel", "Success", "ResultCount", "Detail" },
            filter: "\"Detail\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_ci_search_quality_days_Day_Channel_Mode_Success_ZeroResults_LowConfidence_Degraded",
            table: "ci_search_quality_days",
            columns: new[] { "Day", "Channel", "Mode", "Success", "ZeroResults", "LowConfidence", "Degraded" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_search_quality_days");

        migrationBuilder.DropIndex(
            name: "IX_ci_usage_events_query_text",
            table: "ci_usage_events");
    }
}
