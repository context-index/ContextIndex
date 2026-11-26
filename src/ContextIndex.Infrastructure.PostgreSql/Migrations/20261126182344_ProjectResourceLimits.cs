using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261126182344_ProjectResourceLimits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "CpuLimitPercent",
            table: "ci_projects",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "GpuLimitPercent",
            table: "ci_projects",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CpuLimitPercent",
            table: "ci_projects");

        migrationBuilder.DropColumn(
            name: "GpuLimitPercent",
            table: "ci_projects");
    }
}
