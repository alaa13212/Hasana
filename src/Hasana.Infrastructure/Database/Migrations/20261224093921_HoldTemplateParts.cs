using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class HoldTemplateParts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.AddColumn<bool>(
            name: "is_milestone",
            table: "task_template_tasks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "repeat_interval",
            table: "task_template_tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "repeat_kind",
            table: "task_template_tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "repeat_unit",
            table: "task_template_tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int[]>(
            name: "repeat_weekdays",
            table: "task_template_tasks",
            type: "integer[]",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "task_template_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "task_template_task_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "template_dependencies",
            columns: table => new
            {
                blocking_task_id = table.Column<long>(type: "bigint", nullable: false),
                blocked_task_id = table.Column<long>(type: "bigint", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_dependencies", x => new { x.blocking_task_id, x.blocked_task_id });
                table.ForeignKey(
                    name: "fk_template_dependencies_task_template_tasks_blocked_task_id",
                    column: x => x.blocked_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_dependencies_task_template_tasks_blocking_task_id",
                    column: x => x.blocking_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_fields",
            columns: table => new
            {
                custom_field_id = table.Column<long>(type: "bigint", nullable: false),
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_fields", x => new { x.task_template_task_id, x.custom_field_id });
                table.ForeignKey(
                    name: "fk_template_task_fields_custom_field_options_option_id",
                    column: x => x.option_id,
                    principalTable: "custom_field_options",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_template_task_fields_custom_fields_custom_field_id",
                    column: x => x.custom_field_id,
                    principalTable: "custom_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_fields_task_template_tasks_task_template_task",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_followers",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_followers", x => new { x.task_template_task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_template_task_followers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_followers_task_template_tasks_task_template_t",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_projects",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_projects", x => new { x.task_template_task_id, x.project_id });
                table.ForeignKey(
                    name: "fk_template_task_projects_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_projects_task_template_tasks_task_template_ta",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_tags",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_tags", x => new { x.task_template_task_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_template_task_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_tags_task_template_tasks_task_template_task_id",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_task_template_id",
            table: "attachments",
            column: "task_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_task_template_task_id",
            table: "attachments",
            column: "task_template_task_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id, task_template_id) = 1");

        migrationBuilder.CreateIndex(
            name: "ix_template_dependencies_blocked_task_id",
            table: "template_dependencies",
            column: "blocked_task_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_fields_custom_field_id",
            table: "template_task_fields",
            column: "custom_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_fields_option_id",
            table: "template_task_fields",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_followers_person_id",
            table: "template_task_followers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_projects_project_id",
            table: "template_task_projects",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_tags_tag_id",
            table: "template_task_tags",
            column: "tag_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_task_template_tasks_task_template_task_id",
            table: "attachments",
            column: "task_template_task_id",
            principalTable: "task_template_tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_task_templates_task_template_id",
            table: "attachments",
            column: "task_template_id",
            principalTable: "task_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_task_template_tasks_task_template_task_id",
            table: "attachments");

        migrationBuilder.DropForeignKey(
            name: "fk_attachments_task_templates_task_template_id",
            table: "attachments");

        migrationBuilder.DropTable(
            name: "template_dependencies");

        migrationBuilder.DropTable(
            name: "template_task_fields");

        migrationBuilder.DropTable(
            name: "template_task_followers");

        migrationBuilder.DropTable(
            name: "template_task_projects");

        migrationBuilder.DropTable(
            name: "template_task_tags");

        migrationBuilder.DropIndex(
            name: "ix_attachments_task_template_id",
            table: "attachments");

        migrationBuilder.DropIndex(
            name: "ix_attachments_task_template_task_id",
            table: "attachments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "is_milestone",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "repeat_interval",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "repeat_kind",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "repeat_unit",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "repeat_weekdays",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "task_template_id",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "task_template_task_id",
            table: "attachments");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id) = 1");
    }
}
