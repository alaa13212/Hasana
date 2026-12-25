using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDeletedGoals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "goal_name",
            table: "inbox_items",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "goals",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "goals",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_goals_deleted_by_id",
            table: "goals",
            column: "deleted_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_goals_people_deleted_by_id",
            table: "goals",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_goals_people_deleted_by_id",
            table: "goals");

        migrationBuilder.DropIndex(
            name: "ix_goals_deleted_by_id",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "goal_name",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "goals");
    }
}
