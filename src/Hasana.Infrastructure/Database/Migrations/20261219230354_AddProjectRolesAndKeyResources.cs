using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProjectRolesAndKeyResources : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "from_label_or_name",
            table: "project_activities",
            type: "character varying(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "role_person_id",
            table: "project_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "to_label_or_name",
            table: "project_activities",
            type: "character varying(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "attachments",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "project_roles",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_roles", x => new { x.project_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_roles_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_roles_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_role_person_id",
            table: "project_activities",
            column: "role_person_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_project_id",
            table: "attachments",
            column: "project_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "(task_id IS NULL) <> (project_id IS NULL)");

        migrationBuilder.CreateIndex(
            name: "ix_project_roles_person_id",
            table: "project_roles",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_projects_project_id",
            table: "attachments",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_project_activities_people_role_person_id",
            table: "project_activities",
            column: "role_person_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_projects_project_id",
            table: "attachments");

        migrationBuilder.DropForeignKey(
            name: "fk_project_activities_people_role_person_id",
            table: "project_activities");

        migrationBuilder.DropTable(
            name: "project_roles");

        migrationBuilder.DropIndex(
            name: "ix_project_activities_role_person_id",
            table: "project_activities");

        migrationBuilder.DropIndex(
            name: "ix_attachments_project_id",
            table: "attachments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "from_label_or_name",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "role_person_id",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "to_label_or_name",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "attachments");

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "attachments",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
