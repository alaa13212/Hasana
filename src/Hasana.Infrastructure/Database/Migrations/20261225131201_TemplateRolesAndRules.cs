using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TemplateRolesAndRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "pk_rule_gone_names",
            table: "rule_gone_names");

        migrationBuilder.DropColumn(
            name: "option_names",
            table: "project_template_fields");

        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "task_templates",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "project_template_id",
            table: "task_templates",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "assignee_role_id",
            table: "task_template_tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "trigger_role_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long[]>(
            name: "follower_role_ids",
            table: "rule_run_actions",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long>(
            name: "role_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_filled_by_team",
            table: "rule_gone_names",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long[]>(
            name: "follower_role_ids",
            table: "rule_actions",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long>(
            name: "role_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "should_complete_on_approval",
            table: "project_templates",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "should_count_stale_approvals",
            table: "project_templates",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "should_require_merge",
            table: "project_templates",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "id",
            table: "project_template_fields",
            type: "bigint",
            nullable: false,
            defaultValueSql: "nextval('custom_fields_id_seq')",
            oldClrType: typeof(long),
            oldType: "bigint")
            .OldAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

        migrationBuilder.AddPrimaryKey(
            name: "pk_rule_gone_names",
            table: "rule_gone_names",
            columns: new[] { "thing", "thing_id", "project_id" });

        migrationBuilder.CreateTable(
            name: "project_template_field_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('custom_field_options_id_seq')"),
                project_template_field_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_field_options", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_field_options_project_template_fields_proj",
                    column: x => x.project_template_field_id,
                    principalTable: "project_template_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false),
                content = table.Column<string>(type: "jsonb", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                saved_by_id = table.Column<long>(type: "bigint", nullable: false),
                saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_parts", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_parts_people_saved_by_id",
                    column: x => x.saved_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_template_parts_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_required_reviewers",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_required_reviewers", x => new { x.project_template_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_template_required_reviewers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_required_reviewers_project_templates_proje",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_roles",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_roles", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_roles_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_own_fields",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                field_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_own_fields", x => new { x.task_template_task_id, x.field_id });
                table.ForeignKey(
                    name: "fk_template_task_own_fields_project_template_field_options_opt",
                    column: x => x.option_id,
                    principalTable: "project_template_field_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_own_fields_project_template_fields_field_id",
                    column: x => x.field_id,
                    principalTable: "project_template_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_own_fields_task_template_tasks_task_template_",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_project_template_id",
            table: "task_templates",
            column: "project_template_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_task_templates_one_owner",
            table: "task_templates",
            sql: "num_nonnulls(project_id, project_template_id) = 1");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_assignee_role_id",
            table: "task_template_tasks",
            column: "assignee_role_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_field_options_project_template_field_id_po",
            table: "project_template_field_options",
            columns: new[] { "project_template_field_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_parts_project_template_id_kind_position",
            table: "project_template_parts",
            columns: new[] { "project_template_id", "kind", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_parts_saved_by_id",
            table: "project_template_parts",
            column: "saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_required_reviewers_person_id",
            table: "project_template_required_reviewers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_roles_project_template_id_position",
            table: "project_template_roles",
            columns: new[] { "project_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_template_task_own_fields_field_id",
            table: "template_task_own_fields",
            column: "field_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_own_fields_option_id",
            table: "template_task_own_fields",
            column: "option_id");

        migrationBuilder.AddForeignKey(
            name: "fk_task_template_tasks_project_template_roles_assignee_role_id",
            table: "task_template_tasks",
            column: "assignee_role_id",
            principalTable: "project_template_roles",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_task_templates_project_templates_project_template_id",
            table: "task_templates",
            column: "project_template_id",
            principalTable: "project_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_task_template_tasks_project_template_roles_assignee_role_id",
            table: "task_template_tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_task_templates_project_templates_project_template_id",
            table: "task_templates");

        migrationBuilder.DropTable(
            name: "project_template_parts");

        migrationBuilder.DropTable(
            name: "project_template_required_reviewers");

        migrationBuilder.DropTable(
            name: "project_template_roles");

        migrationBuilder.DropTable(
            name: "template_task_own_fields");

        migrationBuilder.DropTable(
            name: "project_template_field_options");

        migrationBuilder.DropIndex(
            name: "ix_task_templates_project_template_id",
            table: "task_templates");

        migrationBuilder.DropCheckConstraint(
            name: "ck_task_templates_one_owner",
            table: "task_templates");

        migrationBuilder.DropIndex(
            name: "ix_task_template_tasks_assignee_role_id",
            table: "task_template_tasks");

        migrationBuilder.DropPrimaryKey(
            name: "pk_rule_gone_names",
            table: "rule_gone_names");

        migrationBuilder.DropColumn(
            name: "project_template_id",
            table: "task_templates");

        migrationBuilder.DropColumn(
            name: "assignee_role_id",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "trigger_role_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "follower_role_ids",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "role_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "is_filled_by_team",
            table: "rule_gone_names");

        migrationBuilder.DropColumn(
            name: "follower_role_ids",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "role_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "should_complete_on_approval",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "should_count_stale_approvals",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "should_require_merge",
            table: "project_templates");

        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "task_templates",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "id",
            table: "project_template_fields",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldDefaultValueSql: "nextval('custom_fields_id_seq')")
            .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

        migrationBuilder.AddColumn<string[]>(
            name: "option_names",
            table: "project_template_fields",
            type: "text[]",
            nullable: false,
            defaultValue: new string[0]);

        migrationBuilder.AddPrimaryKey(
            name: "pk_rule_gone_names",
            table: "rule_gone_names",
            columns: new[] { "thing", "thing_id" });
    }
}
