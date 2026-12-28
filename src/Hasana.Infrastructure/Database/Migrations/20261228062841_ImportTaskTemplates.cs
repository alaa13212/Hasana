using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ImportTaskTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "asana_gid",
            table: "task_templates",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "import_load_id",
            table: "task_templates",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "import_report_entries",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string[]>(
            name: "role_names",
            table: "import_report_entries",
            type: "text[]",
            nullable: false,
            defaultValue: new string[0]);

        migrationBuilder.AddColumn<string>(
            name: "team_name",
            table: "import_report_entries",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "template",
            table: "import_report_entries",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "template_gid",
            table: "asana_projects",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_import_load_id_asana_gid",
            table: "task_templates",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_import_report_entries_project_id",
            table: "import_report_entries",
            column: "project_id");

        migrationBuilder.AddForeignKey(
            name: "fk_import_report_entries_projects_project_id",
            table: "import_report_entries",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_task_templates_import_loads_import_load_id",
            table: "task_templates",
            column: "import_load_id",
            principalTable: "import_loads",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_import_report_entries_projects_project_id",
            table: "import_report_entries");

        migrationBuilder.DropForeignKey(
            name: "fk_task_templates_import_loads_import_load_id",
            table: "task_templates");

        migrationBuilder.DropIndex(
            name: "ix_task_templates_import_load_id_asana_gid",
            table: "task_templates");

        migrationBuilder.DropIndex(
            name: "ix_import_report_entries_project_id",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "asana_gid",
            table: "task_templates");

        migrationBuilder.DropColumn(
            name: "import_load_id",
            table: "task_templates");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "role_names",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "team_name",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "template",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "template_gid",
            table: "asana_projects");
    }
}
