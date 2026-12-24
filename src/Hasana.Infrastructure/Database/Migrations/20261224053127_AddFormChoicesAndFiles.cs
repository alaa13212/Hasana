using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddFormChoicesAndFiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.AddColumn<bool>(
            name: "is_whole_number",
            table: "form_questions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "max_characters",
            table: "form_questions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "max_number",
            table: "form_questions",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "min_number",
            table: "form_questions",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "form_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "form_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                question_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_yes = table.Column<bool>(type: "boolean", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_options", x => x.id);
                table.ForeignKey(
                    name: "fk_form_options_form_questions_question_id",
                    column: x => x.question_id,
                    principalTable: "form_questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "form_conditions",
            columns: table => new
            {
                question_id = table.Column<long>(type: "bigint", nullable: false),
                option_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_conditions", x => new { x.question_id, x.option_id });
                table.ForeignKey(
                    name: "fk_form_conditions_form_options_option_id",
                    column: x => x.option_id,
                    principalTable: "form_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_form_conditions_form_questions_question_id",
                    column: x => x.question_id,
                    principalTable: "form_questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_form_id",
            table: "attachments",
            column: "form_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id) = 1");

        migrationBuilder.CreateIndex(
            name: "ix_form_conditions_option_id",
            table: "form_conditions",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_question_id",
            table: "form_options",
            column: "question_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_forms_form_id",
            table: "attachments",
            column: "form_id",
            principalTable: "forms",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_forms_form_id",
            table: "attachments");

        migrationBuilder.DropTable(
            name: "form_conditions");

        migrationBuilder.DropTable(
            name: "form_options");

        migrationBuilder.DropIndex(
            name: "ix_attachments_form_id",
            table: "attachments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "is_whole_number",
            table: "form_questions");

        migrationBuilder.DropColumn(
            name: "max_characters",
            table: "form_questions");

        migrationBuilder.DropColumn(
            name: "max_number",
            table: "form_questions");

        migrationBuilder.DropColumn(
            name: "min_number",
            table: "form_questions");

        migrationBuilder.DropColumn(
            name: "form_id",
            table: "attachments");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "(task_id IS NULL) <> (project_id IS NULL)");
    }
}
