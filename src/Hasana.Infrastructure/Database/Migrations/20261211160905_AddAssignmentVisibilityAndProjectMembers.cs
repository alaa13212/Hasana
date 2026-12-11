using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAssignmentVisibilityAndProjectMembers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_lead_only",
            table: "teams",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "assignee_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "visibility",
            table: "projects",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "project_members",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_members", x => new { x.project_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_members_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_assignee_id",
            table: "tasks",
            column: "assignee_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_members_person_id",
            table: "project_members",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_people_assignee_id",
            table: "tasks",
            column: "assignee_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_assignee_id",
            table: "tasks");

        migrationBuilder.DropTable(
            name: "project_members");

        migrationBuilder.DropIndex(
            name: "ix_tasks_assignee_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "is_lead_only",
            table: "teams");

        migrationBuilder.DropColumn(
            name: "assignee_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "visibility",
            table: "projects");
    }
}
