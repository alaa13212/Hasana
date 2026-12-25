using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class GroupInboxItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "group_key",
            table: "inbox_items",
            type: "character varying(160)",
            maxLength: 160,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "group_number",
            table: "inbox_items",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<bool>(
            name: "is_group_closed",
            table: "inbox_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_recipient_id_group_key",
            table: "inbox_items",
            columns: new[] { "recipient_id", "group_key" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_inbox_items_recipient_id_group_key",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "group_key",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "group_number",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "is_group_closed",
            table: "inbox_items");
    }
}
