using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTaskTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "task_templates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_by_id = table.Column<long>(type: "bigint", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_templates", x => x.id);
                table.ForeignKey(
                    name: "fk_task_templates_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_templates_people_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_templates_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_template_tasks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_template_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                depth = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                start_after = table.Column<int>(type: "integer", nullable: true),
                due_after = table.Column<int>(type: "integer", nullable: true),
                assignee_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_template_tasks", x => x.id);
                table.ForeignKey(
                    name: "fk_task_template_tasks_people_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_template_tasks_task_templates_task_template_id",
                    column: x => x.task_template_id,
                    principalTable: "task_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_template_tasks_teams_assignee_team_id",
                    column: x => x.assignee_team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_assignee_id",
            table: "task_template_tasks",
            column: "assignee_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_assignee_team_id",
            table: "task_template_tasks",
            column: "assignee_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_task_template_id_position",
            table: "task_template_tasks",
            columns: new[] { "task_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_changed_by_id",
            table: "task_templates",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_created_by_id",
            table: "task_templates",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_project_id",
            table: "task_templates",
            column: "project_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "task_template_tasks");

        migrationBuilder.DropTable(
            name: "task_templates");
    }
}
