using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddForms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "forms",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                introduction = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                after_sending = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                is_open = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_forms", x => x.id);
                table.ForeignKey(
                    name: "fk_forms_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "form_made_tasks",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                form_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_made_tasks", x => new { x.task_id, x.form_id });
                table.ForeignKey(
                    name: "fk_form_made_tasks_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_form_made_tasks_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "form_questions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                form_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                fills = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                label = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                help_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_questions", x => x.id);
                table.ForeignKey(
                    name: "fk_form_questions_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_form_made_tasks_form_id",
            table: "form_made_tasks",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_questions_form_id_position",
            table: "form_questions",
            columns: new[] { "form_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_forms_project_id",
            table: "forms",
            column: "project_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "form_made_tasks");

        migrationBuilder.DropTable(
            name: "form_questions");

        migrationBuilder.DropTable(
            name: "forms");
    }
}
