// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261127232827_PluginPermissionGrants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ci_plugin_credentials",
            columns: table => new
            {
                PluginId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                ProtectedValue = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedBy = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                UpdatedById = table.Column<string>(type: "TEXT", maxLength: 450, nullable: true),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ci_plugin_credentials", x => new { x.PluginId, x.Name });
            });

        migrationBuilder.CreateTable(
            name: "ci_plugin_permission_grants",
            columns: table => new
            {
                PluginId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                PermissionId = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Granted = table.Column<bool>(type: "INTEGER", nullable: false),
                Scope = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                PluginVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                DecidedBy = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                DecidedById = table.Column<string>(type: "TEXT", maxLength: 450, nullable: true),
                DecidedAt = table.Column<long>(type: "INTEGER", nullable: false)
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
