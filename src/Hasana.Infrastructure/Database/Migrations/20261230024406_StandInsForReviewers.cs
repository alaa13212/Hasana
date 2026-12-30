using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class StandInsForReviewers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "stands_in_for_id",
            table: "review_reviewers",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_stall_told",
            table: "deliverables",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_stall_told",
            table: "decision_requests",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_review_reviewers_stands_in_for_id",
            table: "review_reviewers",
            column: "stands_in_for_id");

        migrationBuilder.AddForeignKey(
            name: "fk_review_reviewers_people_stands_in_for_id",
            table: "review_reviewers",
            column: "stands_in_for_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_review_reviewers_people_stands_in_for_id",
            table: "review_reviewers");

        migrationBuilder.DropIndex(
            name: "ix_review_reviewers_stands_in_for_id",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "stands_in_for_id",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "is_stall_told",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "is_stall_told",
            table: "decision_requests");
    }
}
