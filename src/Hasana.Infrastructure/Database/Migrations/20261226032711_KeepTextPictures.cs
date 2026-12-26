using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class KeepTextPictures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.AddColumn<long>(
            name: "goal_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_text_picture",
            table: "attachments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "left_text_at",
            table: "attachments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "project_template_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_attachments_goal_id",
            table: "attachments",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_left_text_at",
            table: "attachments",
            column: "left_text_at");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_project_template_id",
            table: "attachments",
            column: "project_template_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id, task_template_id, private_note_id, goal_id, project_template_id) = 1");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_goals_goal_id",
            table: "attachments",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_project_templates_project_template_id",
            table: "attachments",
            column: "project_template_id",
            principalTable: "project_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_goals_goal_id",
            table: "attachments");

        migrationBuilder.DropForeignKey(
            name: "fk_attachments_project_templates_project_template_id",
            table: "attachments");

        migrationBuilder.DropIndex(
            name: "ix_attachments_goal_id",
            table: "attachments");

        migrationBuilder.DropIndex(
            name: "ix_attachments_left_text_at",
            table: "attachments");

        migrationBuilder.DropIndex(
            name: "ix_attachments_project_template_id",
            table: "attachments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "goal_id",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "is_text_picture",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "left_text_at",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "project_template_id",
            table: "attachments");

        migrationBuilder.AddCheckConstraint(
            name: "ck_attachments_one_owner",
            table: "attachments",
            sql: "num_nonnulls(task_id, project_id, form_id, task_template_id, private_note_id) = 1");
    }
}
