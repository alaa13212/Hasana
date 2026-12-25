using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class SelfSavingDescriptions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_drafts_author_id_task_id_kind",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "based_on",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "drafts");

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

        migrationBuilder.AddColumn<int>(
            name: "description_version",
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

        migrationBuilder.AddColumn<int>(
            name: "description_version",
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

        migrationBuilder.AddColumn<int>(
            name: "description_version",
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

        migrationBuilder.AddColumn<int>(
            name: "description_version",
            table: "project_templates",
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

        migrationBuilder.AddColumn<int>(
            name: "description_version",
            table: "goals",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "pending_mentions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                item_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                target_id = table.Column<long>(type: "bigint", nullable: false),
                writer_id = table.Column<long>(type: "bigint", nullable: false),
                is_new = table.Column<bool>(type: "boolean", nullable: false),
                written_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pending_mentions", x => x.id);
                table.ForeignKey(
                    name: "fk_pending_mentions_people_writer_id",
                    column: x => x.writer_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_task_id",
            table: "drafts",
            columns: new[] { "author_id", "task_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pending_mentions_item_kind_item_id_kind_target_id",
            table: "pending_mentions",
            columns: new[] { "item_kind", "item_id", "kind", "target_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pending_mentions_writer_id",
            table: "pending_mentions",
            column: "writer_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "pending_mentions");

        migrationBuilder.DropIndex(
            name: "ix_drafts_author_id_task_id",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "description_version",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "description_version",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "description_version",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "description_version",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "description_turn_editor_id",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "description_turn_number",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "description_version",
            table: "goals");

        migrationBuilder.AddColumn<string>(
            name: "based_on",
            table: "drafts",
            type: "character varying(100000)",
            maxLength: 100000,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "drafts",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_task_id_kind",
            table: "drafts",
            columns: new[] { "author_id", "task_id", "kind" },
            unique: true);
    }
}
