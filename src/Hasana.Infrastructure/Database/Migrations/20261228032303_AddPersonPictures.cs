using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPersonPictures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "has_removed_picture",
            table: "people",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "picked_picture_source",
            table: "people",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "person_pictures",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                source = table.Column<int>(type: "integer", nullable: false),
                key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_person_pictures", x => x.id);
                table.ForeignKey(
                    name: "fk_person_pictures_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_person_pictures_key",
            table: "person_pictures",
            column: "key");

        migrationBuilder.CreateIndex(
            name: "ix_person_pictures_person_id_source",
            table: "person_pictures",
            columns: new[] { "person_id", "source" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "person_pictures");

        migrationBuilder.DropColumn(
            name: "has_removed_picture",
            table: "people");

        migrationBuilder.DropColumn(
            name: "picked_picture_source",
            table: "people");
    }
}
