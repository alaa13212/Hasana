using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddMyTasks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "assigned_at",
            table: "tasks",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_with_reviewers",
            table: "tasks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "question_asked_by_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_awaited",
            table: "review_reviewers",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_awaited",
            table: "deliverables",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "my_task_places",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                rank = table.Column<long>(type: "bigint", nullable: false),
                is_back = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_my_task_places", x => new { x.person_id, x.task_id });
                table.ForeignKey(
                    name: "fk_my_task_places_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_my_task_places_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_my_task_places_task_id",
            table: "my_task_places",
            column: "task_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "my_task_places");

        migrationBuilder.DropColumn(
            name: "assigned_at",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "is_with_reviewers",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "question_asked_by_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "is_awaited",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "is_awaited",
            table: "deliverables");
    }
}
