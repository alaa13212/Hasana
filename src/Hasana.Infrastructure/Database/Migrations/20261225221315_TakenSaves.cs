using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TakenSaves : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "private_notes");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "private_notes");

        migrationBuilder.DropColumn(
            name: "title_turn_editor_id",
            table: "private_notes");

        migrationBuilder.DropColumn(
            name: "title_turn_number",
            table: "private_notes");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "goals");

        migrationBuilder.CreateTable(
            name: "taken_saves",
            columns: table => new
            {
                editor_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                taken_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_taken_saves", x => x.editor_id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_taken_saves_taken_at",
            table: "taken_saves",
            column: "taken_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "taken_saves");

        migrationBuilder.AddColumn<Guid>(
            name: "description_turn_editor_id",
            table: "tasks",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "description_turn_number",
            table: "tasks",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "description_turn_editor_id",
            table: "task_template_tasks",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "description_turn_number",
            table: "task_template_tasks",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "description_turn_editor_id",
            table: "projects",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "description_turn_number",
            table: "projects",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "description_turn_editor_id",
            table: "project_templates",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "description_turn_number",
            table: "project_templates",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "description_turn_editor_id",
            table: "private_notes",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "description_turn_number",
            table: "private_notes",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "title_turn_editor_id",
            table: "private_notes",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "title_turn_number",
            table: "private_notes",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "description_turn_editor_id",
            table: "goals",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "description_turn_number",
            table: "goals",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }
}
