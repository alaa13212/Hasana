using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class RuleFixing : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_custom_field_options_option_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_custom_fields_field_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_people_person_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_projects_project_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_sections_section_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_tags_tag_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_teams_team_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_custom_field_options_option_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_custom_fields_field_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_people_person_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_projects_project_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_sections_section_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_tags_tag_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_teams_team_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_custom_field_options_trigger_option_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_custom_fields_trigger_field_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_people_trigger_person_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_sections_trigger_section_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_tags_trigger_tag_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_teams_trigger_team_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_field_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_option_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_person_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_section_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_tag_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_team_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_field_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_option_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_person_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_project_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_section_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_tag_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_team_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_field_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_option_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_person_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_project_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_section_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_tag_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_team_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "has_section",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "has_section",
            table: "rule_actions");

        migrationBuilder.AddColumn<string>(
            name: "health",
            table: "rules",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "rule_gone_names",
            columns: table => new
            {
                thing = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                thing_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_gone_names", x => new { x.thing, x.thing_id });
            });

        migrationBuilder.CreateTable(
            name: "rule_gone_projects",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                visibility = table.Column<int>(type: "integer", nullable: false),
                member_ids = table.Column<long[]>(type: "bigint[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_gone_projects", x => x.project_id);
                table.ForeignKey(
                    name: "fk_rule_gone_projects_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_namings",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                thing = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                thing_id = table.Column<long>(type: "bigint", nullable: false),
                is_needed_to_run = table.Column<bool>(type: "boolean", nullable: false),
                fault = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_namings", x => new { x.rule_id, x.thing, x.thing_id });
                table.ForeignKey(
                    name: "fk_rule_namings_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_seats",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_seats", x => new { x.rule_id, x.person_id });
                table.ForeignKey(
                    name: "fk_rule_seats_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_seats_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_seats_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_rule_gone_names_project_id",
            table: "rule_gone_names",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_gone_projects_team_id",
            table: "rule_gone_projects",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_namings_thing_thing_id",
            table: "rule_namings",
            columns: new[] { "thing", "thing_id" });

        migrationBuilder.CreateIndex(
            name: "ix_rule_seats_person_id",
            table: "rule_seats",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_seats_team_id",
            table: "rule_seats",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "rule_gone_names");

        migrationBuilder.DropTable(
            name: "rule_gone_projects");

        migrationBuilder.DropTable(
            name: "rule_namings");

        migrationBuilder.DropTable(
            name: "rule_seats");

        migrationBuilder.DropColumn(
            name: "health",
            table: "rules");

        migrationBuilder.AddColumn<bool>(
            name: "has_section",
            table: "rule_run_actions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "has_section",
            table: "rule_actions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_field_id",
            table: "rules",
            column: "trigger_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_option_id",
            table: "rules",
            column: "trigger_option_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_person_id",
            table: "rules",
            column: "trigger_person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_section_id",
            table: "rules",
            column: "trigger_section_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_tag_id",
            table: "rules",
            column: "trigger_tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_team_id",
            table: "rules",
            column: "trigger_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_field_id",
            table: "rule_run_actions",
            column: "field_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_option_id",
            table: "rule_run_actions",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_person_id",
            table: "rule_run_actions",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_project_id",
            table: "rule_run_actions",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_section_id",
            table: "rule_run_actions",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_tag_id",
            table: "rule_run_actions",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_team_id",
            table: "rule_run_actions",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_field_id",
            table: "rule_actions",
            column: "field_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_option_id",
            table: "rule_actions",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_person_id",
            table: "rule_actions",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_project_id",
            table: "rule_actions",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_section_id",
            table: "rule_actions",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_tag_id",
            table: "rule_actions",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_team_id",
            table: "rule_actions",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_custom_field_options_option_id",
            table: "rule_actions",
            column: "option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_custom_fields_field_id",
            table: "rule_actions",
            column: "field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_people_person_id",
            table: "rule_actions",
            column: "person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_projects_project_id",
            table: "rule_actions",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_sections_section_id",
            table: "rule_actions",
            column: "section_id",
            principalTable: "sections",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_tags_tag_id",
            table: "rule_actions",
            column: "tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_teams_team_id",
            table: "rule_actions",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_custom_field_options_option_id",
            table: "rule_run_actions",
            column: "option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_custom_fields_field_id",
            table: "rule_run_actions",
            column: "field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_people_person_id",
            table: "rule_run_actions",
            column: "person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_projects_project_id",
            table: "rule_run_actions",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_sections_section_id",
            table: "rule_run_actions",
            column: "section_id",
            principalTable: "sections",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_tags_tag_id",
            table: "rule_run_actions",
            column: "tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_teams_team_id",
            table: "rule_run_actions",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_custom_field_options_trigger_option_id",
            table: "rules",
            column: "trigger_option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_custom_fields_trigger_field_id",
            table: "rules",
            column: "trigger_field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_people_trigger_person_id",
            table: "rules",
            column: "trigger_person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_sections_trigger_section_id",
            table: "rules",
            column: "trigger_section_id",
            principalTable: "sections",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_tags_trigger_tag_id",
            table: "rules",
            column: "trigger_tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_teams_trigger_team_id",
            table: "rules",
            column: "trigger_team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }
}
