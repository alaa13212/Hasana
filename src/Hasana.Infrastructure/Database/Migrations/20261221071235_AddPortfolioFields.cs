using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPortfolioFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int[]>(
            name: "columns",
            table: "portfolios",
            type: "integer[]",
            nullable: false,
            defaultValue: new int[0]);

        migrationBuilder.CreateTable(
            name: "portfolio_fields",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_fields", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolio_fields_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_field_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                portfolio_field_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_field_options", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolio_field_options_portfolio_fields_portfolio_field_id",
                    column: x => x.portfolio_field_id,
                    principalTable: "portfolio_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_field_values",
            columns: table => new
            {
                portfolio_item_id = table.Column<long>(type: "bigint", nullable: false),
                portfolio_field_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_field_values", x => new { x.portfolio_item_id, x.portfolio_field_id });
                table.ForeignKey(
                    name: "fk_portfolio_field_values_portfolio_field_options_option_id",
                    column: x => x.option_id,
                    principalTable: "portfolio_field_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_field_values_portfolio_fields_portfolio_field_id",
                    column: x => x.portfolio_field_id,
                    principalTable: "portfolio_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_field_values_portfolio_items_portfolio_item_id",
                    column: x => x.portfolio_item_id,
                    principalTable: "portfolio_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_field_options_portfolio_field_id_position",
            table: "portfolio_field_options",
            columns: new[] { "portfolio_field_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_field_values_option_id",
            table: "portfolio_field_values",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_field_values_portfolio_field_id",
            table: "portfolio_field_values",
            column: "portfolio_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_fields_portfolio_id_position",
            table: "portfolio_fields",
            columns: new[] { "portfolio_id", "position" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "portfolio_field_values");

        migrationBuilder.DropTable(
            name: "portfolio_field_options");

        migrationBuilder.DropTable(
            name: "portfolio_fields");

        migrationBuilder.DropColumn(
            name: "columns",
            table: "portfolios");
    }
}
