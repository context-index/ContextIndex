// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261127233019_PluginPermissionGrants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_plugin_credentials",
            columns: table => new
            {
                PluginId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ProtectedValue = table.Column<string>(type: "text", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                UpdatedById = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_plugin_credentials", x => new { x.PluginId, x.Name });
            });

        migrationBuilder.CreateTable(
            name: "ci_plugin_permission_grants",
            columns: table => new
            {
                PluginId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                PermissionId = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                Granted = table.Column<bool>(type: "boolean", nullable: false),
                Scope = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                PluginVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                DecidedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                DecidedById = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_plugin_permission_grants", x => new { x.PluginId, x.PermissionId });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ci_plugin_credentials");

        migrationBuilder.DropTable(
            name: "ci_plugin_permission_grants");
    }
}
