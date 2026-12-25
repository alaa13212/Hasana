using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class IntakeRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "question_asked_by_id_before",
            table: "status_changes",
            newName: "question_asker_before_person_id");

        migrationBuilder.RenameColumn(
            name: "question_asked_by_id_before",
            table: "assignment_changes",
            newName: "question_asker_before_person_id");

        migrationBuilder.RenameColumn(
            name: "question_asked_by_id_after",
            table: "assignment_changes",
            newName: "question_asker_after_person_id");

        migrationBuilder.AddColumn<long>(
            name: "question_asked_by_team_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "question_asker_before_team_id",
            table: "status_changes",
            type: "bigint",
            nullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "rules",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "team_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "question_asker_before_team_id",
            table: "assignment_changes",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "question_asker_after_team_id",
            table: "assignment_changes",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_rules_team_id_position",
            table: "rules",
            columns: new[] { "team_id", "position" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_rules_one_holder",
            table: "rules",
            sql: "num_nonnulls(project_id, team_id) = 1");

        migrationBuilder.AddForeignKey(
            name: "fk_rules_teams_team_id",
            table: "rules",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_rules_teams_team_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_team_id_position",
            table: "rules");

        migrationBuilder.DropCheckConstraint(
            name: "ck_rules_one_holder",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "question_asked_by_team_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "question_asker_before_team_id",
            table: "status_changes");

        migrationBuilder.DropColumn(
            name: "team_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "question_asker_before_team_id",
            table: "assignment_changes");

        migrationBuilder.DropColumn(
            name: "question_asker_after_team_id",
            table: "assignment_changes");

        migrationBuilder.RenameColumn(
            name: "question_asker_before_person_id",
            table: "status_changes",
            newName: "question_asked_by_id_before");

        migrationBuilder.RenameColumn(
            name: "question_asker_before_person_id",
            table: "assignment_changes",
            newName: "question_asked_by_id_before");

        migrationBuilder.RenameColumn(
            name: "question_asker_after_person_id",
            table: "assignment_changes",
            newName: "question_asked_by_id_after");

        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "rules",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
