using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ImportConnectedGoals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_goal_status_updates_people_author_id",
            table: "goal_status_updates");

        migrationBuilder.AddColumn<decimal>(
            name: "asana_figure_current",
            table: "import_report_entries",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "asana_figure_measure_kind",
            table: "import_report_entries",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "asana_figure_measure_start",
            table: "import_report_entries",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "asana_figure_measure_target",
            table: "import_report_entries",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "asana_figure_measure_unit",
            table: "import_report_entries",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "figure_current",
            table: "import_report_entries",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "figure_measure_kind",
            table: "import_report_entries",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "figure_measure_start",
            table: "import_report_entries",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "figure_measure_target",
            table: "import_report_entries",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "figure_measure_unit",
            table: "import_report_entries",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "author_id",
            table: "goal_status_updates",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<bool>(
            name: "is_imported",
            table: "goal_status_updates",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_status_updates_people_author_id",
            table: "goal_status_updates",
            column: "author_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_goal_status_updates_people_author_id",
            table: "goal_status_updates");

        migrationBuilder.DropColumn(
            name: "asana_figure_current",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "asana_figure_measure_kind",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "asana_figure_measure_start",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "asana_figure_measure_target",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "asana_figure_measure_unit",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "figure_current",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "figure_measure_kind",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "figure_measure_start",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "figure_measure_target",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "figure_measure_unit",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "is_imported",
            table: "goal_status_updates");

        migrationBuilder.AlterColumn<long>(
            name: "author_id",
            table: "goal_status_updates",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_status_updates_people_author_id",
            table: "goal_status_updates",
            column: "author_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
