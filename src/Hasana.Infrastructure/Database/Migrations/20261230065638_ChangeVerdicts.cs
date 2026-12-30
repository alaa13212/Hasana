using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ChangeVerdicts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long[]>(
            name: "final_verdict_ids",
            table: "status_changes",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<int>(
            name: "finality",
            table: "review_verdicts",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_change",
            table: "review_verdicts",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_replaced",
            table: "review_verdicts",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_ended_by_rule",
            table: "review_rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date_after",
            table: "due_date_pauses",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date_before",
            table: "due_date_pauses",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "original_due_date_before",
            table: "due_date_pauses",
            type: "date",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "final_verdict_ids",
            table: "status_changes");

        migrationBuilder.DropColumn(
            name: "finality",
            table: "review_verdicts");

        migrationBuilder.DropColumn(
            name: "is_change",
            table: "review_verdicts");

        migrationBuilder.DropColumn(
            name: "is_replaced",
            table: "review_verdicts");

        migrationBuilder.DropColumn(
            name: "is_ended_by_rule",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "due_date_after",
            table: "due_date_pauses");

        migrationBuilder.DropColumn(
            name: "due_date_before",
            table: "due_date_pauses");

        migrationBuilder.DropColumn(
            name: "original_due_date_before",
            table: "due_date_pauses");
    }
}
