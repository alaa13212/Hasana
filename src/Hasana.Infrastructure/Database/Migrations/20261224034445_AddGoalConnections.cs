using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGoalConnections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "from_weight",
            table: "goal_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "item_kind",
            table: "goal_activities",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "portfolio_id",
            table: "goal_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "goal_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "subgoal_id",
            table: "goal_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "to_weight",
            table: "goal_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "goal_connections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                subgoal_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                weight = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_connections", x => x.id);
                table.CheckConstraint("ck_goal_connections_one_item", "num_nonnulls(subgoal_id, project_id, portfolio_id) = 1");
                table.ForeignKey(
                    name: "fk_goal_connections_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_connections_goals_subgoal_id",
                    column: x => x.subgoal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_connections_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_connections_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_portfolio_id",
            table: "goal_activities",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_project_id",
            table: "goal_activities",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_subgoal_id",
            table: "goal_activities",
            column: "subgoal_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_goal_id_portfolio_id",
            table: "goal_connections",
            columns: new[] { "goal_id", "portfolio_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_goal_id_project_id",
            table: "goal_connections",
            columns: new[] { "goal_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_goal_id_subgoal_id",
            table: "goal_connections",
            columns: new[] { "goal_id", "subgoal_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_portfolio_id",
            table: "goal_connections",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_project_id",
            table: "goal_connections",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_subgoal_id",
            table: "goal_connections",
            column: "subgoal_id");

        migrationBuilder.AddForeignKey(
            name: "fk_goal_activities_goals_subgoal_id",
            table: "goal_activities",
            column: "subgoal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_activities_portfolios_portfolio_id",
            table: "goal_activities",
            column: "portfolio_id",
            principalTable: "portfolios",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_activities_projects_project_id",
            table: "goal_activities",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_goal_activities_goals_subgoal_id",
            table: "goal_activities");

        migrationBuilder.DropForeignKey(
            name: "fk_goal_activities_portfolios_portfolio_id",
            table: "goal_activities");

        migrationBuilder.DropForeignKey(
            name: "fk_goal_activities_projects_project_id",
            table: "goal_activities");

        migrationBuilder.DropTable(
            name: "goal_connections");

        migrationBuilder.DropIndex(
            name: "ix_goal_activities_portfolio_id",
            table: "goal_activities");

        migrationBuilder.DropIndex(
            name: "ix_goal_activities_project_id",
            table: "goal_activities");

        migrationBuilder.DropIndex(
            name: "ix_goal_activities_subgoal_id",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "from_weight",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "item_kind",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "portfolio_id",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "subgoal_id",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_weight",
            table: "goal_activities");
    }
}
