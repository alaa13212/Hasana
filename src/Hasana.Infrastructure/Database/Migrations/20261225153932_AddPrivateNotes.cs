using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPrivateNotes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.AddColumn<long>(
            name: "private_note_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "private_notes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                title_version = table.Column<int>(type: "integer", nullable: false),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false),
                description_turn_editor_id = table.Column<Guid>(type: "uuid", nullable: false),
                description_turn_number = table.Column<int>(type: "integer", nullable: false),
                title_turn_editor_id = table.Column<Guid>(type: "uuid", nullable: false),
                title_turn_number = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_private_notes", x => x.id);
                table.ForeignKey(
                    name: "fk_private_notes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_private_note_id",
            table: "attachments",
            column: "private_note_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id, task_template_id, private_note_id) = 1");

        migrationBuilder.CreateIndex(
            name: "ix_private_notes_person_id",
            table: "private_notes",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_private_notes_private_note_id",
            table: "attachments",
            column: "private_note_id",
            principalTable: "private_notes",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_private_notes_private_note_id",
            table: "attachments");

        migrationBuilder.DropTable(
            name: "private_notes");

        migrationBuilder.DropIndex(
            name: "ix_attachments_private_note_id",
            table: "attachments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "private_note_id",
            table: "attachments");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id, task_template_id) = 1");
    }
}
