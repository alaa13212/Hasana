using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class StandInsForReviewers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<List<long>>(
            name: "stands_in_for_ids",
            table: "review_reviewers",
            type: "bigint[]",
            nullable: false,
            defaultValueSql: "'{}'");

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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "stands_in_for_ids",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "is_stall_told",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "is_stall_told",
            table: "decision_requests");
    }
}
