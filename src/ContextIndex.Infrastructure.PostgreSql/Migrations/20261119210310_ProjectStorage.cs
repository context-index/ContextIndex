// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class ProjectStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ci_database_connectors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectorType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Host = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Port = table.Column<int>(type: "integer", nullable: false),
                    Username = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    ProtectedPassword = table.Column<string>(type: "text", nullable: false),
                    RuntimeUsername = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: true),
                    ProtectedRuntimePassword = table.Column<string>(type: "text", nullable: true),
                    SslMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CertificateValidation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RootCertificateFile = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ConnectTimeoutSeconds = table.Column<int>(type: "integer", nullable: false),
                    CommandTimeoutSeconds = table.Column<int>(type: "integer", nullable: false),
                    MaintenanceDatabase = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    LastTestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastTestSucceeded = table.Column<bool>(type: "boolean", nullable: true),
                    LastTestJson = table.Column<string>(type: "text", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_database_connectors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ci_project_databases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    Provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConnectorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Location = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    FallbackReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetiredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetiredReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LastCheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastCheckHealthy = table.Column<bool>(type: "boolean", nullable: true),
                    LastCheckMessage = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_project_databases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ci_storage_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceStorageId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetStorageId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetProvider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Progress = table.Column<int>(type: "integer", nullable: false),
                    Phase = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Error = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    RequestedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    RequestedById = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EstimateJson = table.Column<string>(type: "text", nullable: true),
                    ValidationJson = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ci_storage_jobs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ci_database_connectors_ConnectorType",
                table: "ci_database_connectors",
                column: "ConnectorType",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ci_project_databases_ProjectId",
                table: "ci_project_databases",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ci_project_databases_ProjectId_Active",
                table: "ci_project_databases",
                column: "ProjectId",
                unique: true,
                filter: "\"State\" = 'active'");

            migrationBuilder.CreateIndex(
                name: "IX_ci_project_databases_Provider_Location",
                table: "ci_project_databases",
                columns: new[] { "Provider", "Location" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ci_project_databases_Slot",
                table: "ci_project_databases",
                column: "Slot",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ci_storage_jobs_ProjectId_CreatedAt",
                table: "ci_storage_jobs",
                columns: new[] { "ProjectId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ci_storage_jobs_ProjectId_Open",
                table: "ci_storage_jobs",
                column: "ProjectId",
                unique: true,
                filter: "\"Status\" IN ('queued', 'running', 'validating')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ci_database_connectors");

            migrationBuilder.DropTable(
                name: "ci_project_databases");

            migrationBuilder.DropTable(
                name: "ci_storage_jobs");
        }
    }
}
