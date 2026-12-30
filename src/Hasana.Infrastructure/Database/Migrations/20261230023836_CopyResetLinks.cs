using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class CopyResetLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "copied_by_id",
            table: "password_resets",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_password_resets_copied_by_id",
            table: "password_resets",
            column: "copied_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_password_resets_people_copied_by_id",
            table: "password_resets",
            column: "copied_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_password_resets_people_copied_by_id",
            table: "password_resets");

        migrationBuilder.DropIndex(
            name: "ix_password_resets_copied_by_id",
            table: "password_resets");

        migrationBuilder.DropColumn(
            name: "copied_by_id",
            table: "password_resets");
    }
}
