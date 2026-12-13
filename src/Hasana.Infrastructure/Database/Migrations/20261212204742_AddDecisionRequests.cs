using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDecisionRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "decision_requests",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_decision_requests", x => x.id);
                table.ForeignKey(
                    name: "fk_decision_requests_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "decision_rounds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                request_id = table.Column<long>(type: "bigint", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                decider_id = table.Column<long>(type: "bigint", nullable: false),
                question = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                context = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                answer_by = table.Column<DateOnly>(type: "date", nullable: false),
                asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                answer = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_decision_rounds", x => x.id);
                table.ForeignKey(
                    name: "fk_decision_rounds_decision_requests_request_id",
                    column: x => x.request_id,
                    principalTable: "decision_requests",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_decision_rounds_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_decision_rounds_people_decider_id",
                    column: x => x.decider_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "decision_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                trade_off = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                is_chosen = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_decision_options", x => x.id);
                table.ForeignKey(
                    name: "fk_decision_options_decision_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "decision_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_decision_options_round_id",
            table: "decision_options",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_requests_task_id",
            table: "decision_requests",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_author_id",
            table: "decision_rounds",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_decider_id",
            table: "decision_rounds",
            column: "decider_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_request_id_number",
            table: "decision_rounds",
            columns: new[] { "request_id", "number" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "decision_options");

        migrationBuilder.DropTable(
            name: "decision_rounds");

        migrationBuilder.DropTable(
            name: "decision_requests");
    }
}
