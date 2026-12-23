using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRoundAsks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "round_asks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                review_round_id = table.Column<long>(type: "bigint", nullable: true),
                decision_round_id = table.Column<long>(type: "bigint", nullable: true),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                due_date = table.Column<DateOnly>(type: "date", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ending = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                is_passed_on = table.Column<bool>(type: "boolean", nullable: false),
                is_from_import = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_round_asks", x => x.id);
                table.ForeignKey(
                    name: "fk_round_asks_decision_rounds_decision_round_id",
                    column: x => x.decision_round_id,
                    principalTable: "decision_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_round_asks_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_round_asks_review_rounds_review_round_id",
                    column: x => x.review_round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_round_asks_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_round_asks_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_decision_round_id",
            table: "round_asks",
            column: "decision_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_person_id_asked_at",
            table: "round_asks",
            columns: new[] { "person_id", "asked_at" });

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_review_round_id",
            table: "round_asks",
            column: "review_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_task_id",
            table: "round_asks",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_team_id",
            table: "round_asks",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "round_asks");
    }
}
