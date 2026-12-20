using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProjectOwner : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "owner_id",
            table: "projects",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "from_owner_id",
            table: "project_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "to_owner_id",
            table: "project_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_projects_owner_id",
            table: "projects",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_from_owner_id",
            table: "project_activities",
            column: "from_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_to_owner_id",
            table: "project_activities",
            column: "to_owner_id");

        migrationBuilder.AddForeignKey(
            name: "fk_project_activities_people_from_owner_id",
            table: "project_activities",
            column: "from_owner_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_project_activities_people_to_owner_id",
            table: "project_activities",
            column: "to_owner_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_projects_people_owner_id",
            table: "projects",
            column: "owner_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_project_activities_people_from_owner_id",
            table: "project_activities");

        migrationBuilder.DropForeignKey(
            name: "fk_project_activities_people_to_owner_id",
            table: "project_activities");

        migrationBuilder.DropForeignKey(
            name: "fk_projects_people_owner_id",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "ix_projects_owner_id",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "ix_project_activities_from_owner_id",
            table: "project_activities");

        migrationBuilder.DropIndex(
            name: "ix_project_activities_to_owner_id",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "owner_id",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "from_owner_id",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "to_owner_id",
            table: "project_activities");
    }
}
