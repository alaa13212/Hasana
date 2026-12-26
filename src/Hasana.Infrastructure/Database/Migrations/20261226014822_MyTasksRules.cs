using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class MyTasksRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_rules_one_holder",
            table: "rules");

        migrationBuilder.AddColumn<long>(
            name: "person_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_rules_person_id_position",
            table: "rules",
            columns: new[] { "person_id", "position" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_rules_one_holder",
            table: "rules",
            sql: "num_nonnulls(project_id, team_id, person_id) = 1");

        migrationBuilder.AddForeignKey(
            name: "fk_rules_people_person_id",
            table: "rules",
            column: "person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_rules_people_person_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_person_id_position",
            table: "rules");

        migrationBuilder.DropCheckConstraint(
            name: "ck_rules_one_holder",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "person_id",
            table: "rules");

        migrationBuilder.AddCheckConstraint(
            name: "ck_rules_one_holder",
            table: "rules",
            sql: "num_nonnulls(project_id, team_id) = 1");
    }
}
