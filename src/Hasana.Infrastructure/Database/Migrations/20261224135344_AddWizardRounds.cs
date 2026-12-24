using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddWizardRounds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "wizard_answer_sets",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                answered = table.Column<int>(type: "integer", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                finished_revision = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_answer_sets", x => x.id);
                table.ForeignKey(
                    name: "fk_wizard_answer_sets_attachments_round_id",
                    column: x => x.round_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_answer_sets_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_answer_sets_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "wizard_answers_files",
            columns: table => new
            {
                attachment_id = table.Column<long>(type: "bigint", nullable: false),
                round_id = table.Column<long>(type: "bigint", nullable: true),
                answered = table.Column<int>(type: "integer", nullable: false),
                replies = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_answers_files", x => x.attachment_id);
                table.ForeignKey(
                    name: "fk_wizard_answers_files_attachments_attachment_id",
                    column: x => x.attachment_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_answers_files_attachments_round_id",
                    column: x => x.round_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "wizard_answers",
            columns: table => new
            {
                set_id = table.Column<long>(type: "bigint", nullable: false),
                question_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                line_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                choice = table.Column<string>(type: "text", nullable: true),
                typed = table.Column<string>(type: "text", nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                note = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_answers", x => new { x.set_id, x.question_id, x.line_id });
                table.ForeignKey(
                    name: "fk_wizard_answers_wizard_answer_sets_set_id",
                    column: x => x.set_id,
                    principalTable: "wizard_answer_sets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answer_sets_person_id",
            table: "wizard_answer_sets",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answer_sets_round_id_person_id",
            table: "wizard_answer_sets",
            columns: new[] { "round_id", "person_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answer_sets_task_id",
            table: "wizard_answer_sets",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answers_files_round_id",
            table: "wizard_answers_files",
            column: "round_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "wizard_answers");

        migrationBuilder.DropTable(
            name: "wizard_answers_files");

        migrationBuilder.DropTable(
            name: "wizard_answer_sets");
    }
}
