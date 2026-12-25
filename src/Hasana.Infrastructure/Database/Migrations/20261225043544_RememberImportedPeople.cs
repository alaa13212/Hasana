using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class RememberImportedPeople : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "person_id",
            table: "asana_users",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_users_person_id",
            table: "asana_users",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_asana_users_people_person_id",
            table: "asana_users",
            column: "person_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_asana_users_people_person_id",
            table: "asana_users");

        migrationBuilder.DropIndex(
            name: "ix_asana_users_person_id",
            table: "asana_users");

        migrationBuilder.DropColumn(
            name: "person_id",
            table: "asana_users");
    }
}
