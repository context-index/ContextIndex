// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261210115203_ClientAgents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_agent_devices",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OwnerUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Platform = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                OsDescription = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                AgentVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                EnrolledVia = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastSeenIp = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                TokenPrefix = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                TokenIssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                PreviousTokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                PreviousTokenValidUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RevokedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                RevokedReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                PublicKey = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_agent_devices", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ci_agent_enrollment_codes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OwnerUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Purpose = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UsedByDeviceId = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_agent_enrollment_codes", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ci_client_sources",
            columns: table => new
            {
                FolderId = table.Column<Guid>(type: "uuid", nullable: false),
                ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                OwnerUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                RootId = table.Column<Guid>(type: "uuid", nullable: false),
                DisplayName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                GitRemote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Generation = table.Column<long>(type: "bigint", nullable: false),
                ManifestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                FileCount = table.Column<long>(type: "bigint", nullable: false),
                TotalBytes = table.Column<long>(type: "bigint", nullable: false),
                LastCommitAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_client_sources", x => x.FolderId);
                table.ForeignKey(
                    name: "FK_ci_client_sources_ci_source_folders_FolderId",
                    column: x => x.FolderId,
                    principalTable: "ci_source_folders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ci_client_storage",
            columns: table => new
            {
                OwnerUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                BlobCount = table.Column<long>(type: "bigint", nullable: false),
                RawBytes = table.Column<long>(type: "bigint", nullable: false),
                StoredBytes = table.Column<long>(type: "bigint", nullable: false),
                ReservedBytes = table.Column<long>(type: "bigint", nullable: false),
                QuotaOverrideBytes = table.Column<long>(type: "bigint", nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_client_storage", x => x.OwnerUserId);
            });

        migrationBuilder.CreateTable(
            name: "ci_personal_projects",
            columns: table => new
            {
                ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                OwnerUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                CreatedByDeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                SuspendedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                SuspendedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                RetainUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_personal_projects", x => x.ProjectId);
                table.ForeignKey(
                    name: "FK_ci_personal_projects_ci_projects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "ci_projects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ci_client_sync_sessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                BaseGeneration = table.Column<long>(type: "bigint", nullable: false),
                Mode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CommittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Added = table.Column<int>(type: "integer", nullable: false),
                Changed = table.Column<int>(type: "integer", nullable: false),
                Deleted = table.Column<int>(type: "integer", nullable: false),
                Renamed = table.Column<int>(type: "integer", nullable: false),
                MissingCount = table.Column<int>(type: "integer", nullable: false),
                MissingBytes = table.Column<long>(type: "bigint", nullable: false),
                UploadedBytes = table.Column<long>(type: "bigint", nullable: false),
                Error = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_client_sync_sessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_ci_client_sync_sessions_ci_client_sources_SourceId",
                    column: x => x.SourceId,
                    principalTable: "ci_client_sources",
                    principalColumn: "FolderId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_devices_OwnerUserId",
            table: "ci_agent_devices",
            column: "OwnerUserId");

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_devices_TokenPrefix",
            table: "ci_agent_devices",
            column: "TokenPrefix");

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_enrollment_codes_CodeHash",
            table: "ci_agent_enrollment_codes",
            column: "CodeHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ci_agent_enrollment_codes_OwnerUserId",
            table: "ci_agent_enrollment_codes",
            column: "OwnerUserId");

        migrationBuilder.CreateIndex(
            name: "IX_ci_client_sources_DeviceId_RootId",
            table: "ci_client_sources",
            columns: new[] { "DeviceId", "RootId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ci_client_sources_OwnerUserId",
            table: "ci_client_sources",
            column: "OwnerUserId");

        migrationBuilder.CreateIndex(
            name: "IX_ci_client_sources_ProjectId",
            table: "ci_client_sources",
            column: "ProjectId");

        migrationBuilder.CreateIndex(
            name: "IX_ci_client_sync_sessions_SourceId_State",
            table: "ci_client_sync_sessions",
            columns: new[] { "SourceId", "State" });

        migrationBuilder.CreateIndex(
            name: "IX_ci_personal_projects_OwnerUserId",
            table: "ci_personal_projects",
            column: "OwnerUserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_agent_devices");

        migrationBuilder.DropTable(
            name: "ci_agent_enrollment_codes");

        migrationBuilder.DropTable(
            name: "ci_client_storage");

        migrationBuilder.DropTable(
            name: "ci_client_sync_sessions");

        migrationBuilder.DropTable(
            name: "ci_personal_projects");

        migrationBuilder.DropTable(
            name: "ci_client_sources");
    }
}
