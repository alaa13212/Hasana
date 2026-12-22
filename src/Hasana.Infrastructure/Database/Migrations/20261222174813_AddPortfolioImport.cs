using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPortfolioImport : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "asana_gid",
            table: "portfolios",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "import_load_id",
            table: "portfolios",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "asana_portfolios",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                is_unavailable = table.Column<bool>(type: "boolean", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_portfolios", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_portfolios_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "asana_portfolio_items",
            columns: table => new
            {
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_portfolio_items", x => new { x.portfolio_id, x.gid });
                table.ForeignKey(
                    name: "fk_asana_portfolio_items_asana_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "asana_portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "import_load_portfolios",
            columns: table => new
            {
                load_id = table.Column<long>(type: "bigint", nullable: false),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                is_done = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_load_portfolios", x => new { x.load_id, x.portfolio_id });
                table.ForeignKey(
                    name: "fk_import_load_portfolios_asana_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "asana_portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_portfolios_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_portfolios_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateIndex(
            name: "ix_portfolios_import_load_id_asana_gid",
            table: "portfolios",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_asana_portfolio_items_gid",
            table: "asana_portfolio_items",
            column: "gid");

        migrationBuilder.CreateIndex(
            name: "ix_asana_portfolios_gid",
            table: "asana_portfolios",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_portfolios_team_id",
            table: "asana_portfolios",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_portfolios_portfolio_id",
            table: "import_load_portfolios",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_portfolios_team_id",
            table: "import_load_portfolios",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_portfolios_import_loads_import_load_id",
            table: "portfolios",
            column: "import_load_id",
            principalTable: "import_loads",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_portfolios_import_loads_import_load_id",
            table: "portfolios");

        migrationBuilder.DropTable(
            name: "asana_portfolio_items");

        migrationBuilder.DropTable(
            name: "import_load_portfolios");

        migrationBuilder.DropTable(
            name: "asana_portfolios");

        migrationBuilder.DropIndex(
            name: "ix_portfolios_import_load_id_asana_gid",
            table: "portfolios");

        migrationBuilder.DropColumn(
            name: "asana_gid",
            table: "portfolios");

        migrationBuilder.DropColumn(
            name: "import_load_id",
            table: "portfolios");
    }
}
