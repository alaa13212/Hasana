using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TellOfReplacedDescriptions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "version",
            table: "project_description_revisions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "project_template_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "replaced_description_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "task_template_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "version",
            table: "goal_description_revisions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "version",
            table: "description_revisions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "template_description_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: true),
                template_task_id = table.Column<long>(type: "bigint", nullable: true),
                actor_id = table.Column<long>(type: "bigint", nullable: true),
                actor_kind = table.Column<int>(type: "integer", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_description_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_template_description_changes_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_template_description_changes_project_templates_project_temp",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_description_changes_task_template_tasks_template_t",
                    column: x => x.template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "replaced_descriptions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                editor_id = table.Column<Guid>(type: "uuid", nullable: true),
                task_revision_id = table.Column<long>(type: "bigint", nullable: true),
                project_revision_id = table.Column<long>(type: "bigint", nullable: true),
                goal_revision_id = table.Column<long>(type: "bigint", nullable: true),
                template_change_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_replaced_descriptions", x => x.id);
                table.ForeignKey(
                    name: "fk_replaced_descriptions_description_revisions_task_revision_id",
                    column: x => x.task_revision_id,
                    principalTable: "description_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_replaced_descriptions_goal_description_revisions_goal_revis",
                    column: x => x.goal_revision_id,
                    principalTable: "goal_description_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_replaced_descriptions_project_description_revisions_project",
                    column: x => x.project_revision_id,
                    principalTable: "project_description_revisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_replaced_descriptions_template_description_changes_template",
                    column: x => x.template_change_id,
                    principalTable: "template_description_changes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_project_template_id",
            table: "inbox_items",
            column: "project_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_replaced_description_id",
            table: "inbox_items",
            column: "replaced_description_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_task_template_id",
            table: "inbox_items",
            column: "task_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_replaced_descriptions_editor_id",
            table: "replaced_descriptions",
            column: "editor_id");

        migrationBuilder.CreateIndex(
            name: "ix_replaced_descriptions_goal_revision_id",
            table: "replaced_descriptions",
            column: "goal_revision_id");

        migrationBuilder.CreateIndex(
            name: "ix_replaced_descriptions_project_revision_id",
            table: "replaced_descriptions",
            column: "project_revision_id");

        migrationBuilder.CreateIndex(
            name: "ix_replaced_descriptions_task_revision_id",
            table: "replaced_descriptions",
            column: "task_revision_id");

        migrationBuilder.CreateIndex(
            name: "ix_replaced_descriptions_template_change_id",
            table: "replaced_descriptions",
            column: "template_change_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_description_changes_actor_id",
            table: "template_description_changes",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_description_changes_project_template_id_at",
            table: "template_description_changes",
            columns: new[] { "project_template_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_template_description_changes_template_task_id_at",
            table: "template_description_changes",
            columns: new[] { "template_task_id", "at" });

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_project_templates_project_template_id",
            table: "inbox_items",
            column: "project_template_id",
            principalTable: "project_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_replaced_descriptions_replaced_description_id",
            table: "inbox_items",
            column: "replaced_description_id",
            principalTable: "replaced_descriptions",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_task_templates_task_template_id",
            table: "inbox_items",
            column: "task_template_id",
            principalTable: "task_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_project_templates_project_template_id",
            table: "inbox_items");

        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_replaced_descriptions_replaced_description_id",
            table: "inbox_items");

        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_task_templates_task_template_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "replaced_descriptions");

        migrationBuilder.DropTable(
            name: "template_description_changes");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_project_template_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_replaced_description_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_task_template_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "version",
            table: "project_description_revisions");

        migrationBuilder.DropColumn(
            name: "project_template_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "replaced_description_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "task_template_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "version",
            table: "goal_description_revisions");

        migrationBuilder.DropColumn(
            name: "version",
            table: "description_revisions");
    }
}
