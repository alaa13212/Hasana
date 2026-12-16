using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDueDatePausesAndReviewDueDates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "author_late_reminded_for",
            table: "review_rounds",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date",
            table: "review_rounds",
            type: "date",
            nullable: false,
            defaultValue: new DateOnly(1, 1, 1));

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "due_started_at",
            table: "review_rounds",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<int>(
            name: "due_working_days",
            table: "review_rounds",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateOnly>(
            name: "team_due_soon_reminded_for",
            table: "review_rounds",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "team_late_reminded_for",
            table: "review_rounds",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_soon_reminded_for",
            table: "review_reviewers",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "late_reminded_for",
            table: "review_reviewers",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "answer_started_at",
            table: "decision_rounds",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<int>(
            name: "answer_working_days",
            table: "decision_rounds",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateOnly>(
            name: "author_late_reminded_for",
            table: "decision_rounds",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_soon_reminded_for",
            table: "decision_rounds",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "late_reminded_for",
            table: "decision_rounds",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "due_date_pauses",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                paused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                resumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                due_date_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                late_days = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_due_date_pauses", x => x.id);
                table.ForeignKey(
                    name: "fk_due_date_pauses_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_due_date_pauses_task_id",
            table: "due_date_pauses",
            column: "task_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "due_date_pauses");

        migrationBuilder.DropColumn(
            name: "author_late_reminded_for",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "due_date",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "due_started_at",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "due_working_days",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "team_due_soon_reminded_for",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "team_late_reminded_for",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "due_soon_reminded_for",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "late_reminded_for",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "answer_started_at",
            table: "decision_rounds");

        migrationBuilder.DropColumn(
            name: "answer_working_days",
            table: "decision_rounds");

        migrationBuilder.DropColumn(
            name: "author_late_reminded_for",
            table: "decision_rounds");

        migrationBuilder.DropColumn(
            name: "due_soon_reminded_for",
            table: "decision_rounds");

        migrationBuilder.DropColumn(
            name: "late_reminded_for",
            table: "decision_rounds");
    }
}
