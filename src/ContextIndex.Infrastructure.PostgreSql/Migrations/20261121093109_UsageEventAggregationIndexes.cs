// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class UsageEventAggregationIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ci_usage_events_Operation_Timestamp",
                table: "ci_usage_events");

            migrationBuilder.CreateIndex(
                name: "IX_ci_usage_events_channel_operation",
                table: "ci_usage_events",
                columns: new[] { "Channel", "Operation", "Timestamp", "ProjectId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_ci_usage_events_operation_duration",
                table: "ci_usage_events",
                columns: new[] { "Operation", "DurationMs", "Timestamp", "ProjectId", "UserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ci_usage_events_channel_operation",
                table: "ci_usage_events");

            migrationBuilder.DropIndex(
                name: "IX_ci_usage_events_operation_duration",
                table: "ci_usage_events");

            migrationBuilder.CreateIndex(
                name: "IX_ci_usage_events_Operation_Timestamp",
                table: "ci_usage_events",
                columns: new[] { "Operation", "Timestamp" });
        }
    }
}
