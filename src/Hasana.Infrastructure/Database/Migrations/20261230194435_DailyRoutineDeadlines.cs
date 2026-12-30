using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class DailyRoutineDeadlines : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<TimeOnly>(
            name: "daily_routine_deadline",
            table: "organisations",
            type: "time without time zone",
            nullable: false,
            defaultValue: new TimeOnly(0, 0, 0));

        migrationBuilder.AddColumn<DateOnly>(
            name: "daily_routine_reminded_on",
            table: "organisations",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "daily_routine_reminder",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateOnly[]>(
            name: "daily_routine_skip_dates",
            table: "organisations",
            type: "date[]",
            nullable: false,
            defaultValue: new DateOnly[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "daily_routine_unreminded_ids",
            table: "organisations",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AlterColumn<long>(
            name: "inbox_item_id",
            table: "notice_deliveries",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "recipient_id",
            table: "notice_deliveries",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<bool>(
            name: "is_reminded",
            table: "daily_routine_days",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_recipient_id",
            table: "notice_deliveries",
            column: "recipient_id");

        migrationBuilder.AddForeignKey(
            name: "fk_notice_deliveries_people_recipient_id",
            table: "notice_deliveries",
            column: "recipient_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_notice_deliveries_people_recipient_id",
            table: "notice_deliveries");

        migrationBuilder.DropIndex(
            name: "ix_notice_deliveries_recipient_id",
            table: "notice_deliveries");

        migrationBuilder.DropColumn(
            name: "daily_routine_deadline",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_reminded_on",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_reminder",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_skip_dates",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_unreminded_ids",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "recipient_id",
            table: "notice_deliveries");

        migrationBuilder.DropColumn(
            name: "is_reminded",
            table: "daily_routine_days");

        migrationBuilder.AlterColumn<long>(
            name: "inbox_item_id",
            table: "notice_deliveries",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
