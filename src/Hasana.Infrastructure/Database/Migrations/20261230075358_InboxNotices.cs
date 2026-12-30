using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class InboxNotices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "due_told_for",
            table: "tasks",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "due_told_to_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_late_told",
            table: "tasks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "given_to_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long[]>(
            name: "other_comment_ids",
            table: "inbox_items",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_given_to_id",
            table: "inbox_items",
            column: "given_to_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_people_given_to_id",
            table: "inbox_items",
            column: "given_to_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_people_given_to_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_given_to_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "due_told_for",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "due_told_to_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "is_late_told",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "given_to_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "other_comment_ids",
            table: "inbox_items");
    }
}
