using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddOpenedReports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "portfolios",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "opened_reports",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_opened_reports", x => x.id);
                table.CheckConstraint("ck_opened_reports_one_subject", "num_nonnulls(team_id, project_id, portfolio_id) = 1");
                table.ForeignKey(
                    name: "fk_opened_reports_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_opened_reports_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_opened_reports_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_opened_reports_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_person_id_portfolio_id",
            table: "opened_reports",
            columns: new[] { "person_id", "portfolio_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_person_id_project_id",
            table: "opened_reports",
            columns: new[] { "person_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_person_id_team_id",
            table: "opened_reports",
            columns: new[] { "person_id", "team_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_portfolio_id",
            table: "opened_reports",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_project_id",
            table: "opened_reports",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_team_id",
            table: "opened_reports",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "opened_reports");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "portfolios");
    }
}
