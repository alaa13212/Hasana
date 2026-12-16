using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddReviewTypes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "returned_at",
            table: "work_reviews",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "pending_type_name",
            table: "tasks",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_before_return",
            table: "review_verdicts",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "type_id",
            table: "deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "type_name",
            table: "deliverables",
            type: "character varying(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "verdicts_approve",
            table: "deliverables",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<bool>(
            name: "verdicts_is_reject_hidden",
            table: "deliverables",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "verdicts_reject",
            table: "deliverables",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "verdicts_request_changes",
            table: "deliverables",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "outcomes_declined",
            table: "decision_requests",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<bool>(
            name: "outcomes_is_decline_hidden",
            table: "decision_requests",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "outcomes_revision_asked",
            table: "decision_requests",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<long>(
            name: "type_id",
            table: "decision_requests",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "type_name",
            table: "decision_requests",
            type: "character varying(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "review_types",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                default_reviewer = table.Column<int>(type: "integer", nullable: false),
                due_working_days = table.Column<int>(type: "integer", nullable: false),
                rule = table.Column<int>(type: "integer", nullable: false),
                approvals_asked = table.Column<int>(type: "integer", nullable: true),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                outcomes_declined = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                outcomes_is_decline_hidden = table.Column<bool>(type: "boolean", nullable: false),
                outcomes_revision_asked = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_approve = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_is_reject_hidden = table.Column<bool>(type: "boolean", nullable: false),
                verdicts_reject = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_request_changes = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_types", x => x.id);
                table.ForeignKey(
                    name: "fk_review_types_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_review_types_team_id",
            table: "review_types",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "review_types");

        migrationBuilder.DropColumn(
            name: "returned_at",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "pending_type_name",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "is_before_return",
            table: "review_verdicts");

        migrationBuilder.DropColumn(
            name: "type_id",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "type_name",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "verdicts_approve",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "verdicts_is_reject_hidden",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "verdicts_reject",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "verdicts_request_changes",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "outcomes_declined",
            table: "decision_requests");

        migrationBuilder.DropColumn(
            name: "outcomes_is_decline_hidden",
            table: "decision_requests");

        migrationBuilder.DropColumn(
            name: "outcomes_revision_asked",
            table: "decision_requests");

        migrationBuilder.DropColumn(
            name: "type_id",
            table: "decision_requests");

        migrationBuilder.DropColumn(
            name: "type_name",
            table: "decision_requests");
    }
}
