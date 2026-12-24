using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddReportHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "assignee_id",
            table: "task_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "assignee_team_id",
            table: "task_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "first_ask_id",
            table: "round_asks",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_first_ask_id",
            table: "round_asks",
            column: "first_ask_id");

        migrationBuilder.AddForeignKey(
            name: "fk_round_asks_round_asks_first_ask_id",
            table: "round_asks",
            column: "first_ask_id",
            principalTable: "round_asks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_round_asks_round_asks_first_ask_id",
            table: "round_asks");

        migrationBuilder.DropIndex(
            name: "ix_round_asks_first_ask_id",
            table: "round_asks");

        migrationBuilder.DropColumn(
            name: "assignee_id",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "assignee_team_id",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "first_ask_id",
            table: "round_asks");
    }
}
