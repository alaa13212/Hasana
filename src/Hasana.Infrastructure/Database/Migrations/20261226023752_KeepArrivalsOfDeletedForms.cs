using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class _20261226023752_KeepArrivalsOfDeletedForms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_forms_form_id",
            table: "inbox_items");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_forms_form_id",
            table: "inbox_items",
            column: "form_id",
            principalTable: "forms",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_forms_form_id",
            table: "inbox_items");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_forms_form_id",
            table: "inbox_items",
            column: "form_id",
            principalTable: "forms",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }
}
