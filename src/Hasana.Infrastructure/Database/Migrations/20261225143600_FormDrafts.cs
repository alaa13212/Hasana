using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class FormDrafts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "pace",
            table: "forms",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "saved_at",
            table: "forms",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<long>(
            name: "saved_by_id",
            table: "forms",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<int>(
            name: "saves",
            table: "forms",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "drafts",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<string>(
            name: "answers",
            table: "drafts",
            type: "json",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "form_id",
            table: "drafts",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_forms_saved_by_id",
            table: "forms",
            column: "saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_form_id",
            table: "drafts",
            columns: new[] { "author_id", "form_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_form_id",
            table: "drafts",
            column: "form_id");

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_forms_form_id",
            table: "drafts",
            column: "form_id",
            principalTable: "forms",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_forms_people_saved_by_id",
            table: "forms",
            column: "saved_by_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_drafts_forms_form_id",
            table: "drafts");

        migrationBuilder.DropForeignKey(
            name: "fk_forms_people_saved_by_id",
            table: "forms");

        migrationBuilder.DropIndex(
            name: "ix_forms_saved_by_id",
            table: "forms");

        migrationBuilder.DropIndex(
            name: "ix_drafts_author_id_form_id",
            table: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_drafts_form_id",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "pace",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "saved_at",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "saved_by_id",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "saves",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "answers",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "form_id",
            table: "drafts");

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "drafts",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
