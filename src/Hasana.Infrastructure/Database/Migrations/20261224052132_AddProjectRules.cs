using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProjectRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "rule_id",
            table: "task_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "set_off_by_id",
            table: "task_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "set_off_by_kind",
            table: "task_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "rule_id",
            table: "project_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "rule_progress",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                rule_place = table.Column<int>(type: "integer", nullable: false),
                action_position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_progress", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "rules",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false),
                trigger_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                trigger_choice = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                trigger_section_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rules", x => x.id);
                table.ForeignKey(
                    name: "fk_rules_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rules_sections_trigger_section_id",
                    column: x => x.trigger_section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "rule_actions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_actions", x => x.id);
                table.ForeignKey(
                    name: "fk_rule_actions_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_actions_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_rule_id",
            table: "task_activities",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_set_off_by_id",
            table: "task_activities",
            column: "set_off_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_rule_id",
            table: "project_activities",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_rule_id_position",
            table: "rule_actions",
            columns: new[] { "rule_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_section_id",
            table: "rule_actions",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_project_id_position",
            table: "rules",
            columns: new[] { "project_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_section_id",
            table: "rules",
            column: "trigger_section_id");

        migrationBuilder.AddForeignKey(
            name: "fk_project_activities_rules_rule_id",
            table: "project_activities",
            column: "rule_id",
            principalTable: "rules",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_task_activities_people_set_off_by_id",
            table: "task_activities",
            column: "set_off_by_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_task_activities_rules_rule_id",
            table: "task_activities",
            column: "rule_id",
            principalTable: "rules",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_project_activities_rules_rule_id",
            table: "project_activities");

        migrationBuilder.DropForeignKey(
            name: "fk_task_activities_people_set_off_by_id",
            table: "task_activities");

        migrationBuilder.DropForeignKey(
            name: "fk_task_activities_rules_rule_id",
            table: "task_activities");

        migrationBuilder.DropTable(
            name: "rule_actions");

        migrationBuilder.DropTable(
            name: "rule_progress");

        migrationBuilder.DropTable(
            name: "rules");

        migrationBuilder.DropIndex(
            name: "ix_task_activities_rule_id",
            table: "task_activities");

        migrationBuilder.DropIndex(
            name: "ix_task_activities_set_off_by_id",
            table: "task_activities");

        migrationBuilder.DropIndex(
            name: "ix_project_activities_rule_id",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "rule_id",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "set_off_by_id",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "set_off_by_kind",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "rule_id",
            table: "project_activities");
    }
}
