// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextIndex.Infrastructure.Sqlite.Migrations;

/// <summary>
/// The update check is on by default from this version (<c>UpdateSettings.Enabled</c>). An existing installation whose administrator never
/// saved the update settings keeps the check off, as before: a database that already has a user or a project and no stored update
/// settings gets the old default written explicitly. A new database (no users, no projects yet) gets nothing and uses the new default; a
/// stored choice is never changed. <c>UpdatedAt</c> is the current time as EF Core's binary DateTimeOffset (ticks / 1000 shifted by 11
/// bits, offset 0).
/// </summary>
[DbContext(typeof(ContextIndexDbContext))]
[Migration("20261210120000_UpdateCheckDefaultOn")]
public sealed class _20261210120000_UpdateCheckDefaultOn : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO ci_settings ("Key", "Value", "UpdatedAt", "UpdatedBy")
        SELECT 'updates', '{"enabled":false,"channel":"stable","intervalHours":24,"notify":true}',
            (CAST((julianday('now') - 2440587.5) * 86400000.0 AS INTEGER) * 10 + 621355968000000) << 11, 'upgrade'
        WHERE NOT EXISTS (SELECT 1 FROM ci_settings WHERE "Key" = 'updates')
            AND (EXISTS (SELECT 1 FROM "AspNetUsers") OR EXISTS (SELECT 1 FROM ci_projects));
        """);

    // The explicit "off" is the effective setting the installation had before the upgrade: it stays.
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
