using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddStatusChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "status_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status_before = table.Column<int>(type: "integer", nullable: false),
                status_after = table.Column<int>(type: "integer", nullable: false),
                closed_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_at_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                is_decline = table.Column<bool>(type: "boolean", nullable: false),
                question_asked_by_id_before = table.Column<long>(type: "bigint", nullable: true),
                intake_entered_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                intake_entered_at_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                triage_target_reminded_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                start_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                did_drop_start_date = table.Column<bool>(type: "boolean", nullable: false),
                milestone_late_told_for_before = table.Column<DateOnly>(type: "date", nullable: true),
                assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id = table.Column<long>(type: "bigint", nullable: true),
                is_milestone = table.Column<bool>(type: "boolean", nullable: false),
                ended_round_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                withdrawn_request_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                ended_pause_id = table.Column<long>(type: "bigint", nullable: true),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                milestone_activity_id = table.Column<long>(type: "bigint", nullable: true),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false),
                held_released_task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                held_milestone_late_for = table.Column<DateOnly>(type: "date", nullable: true),
                moved_places = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_status_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_status_changes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_status_changes_task_id",
            table: "status_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_changes_token",
            table: "status_changes",
            column: "token",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "status_changes");
    }
}
