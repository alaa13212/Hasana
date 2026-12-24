using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddHomePages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "home_pages",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_home_pages", x => x.person_id);
                table.ForeignKey(
                    name: "fk_home_pages_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "placed_widgets",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_full_width = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_placed_widgets", x => new { x.person_id, x.kind });
                table.ForeignKey(
                    name: "fk_placed_widgets_home_pages_person_id",
                    column: x => x.person_id,
                    principalTable: "home_pages",
                    principalColumn: "person_id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "placed_widgets");

        migrationBuilder.DropTable(
            name: "home_pages");
    }
}
