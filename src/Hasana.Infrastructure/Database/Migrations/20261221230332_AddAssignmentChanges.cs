using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAssignmentChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "assignment_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                assignee_id_before = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id_before = table.Column<long>(type: "bigint", nullable: true),
                suggested_assignee_id_before = table.Column<long>(type: "bigint", nullable: true),
                assigned_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                intake_entered_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                triage_target_reminded_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                requester_id_before = table.Column<long>(type: "bigint", nullable: true),
                question_asked_by_id_before = table.Column<long>(type: "bigint", nullable: true),
                start_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                did_drop_start_date = table.Column<bool>(type: "boolean", nullable: false),
                assignee_id_after = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id_after = table.Column<long>(type: "bigint", nullable: true),
                suggested_assignee_id_after = table.Column<long>(type: "bigint", nullable: true),
                requester_id_after = table.Column<long>(type: "bigint", nullable: true),
                question_asked_by_id_after = table.Column<long>(type: "bigint", nullable: true),
                is_closed = table.Column<bool>(type: "boolean", nullable: false),
                is_milestone = table.Column<bool>(type: "boolean", nullable: false),
                added_follower_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                added_hand_off_id = table.Column<long>(type: "bigint", nullable: true),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                held_assigned_to_person_id = table.Column<long>(type: "bigint", nullable: true),
                held_landed_in_team_id = table.Column<long>(type: "bigint", nullable: true),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_assignment_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_assignment_changes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_assignment_changes_task_id",
            table: "assignment_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_changes_token",
            table: "assignment_changes",
            column: "token",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "assignment_changes");
    }
}
