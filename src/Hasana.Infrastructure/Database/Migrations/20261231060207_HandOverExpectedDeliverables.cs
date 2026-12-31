using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class HandOverExpectedDeliverables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "expected_carries",
            table: "inbox_items",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "expected_name",
            table: "inbox_items",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "attachment_id",
            table: "expected_deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deliverable_id",
            table: "expected_deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "not_needed_by_id",
            table: "expected_deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "not_needed_reason",
            table: "expected_deliverables",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "state",
            table: "expected_deliverables",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_attachment_id",
            table: "expected_deliverables",
            column: "attachment_id");

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_deliverable_id",
            table: "expected_deliverables",
            column: "deliverable_id");

        migrationBuilder.CreateIndex(
            name: "ix_expected_deliverables_not_needed_by_id",
            table: "expected_deliverables",
            column: "not_needed_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_expected_deliverables_attachments_attachment_id",
            table: "expected_deliverables",
            column: "attachment_id",
            principalTable: "attachments",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_expected_deliverables_deliverables_deliverable_id",
            table: "expected_deliverables",
            column: "deliverable_id",
            principalTable: "deliverables",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_expected_deliverables_people_not_needed_by_id",
            table: "expected_deliverables",
            column: "not_needed_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_expected_deliverables_attachments_attachment_id",
            table: "expected_deliverables");

        migrationBuilder.DropForeignKey(
            name: "fk_expected_deliverables_deliverables_deliverable_id",
            table: "expected_deliverables");

        migrationBuilder.DropForeignKey(
            name: "fk_expected_deliverables_people_not_needed_by_id",
            table: "expected_deliverables");

        migrationBuilder.DropIndex(
            name: "ix_expected_deliverables_attachment_id",
            table: "expected_deliverables");

        migrationBuilder.DropIndex(
            name: "ix_expected_deliverables_deliverable_id",
            table: "expected_deliverables");

        migrationBuilder.DropIndex(
            name: "ix_expected_deliverables_not_needed_by_id",
            table: "expected_deliverables");

        migrationBuilder.DropColumn(
            name: "expected_carries",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "expected_name",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "attachment_id",
            table: "expected_deliverables");

        migrationBuilder.DropColumn(
            name: "deliverable_id",
            table: "expected_deliverables");

        migrationBuilder.DropColumn(
            name: "not_needed_by_id",
            table: "expected_deliverables");

        migrationBuilder.DropColumn(
            name: "not_needed_reason",
            table: "expected_deliverables");

        migrationBuilder.DropColumn(
            name: "state",
            table: "expected_deliverables");
    }
}
