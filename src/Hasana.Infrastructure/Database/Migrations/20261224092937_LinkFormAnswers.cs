using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class LinkFormAnswers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_named_by_pattern",
            table: "forms",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "custom_field_id",
            table: "form_questions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "field_option_id",
            table: "form_options",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "tag_id",
            table: "form_options",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "form_name_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                form_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                question_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_name_parts", x => x.id);
                table.ForeignKey(
                    name: "fk_form_name_parts_form_questions_question_id",
                    column: x => x.question_id,
                    principalTable: "form_questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_form_name_parts_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "former_project_tags",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_former_project_tags", x => new { x.project_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_former_project_tags_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_former_project_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_form_questions_custom_field_id",
            table: "form_questions",
            column: "custom_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_field_option_id",
            table: "form_options",
            column: "field_option_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_tag_id",
            table: "form_options",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_name_parts_form_id",
            table: "form_name_parts",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_name_parts_question_id",
            table: "form_name_parts",
            column: "question_id");

        migrationBuilder.CreateIndex(
            name: "ix_former_project_tags_tag_id",
            table: "former_project_tags",
            column: "tag_id");

        migrationBuilder.AddForeignKey(
            name: "fk_form_options_custom_field_options_field_option_id",
            table: "form_options",
            column: "field_option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_form_options_tags_tag_id",
            table: "form_options",
            column: "tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_form_questions_custom_fields_custom_field_id",
            table: "form_questions",
            column: "custom_field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_form_options_custom_field_options_field_option_id",
            table: "form_options");

        migrationBuilder.DropForeignKey(
            name: "fk_form_options_tags_tag_id",
            table: "form_options");

        migrationBuilder.DropForeignKey(
            name: "fk_form_questions_custom_fields_custom_field_id",
            table: "form_questions");

        migrationBuilder.DropTable(
            name: "form_name_parts");

        migrationBuilder.DropTable(
            name: "former_project_tags");

        migrationBuilder.DropIndex(
            name: "ix_form_questions_custom_field_id",
            table: "form_questions");

        migrationBuilder.DropIndex(
            name: "ix_form_options_field_option_id",
            table: "form_options");

        migrationBuilder.DropIndex(
            name: "ix_form_options_tag_id",
            table: "form_options");

        migrationBuilder.DropColumn(
            name: "is_named_by_pattern",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "custom_field_id",
            table: "form_questions");

        migrationBuilder.DropColumn(
            name: "field_option_id",
            table: "form_options");

        migrationBuilder.DropColumn(
            name: "tag_id",
            table: "form_options");
    }
}
