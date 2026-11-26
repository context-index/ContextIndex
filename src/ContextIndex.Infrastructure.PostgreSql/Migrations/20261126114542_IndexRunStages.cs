using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextIndex.Infrastructure.PostgreSql.Migrations;

/// <summary>The stages of a run (state, counts, step, times) stored with it as JSON, so its stage bars survive a restart.</summary>
public partial class _20261126114542_IndexRunStages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "StagesJson",
            table: "ci_index_runs",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "StagesJson",
            table: "ci_index_runs");
    }
}
