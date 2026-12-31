using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class CarryExpectedDeliverablesInTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "approver_kind",
            table: "expected_deliverables",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "template_expected_deliverables",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                approver_role_id = table.Column<long>(type: "bigint", nullable: true),
                kind_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                approver_kind = table.Column<int>(type: "integer", nullable: true),
                approver_id = table.Column<long>(type: "bigint", nullable: true),
                approver_team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_expected_deliverables", x => x.id);
                table.ForeignKey(
                    name: "fk_template_expected_deliverables_deliverable_kinds_kind_id",
                    column: x => x.kind_id,
                    principalTable: "deliverable_kinds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_template_expected_deliverables_people_approver_id",
                    column: x => x.approver_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_template_expected_deliverables_project_template_roles_appro",
                    column: x => x.approver_role_id,
                    principalTable: "project_template_roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_template_expected_deliverables_task_template_tasks_task_tem",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_expected_deliverables_teams_approver_team_id",
                    column: x => x.approver_team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_template_expected_deliverables_approver_id",
            table: "template_expected_deliverables",
            column: "approver_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_expected_deliverables_approver_role_id",
            table: "template_expected_deliverables",
            column: "approver_role_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_expected_deliverables_approver_team_id",
            table: "template_expected_deliverables",
            column: "approver_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_expected_deliverables_kind_id",
            table: "template_expected_deliverables",
            column: "kind_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_expected_deliverables_task_template_task_id",
            table: "template_expected_deliverables",
            column: "task_template_task_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "template_expected_deliverables");

        migrationBuilder.DropColumn(
            name: "approver_kind",
            table: "expected_deliverables");
    }
}
