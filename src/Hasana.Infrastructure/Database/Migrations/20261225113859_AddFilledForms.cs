using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddFilledForms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "form_made_tasks");

        migrationBuilder.AddColumn<string>(
            name: "replaced",
            table: "task_activities",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "filled_forms",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                form_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_filled_forms", x => new { x.task_id, x.form_id });
                table.ForeignKey(
                    name: "fk_filled_forms_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_filled_forms_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_filled_forms_form_id",
            table: "filled_forms",
            column: "form_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "filled_forms");

        migrationBuilder.DropColumn(
            name: "replaced",
            table: "task_activities");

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

        migrationBuilder.CreateIndex(
            name: "ix_form_made_tasks_form_id",
            table: "form_made_tasks",
            column: "form_id");
    }
}
