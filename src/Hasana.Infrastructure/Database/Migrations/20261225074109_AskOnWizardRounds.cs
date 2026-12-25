using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AskOnWizardRounds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "wizard_round_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "task_wizard_rounds",
            columns: table => new
            {
                attachment_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_wizard_rounds", x => x.attachment_id);
                table.ForeignKey(
                    name: "fk_task_wizard_rounds_attachments_attachment_id",
                    column: x => x.attachment_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_wizard_rounds_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "wizard_asks",
            columns: table => new
            {
                round_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                asked_by_id = table.Column<long>(type: "bigint", nullable: false),
                asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_asks", x => new { x.round_id, x.person_id });
                table.ForeignKey(
                    name: "fk_wizard_asks_people_asked_by_id",
                    column: x => x.asked_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_asks_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_asks_task_wizard_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "task_wizard_rounds",
                    principalColumn: "attachment_id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_asks_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_wizard_round_id",
            table: "inbox_items",
            column: "wizard_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_wizard_rounds_task_id",
            table: "task_wizard_rounds",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_asks_asked_by_id",
            table: "wizard_asks",
            column: "asked_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_asks_person_id",
            table: "wizard_asks",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_asks_task_id",
            table: "wizard_asks",
            column: "task_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_task_wizard_rounds_wizard_round_id",
            table: "inbox_items",
            column: "wizard_round_id",
            principalTable: "task_wizard_rounds",
            principalColumn: "attachment_id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_task_wizard_rounds_wizard_round_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "wizard_asks");

        migrationBuilder.DropTable(
            name: "task_wizard_rounds");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_wizard_round_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "wizard_round_id",
            table: "inbox_items");
    }
}
