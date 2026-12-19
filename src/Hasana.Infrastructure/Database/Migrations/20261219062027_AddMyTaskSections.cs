using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddMyTaskSections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "section_id",
            table: "my_task_places",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "my_task_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_my_task_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_my_task_sections_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_my_task_places_section_id",
            table: "my_task_places",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_my_task_sections_person_id_position",
            table: "my_task_sections",
            columns: new[] { "person_id", "position" });

        migrationBuilder.AddForeignKey(
            name: "fk_my_task_places_my_task_sections_section_id",
            table: "my_task_places",
            column: "section_id",
            principalTable: "my_task_sections",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_my_task_places_my_task_sections_section_id",
            table: "my_task_places");

        migrationBuilder.DropTable(
            name: "my_task_sections");

        migrationBuilder.DropIndex(
            name: "ix_my_task_places_section_id",
            table: "my_task_places");

        migrationBuilder.DropColumn(
            name: "section_id",
            table: "my_task_places");
    }
}
