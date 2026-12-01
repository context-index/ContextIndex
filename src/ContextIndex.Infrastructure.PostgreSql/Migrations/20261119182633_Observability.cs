// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Observability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Degraded",
                table: "ci_usage_events",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "LowConfidence",
                table: "ci_usage_events",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Mode",
                table: "ci_usage_events",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BytesRead",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CorpusMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CpuTimeMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "EmbedMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "LinkMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "ParseMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "PeakWorkingSetBytes",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "ReadMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "ScanMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "StoreMs",
                table: "ci_index_runs",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "ci_metric_samples",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Metric = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ResolutionMinutes = table.Column<int>(type: "integer", nullable: false),
                    BucketStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Instance = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    Sum = table.Column<double>(type: "double precision", nullable: false),
                    Min = table.Column<double>(type: "double precision", nullable: false),
                    Max = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_metric_samples", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ci_notifications",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Occurrences = table.Column<int>(type: "integer", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_notifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ci_reference_queries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Query = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: true),
                    ExpectedPath = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastEvaluatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRank = table.Column<int>(type: "integer", nullable: true),
                    LastLatencyMs = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_reference_queries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ci_request_metrics",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ResolutionMinutes = table.Column<int>(type: "integer", nullable: false),
                    BucketStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Instance = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Transport = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Operation = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    StatusCode = table.Column<int>(type: "integer", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: true),
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    ApiKeyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ClientId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ClientLabel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AuthMethod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Count = table.Column<long>(type: "bigint", nullable: false),
                    Failures = table.Column<long>(type: "bigint", nullable: false),
                    Cancellations = table.Column<long>(type: "bigint", nullable: false),
                    Timeouts = table.Column<long>(type: "bigint", nullable: false),
                    RateLimited = table.Column<long>(type: "bigint", nullable: false),
                    AuthFailures = table.Column<long>(type: "bigint", nullable: false),
                    DurationSumMs = table.Column<double>(type: "double precision", nullable: false),
                    DurationMaxMs = table.Column<double>(type: "double precision", nullable: false),
                    Histogram = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    RequestBytes = table.Column<long>(type: "bigint", nullable: false),
                    ResponseBytes = table.Column<long>(type: "bigint", nullable: false),
                    EstimatedTokens = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_request_metrics", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ci_metric_samples_ResolutionMinutes_BucketStart",
                table: "ci_metric_samples",
                columns: new[] { "ResolutionMinutes", "BucketStart" });

            migrationBuilder.CreateIndex(
                name: "IX_ci_metric_samples_ResolutionMinutes_Instance_BucketStart_Me~",
                table: "ci_metric_samples",
                columns: new[] { "ResolutionMinutes", "Instance", "BucketStart", "Metric" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ci_notifications_Key_ResolvedAt",
                table: "ci_notifications",
                columns: new[] { "Key", "ResolvedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ci_notifications_UpdatedAt",
                table: "ci_notifications",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ci_request_metrics_ProjectId_ResolutionMinutes_BucketStart",
                table: "ci_request_metrics",
                columns: new[] { "ProjectId", "ResolutionMinutes", "BucketStart" });

            migrationBuilder.CreateIndex(
                name: "IX_ci_request_metrics_ResolutionMinutes_BucketStart_Channel",
                table: "ci_request_metrics",
                columns: new[] { "ResolutionMinutes", "BucketStart", "Channel" });

            migrationBuilder.CreateIndex(
                name: "IX_ci_request_metrics_ResolutionMinutes_Instance_BucketStart",
                table: "ci_request_metrics",
                columns: new[] { "ResolutionMinutes", "Instance", "BucketStart" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ci_metric_samples");

            migrationBuilder.DropTable(
                name: "ci_notifications");

            migrationBuilder.DropTable(
                name: "ci_reference_queries");

            migrationBuilder.DropTable(
                name: "ci_request_metrics");

            migrationBuilder.DropColumn(
                name: "Degraded",
                table: "ci_usage_events");

            migrationBuilder.DropColumn(
                name: "LowConfidence",
                table: "ci_usage_events");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "ci_usage_events");

            migrationBuilder.DropColumn(
                name: "BytesRead",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "CorpusMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "CpuTimeMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "EmbedMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "LinkMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "ParseMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "PeakWorkingSetBytes",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "ReadMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "ScanMs",
                table: "ci_index_runs");

            migrationBuilder.DropColumn(
                name: "StoreMs",
                table: "ci_index_runs");
        }
    }
}
