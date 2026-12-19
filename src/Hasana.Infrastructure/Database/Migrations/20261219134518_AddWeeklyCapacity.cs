using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddWeeklyCapacity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "weekly_capacity_defaults",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kind = table.Column<int>(type: "integer", nullable: false),
                field_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                value = table.Column<decimal>(type: "numeric", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_weekly_capacity_defaults", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "weekly_capacity_overrides",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                field_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                value = table.Column<decimal>(type: "numeric", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_weekly_capacity_overrides", x => x.id);
                table.ForeignKey(
                    name: "fk_weekly_capacity_overrides_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_weekly_capacity_defaults_kind_field_name",
            table: "weekly_capacity_defaults",
            columns: new[] { "kind", "field_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_weekly_capacity_overrides_person_id_kind_field_name",
            table: "weekly_capacity_overrides",
            columns: new[] { "person_id", "kind", "field_name" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "weekly_capacity_defaults");

        migrationBuilder.DropTable(
            name: "weekly_capacity_overrides");
    }
}
