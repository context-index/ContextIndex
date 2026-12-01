// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class IndexingPipeline : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "EmbeddingBatchSize",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "EmbeddingQueueDepth",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "EmbeddingSessionsPerDevice",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IndexingParseWorkers",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "EmbeddingsTotal",
            table: "ci_index_runs",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "FilesProcessed",
            table: "ci_index_runs",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "Phase",
            table: "ci_index_runs",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ProgressUpdatedAt",
            table: "ci_index_runs",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EmbeddingBatchSize",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "EmbeddingQueueDepth",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "EmbeddingSessionsPerDevice",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "IndexingParseWorkers",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "EmbeddingsTotal",
            table: "ci_index_runs");

        migrationBuilder.DropColumn(
            name: "FilesProcessed",
            table: "ci_index_runs");

        migrationBuilder.DropColumn(
            name: "Phase",
            table: "ci_index_runs");

        migrationBuilder.DropColumn(
            name: "ProgressUpdatedAt",
            table: "ci_index_runs");
    }
}
