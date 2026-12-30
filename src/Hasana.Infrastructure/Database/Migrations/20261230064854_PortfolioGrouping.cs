using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class PortfolioGrouping : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "group_field_id",
            table: "portfolios",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_portfolios_group_field_id",
            table: "portfolios",
            column: "group_field_id");

        migrationBuilder.AddForeignKey(
            name: "fk_portfolios_portfolio_fields_group_field_id",
            table: "portfolios",
            column: "group_field_id",
            principalTable: "portfolio_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_portfolios_portfolio_fields_group_field_id",
            table: "portfolios");

        migrationBuilder.DropIndex(
            name: "ix_portfolios_group_field_id",
            table: "portfolios");

        migrationBuilder.DropColumn(
            name: "group_field_id",
            table: "portfolios");
    }
}
