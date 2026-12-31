using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ListExpectedDeliverables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "last_assigned_by_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "last_assigned_by_id_before",
            table: "assignment_changes",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "expected_deliverables",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                kind_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                approver_id = table.Column<long>(type: "bigint", nullable: true),
                approver_team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_expected_deliverables", x => x.id);
                table.ForeignKey(
                    name: "fk_expected_deliverables_deliverable_kinds_kind_id",
                    column: x => x.kind_id,
                    principalTable: "deliverable_kinds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_expected_deliverables_people_approver_id",
                    column: x => x.approver_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_expected_deliverables_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_expected_deliverables_teams_approver_team_id",
                    column: x => x.approver_team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_last_assigned_by_id",
            table: "tasks",
            column: "last_assigned_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_approver_id",
            table: "expected_deliverables",
            column: "approver_id");

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_approver_team_id",
            table: "expected_deliverables",
            column: "approver_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_kind_id",
            table: "expected_deliverables",
            column: "kind_id");

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_task_id",
            table: "expected_deliverables",
            column: "task_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_people_last_assigned_by_id",
            table: "tasks",
            column: "last_assigned_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_last_assigned_by_id",
            table: "tasks");

        migrationBuilder.DropTable(
            name: "expected_deliverables");

        migrationBuilder.DropIndex(
            name: "ix_tasks_last_assigned_by_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "last_assigned_by_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "last_assigned_by_id_before",
            table: "assignment_changes");
    }
}
