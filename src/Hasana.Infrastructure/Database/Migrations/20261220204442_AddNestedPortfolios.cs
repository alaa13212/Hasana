using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddNestedPortfolios : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "portfolio_items",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "nested_portfolio_id",
            table: "portfolio_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_nested_portfolio_id",
            table: "portfolio_items",
            column: "nested_portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_portfolio_id_nested_portfolio_id",
            table: "portfolio_items",
            columns: new[] { "portfolio_id", "nested_portfolio_id" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_portfolio_items_one_item",
            table: "portfolio_items",
            sql: "(project_id IS NULL) <> (nested_portfolio_id IS NULL)");

        migrationBuilder.AddForeignKey(
            name: "fk_portfolio_items_portfolios_nested_portfolio_id",
            table: "portfolio_items",
            column: "nested_portfolio_id",
            principalTable: "portfolios",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_portfolio_items_portfolios_nested_portfolio_id",
            table: "portfolio_items");

        migrationBuilder.DropIndex(
            name: "ix_portfolio_items_nested_portfolio_id",
            table: "portfolio_items");

        migrationBuilder.DropIndex(
            name: "ix_portfolio_items_portfolio_id_nested_portfolio_id",
            table: "portfolio_items");

        migrationBuilder.DropCheckConstraint(
            name: "ck_portfolio_items_one_item",
            table: "portfolio_items");

        migrationBuilder.DropColumn(
            name: "nested_portfolio_id",
            table: "portfolio_items");

        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "portfolio_items",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
