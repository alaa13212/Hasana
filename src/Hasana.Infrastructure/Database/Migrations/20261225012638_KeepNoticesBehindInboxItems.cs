using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class KeepNoticesBehindInboxItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "in_front_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_in_front_id",
            table: "inbox_items",
            column: "in_front_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_inbox_items_in_front_id",
            table: "inbox_items",
            column: "in_front_id",
            principalTable: "inbox_items",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_inbox_items_in_front_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_in_front_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "in_front_id",
            table: "inbox_items");
    }
}
