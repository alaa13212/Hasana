using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ProviderDisconnection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "disconnected_issuer",
            table: "organisations",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "last_provider_groups",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                groups = table.Column<string[]>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_last_provider_groups", x => x.person_id);
                table.ForeignKey(
                    name: "fk_last_provider_groups_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "last_provider_groups");

        migrationBuilder.DropColumn(
            name: "disconnected_issuer",
            table: "organisations");
    }
}
