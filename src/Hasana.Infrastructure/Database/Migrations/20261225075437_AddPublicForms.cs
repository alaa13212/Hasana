using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPublicForms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_open",
            table: "forms");

        migrationBuilder.AddColumn<bool>(
            name: "is_outside",
            table: "tasks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "can_open_forms_to_anyone",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "audience",
            table: "forms",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "email_ask",
            table: "forms",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "link_key",
            table: "forms",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<int>(
            name: "name_ask",
            table: "forms",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<long>(
            name: "added_by_id",
            table: "attachments",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.CreateIndex(
            name: "ix_forms_link_key",
            table: "forms",
            column: "link_key",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_forms_link_key",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "is_outside",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "can_open_forms_to_anyone",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "audience",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "email_ask",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "link_key",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "name_ask",
            table: "forms");

        migrationBuilder.AddColumn<bool>(
            name: "is_open",
            table: "forms",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "added_by_id",
            table: "attachments",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
