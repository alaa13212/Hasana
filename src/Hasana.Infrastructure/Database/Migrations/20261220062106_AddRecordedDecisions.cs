using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRecordedDecisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "recorded_decision_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "recorded_decisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                what = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                why = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                decided_on = table.Column<DateOnly>(type: "date", nullable: false),
                listed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                withdrawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                withdrawn_by_id = table.Column<long>(type: "bigint", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decisions", x => x.id);
                table.ForeignKey(
                    name: "fk_recorded_decisions_people_withdrawn_by_id",
                    column: x => x.withdrawn_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_recorded_decisions_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decision_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                from_what = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                from_why = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: true),
                from_decided_on = table.Column<DateOnly>(type: "date", nullable: true),
                from_deciders = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                linked_task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                unlinked_task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                attachment_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decision_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_recorded_decision_changes_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_recorded_decision_changes_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decision_deciders",
            columns: table => new
            {
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decision_deciders", x => new { x.decision_id, x.person_id });
                table.ForeignKey(
                    name: "fk_recorded_decision_deciders_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_recorded_decision_deciders_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decision_tasks",
            columns: table => new
            {
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decision_tasks", x => new { x.decision_id, x.task_id });
                table.ForeignKey(
                    name: "fk_recorded_decision_tasks_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_recorded_decision_tasks_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_recorded_decision_id",
            table: "attachments",
            column: "recorded_decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_changes_actor_id",
            table: "recorded_decision_changes",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_changes_decision_id",
            table: "recorded_decision_changes",
            column: "decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_deciders_person_id",
            table: "recorded_decision_deciders",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_tasks_task_id",
            table: "recorded_decision_tasks",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decisions_project_id_listed_at",
            table: "recorded_decisions",
            columns: new[] { "project_id", "listed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decisions_withdrawn_by_id",
            table: "recorded_decisions",
            column: "withdrawn_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_recorded_decisions_recorded_decision_id",
            table: "attachments",
            column: "recorded_decision_id",
            principalTable: "recorded_decisions",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_recorded_decisions_recorded_decision_id",
            table: "attachments");

        migrationBuilder.DropTable(
            name: "recorded_decision_changes");

        migrationBuilder.DropTable(
            name: "recorded_decision_deciders");

        migrationBuilder.DropTable(
            name: "recorded_decision_tasks");

        migrationBuilder.DropTable(
            name: "recorded_decisions");

        migrationBuilder.DropIndex(
            name: "ix_attachments_recorded_decision_id",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "recorded_decision_id",
            table: "attachments");
    }
}
