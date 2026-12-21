using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPortfolios : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "portfolio_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "portfolios",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolios", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolios_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_items",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_items", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolio_items_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_items_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_members",
            columns: table => new
            {
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_members", x => new { x.portfolio_id, x.person_id });
                table.ForeignKey(
                    name: "fk_portfolio_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_members_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_portfolio_id",
            table: "inbox_items",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_portfolio_id_project_id",
            table: "portfolio_items",
            columns: new[] { "portfolio_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_project_id",
            table: "portfolio_items",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_members_person_id",
            table: "portfolio_members",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolios_team_id",
            table: "portfolios",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_portfolios_portfolio_id",
            table: "inbox_items",
            column: "portfolio_id",
            principalTable: "portfolios",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_portfolios_portfolio_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "portfolio_items");

        migrationBuilder.DropTable(
            name: "portfolio_members");

        migrationBuilder.DropTable(
            name: "portfolios");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_portfolio_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "portfolio_id",
            table: "inbox_items");
    }
}
