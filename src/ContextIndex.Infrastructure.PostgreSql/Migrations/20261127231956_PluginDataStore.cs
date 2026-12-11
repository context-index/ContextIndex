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
public partial class _20261127231956_PluginDataStore : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_plugin_data",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PluginId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                ProjectId = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                Collection = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                Value = table.Column<byte[]>(type: "bytea", nullable: false),
                Size = table.Column<long>(type: "bigint", nullable: false),
                Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Version = table.Column<long>(type: "bigint", nullable: false),
                Tags = table.Column<string>(type: "character varying(1100)", maxLength: 1100, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                TimeToLiveSeconds = table.Column<long>(type: "bigint", nullable: true),
                CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_plugin_data", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ci_plugin_data_collections",
            columns: table => new
            {
                PluginId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Collection = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                TimeToLiveSeconds = table.Column<long>(type: "bigint", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_plugin_data_collections", x => new { x.PluginId, x.Collection });
            });

        migrationBuilder.CreateTable(
            name: "ci_plugin_data_quotas",
            columns: table => new
            {
                PluginId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                MaxBytes = table.Column<long>(type: "bigint", nullable: true),
                MaxEntries = table.Column<long>(type: "bigint", nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_plugin_data_quotas", x => x.PluginId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ci_plugin_data_ExpiresAt",
            table: "ci_plugin_data",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_ci_plugin_data_PluginId_ProjectId_Collection_Key",
            table: "ci_plugin_data",
            columns: new[] { "PluginId", "ProjectId", "Collection", "Key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ci_plugin_data_ProjectId",
            table: "ci_plugin_data",
            column: "ProjectId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_plugin_data");

        migrationBuilder.DropTable(
            name: "ci_plugin_data_collections");

        migrationBuilder.DropTable(
            name: "ci_plugin_data_quotas");
    }
}
