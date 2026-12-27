using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class PinMorePlaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "project_pins");

        migrationBuilder.CreateTable(
            name: "pins",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                saved_view_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pins", x => x.id);
                table.CheckConstraint("ck_pins_one_subject", "num_nonnulls(project_id, portfolio_id, team_id, saved_view_id) = 1");
                table.ForeignKey(
                    name: "fk_pins_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_pins_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_pins_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_pins_saved_views_saved_view_id",
                    column: x => x.saved_view_id,
                    principalTable: "saved_views",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_pins_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_pins_person_id_portfolio_id",
            table: "pins",
            columns: new[] { "person_id", "portfolio_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pins_person_id_position",
            table: "pins",
            columns: new[] { "person_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_pins_person_id_project_id",
            table: "pins",
            columns: new[] { "person_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pins_person_id_saved_view_id",
            table: "pins",
            columns: new[] { "person_id", "saved_view_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pins_person_id_team_id",
            table: "pins",
            columns: new[] { "person_id", "team_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pins_portfolio_id",
            table: "pins",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_pins_project_id",
            table: "pins",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_pins_saved_view_id",
            table: "pins",
            column: "saved_view_id");

        migrationBuilder.CreateIndex(
            name: "ix_pins_team_id",
            table: "pins",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "pins");

        migrationBuilder.CreateTable(
            name: "project_pins",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_pins", x => new { x.person_id, x.project_id });
                table.ForeignKey(
                    name: "fk_project_pins_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_pins_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_project_pins_project_id",
            table: "project_pins",
            column: "project_id");
    }
}
