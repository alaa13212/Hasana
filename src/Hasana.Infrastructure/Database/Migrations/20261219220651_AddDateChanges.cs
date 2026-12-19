using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDateChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "date_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_due_date_moved = table.Column<bool>(type: "boolean", nullable: false),
                due_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                due_date_after = table.Column<DateOnly>(type: "date", nullable: true),
                is_start_date_moved = table.Column<bool>(type: "boolean", nullable: false),
                start_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                start_date_after = table.Column<DateOnly>(type: "date", nullable: true),
                original_due_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                did_count_push = table.Column<bool>(type: "boolean", nullable: false),
                pause_id = table.Column<long>(type: "bigint", nullable: true),
                pause_due_date_changed_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                should_tell_requester = table.Column<bool>(type: "boolean", nullable: false),
                did_pass_requested = table.Column<bool>(type: "boolean", nullable: false),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false),
                stopped_repeat_anchor = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_interval = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_kind = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_scheduled_date = table.Column<DateOnly>(type: "date", nullable: true),
                stopped_repeat_unit = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_weekdays = table.Column<int[]>(type: "integer[]", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_date_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_date_changes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_date_changes_task_id",
            table: "date_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_date_changes_token",
            table: "date_changes",
            column: "token",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "date_changes");
    }
}
