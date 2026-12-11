// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class MonitoringRollups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "P95",
                table: "ci_metric_samples",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ci_usage_events_search_quality",
                table: "ci_usage_events",
                columns: new[] { "Operation", "Timestamp", "Channel", "Mode", "Success", "ResultCount", "LowConfidence", "Degraded", "DurationMs" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ci_usage_events_search_quality",
                table: "ci_usage_events");

            migrationBuilder.DropColumn(
                name: "P95",
                table: "ci_metric_samples");
        }
    }
}
