using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddReviewerRouting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "team_id",
            table: "review_reviewers",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "team_id",
            table: "deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "decider_id",
            table: "decision_rounds",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "team_id",
            table: "decision_rounds",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_review_reviewers_team_id",
            table: "review_reviewers",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverables_team_id",
            table: "deliverables",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_team_id",
            table: "decision_rounds",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_decision_rounds_teams_team_id",
            table: "decision_rounds",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_deliverables_teams_team_id",
            table: "deliverables",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_review_reviewers_teams_team_id",
            table: "review_reviewers",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_decision_rounds_teams_team_id",
            table: "decision_rounds");

        migrationBuilder.DropForeignKey(
            name: "fk_deliverables_teams_team_id",
            table: "deliverables");

        migrationBuilder.DropForeignKey(
            name: "fk_review_reviewers_teams_team_id",
            table: "review_reviewers");

        migrationBuilder.DropIndex(
            name: "ix_review_reviewers_team_id",
            table: "review_reviewers");

        migrationBuilder.DropIndex(
            name: "ix_deliverables_team_id",
            table: "deliverables");

        migrationBuilder.DropIndex(
            name: "ix_decision_rounds_team_id",
            table: "decision_rounds");

        migrationBuilder.DropColumn(
            name: "team_id",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "team_id",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "team_id",
            table: "decision_rounds");

        migrationBuilder.AlterColumn<long>(
            name: "decider_id",
            table: "decision_rounds",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
