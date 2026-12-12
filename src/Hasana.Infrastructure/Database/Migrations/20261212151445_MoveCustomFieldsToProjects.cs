using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class MoveCustomFieldsToProjects : Migration
{
    private const string INDEX_NAMES_OF_A_PROJECT = "CREATE UNIQUE INDEX ix_custom_fields_project_id_lower_name ON custom_fields (project_id, lower(name))";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_custom_fields_name",
            table: "custom_fields");

        migrationBuilder.AddColumn<bool>(
            name: "is_off_list",
            table: "custom_fields",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "position",
            table: "custom_fields",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "custom_fields",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.Sql(INDEX_NAMES_OF_A_PROJECT);

        migrationBuilder.CreateIndex(
            name: "ix_custom_fields_project_id_position",
            table: "custom_fields",
            columns: new[] { "project_id", "position" });

        migrationBuilder.AddForeignKey(
            name: "fk_custom_fields_projects_project_id",
            table: "custom_fields",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_custom_fields_projects_project_id",
            table: "custom_fields");

        migrationBuilder.DropIndex(
            name: "ix_custom_fields_project_id_position",
            table: "custom_fields");

        migrationBuilder.DropColumn(
            name: "is_off_list",
            table: "custom_fields");

        migrationBuilder.DropColumn(
            name: "position",
            table: "custom_fields");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "custom_fields");

        migrationBuilder.CreateIndex(
            name: "ix_custom_fields_name",
            table: "custom_fields",
            column: "name",
            unique: true);
    }
}
