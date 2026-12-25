using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAppreciations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "appreciations",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                celebration = table.Column<int>(type: "integer", nullable: false),
                given_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                thanked_person_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appreciations", x => new { x.task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_appreciations_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appreciations_people_thanked_person_id",
                    column: x => x.thanked_person_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_appreciations_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_appreciations_person_id",
            table: "appreciations",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_appreciations_thanked_person_id",
            table: "appreciations",
            column: "thanked_person_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "appreciations");
    }
}
