using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class InboxDueDateMoves : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date_move_from",
            table: "inbox_items",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date_move_to",
            table: "inbox_items",
            type: "date",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "due_date_move_from",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "due_date_move_to",
            table: "inbox_items");
    }
}
