using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPrivateGoals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_access_requests_one_item",
            table: "access_requests");

        migrationBuilder.AddColumn<int>(
            name: "visibility",
            table: "goals",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "from_visibility",
            table: "goal_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "to_visibility",
            table: "goal_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "goal_id",
            table: "access_requests",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "goal_members",
            columns: table => new
            {
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_members", x => new { x.goal_id, x.person_id });
                table.ForeignKey(
                    name: "fk_goal_members_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_goal_id",
            table: "access_requests",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_open_goal",
            table: "access_requests",
            columns: new[] { "requester_id", "goal_id" },
            unique: true,
            filter: "state = 'Open' AND goal_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_access_requests_one_item",
            table: "access_requests",
            sql: "num_nonnulls(project_id, portfolio_id, goal_id) = 1");

        migrationBuilder.CreateIndex(
            name: "ix_goal_members_person_id",
            table: "goal_members",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_access_requests_goals_goal_id",
            table: "access_requests",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_access_requests_goals_goal_id",
            table: "access_requests");

        migrationBuilder.DropTable(
            name: "goal_members");

        migrationBuilder.DropIndex(
            name: "ix_access_requests_goal_id",
            table: "access_requests");

        migrationBuilder.DropIndex(
            name: "ix_access_requests_open_goal",
            table: "access_requests");

        migrationBuilder.DropCheckConstraint(
            name: "ck_access_requests_one_item",
            table: "access_requests");

        migrationBuilder.DropColumn(
            name: "visibility",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "from_visibility",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_visibility",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "goal_id",
            table: "access_requests");

        migrationBuilder.AddCheckConstraint(
            name: "ck_access_requests_one_item",
            table: "access_requests",
            sql: "(project_id IS NULL) <> (portfolio_id IS NULL)");
    }
}
