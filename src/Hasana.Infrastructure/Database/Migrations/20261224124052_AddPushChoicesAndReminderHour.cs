using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPushChoicesAndReminderHour : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_push_on",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<int>(
            name: "reminder_hour",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 8);

        migrationBuilder.AddColumn<bool>(
            name: "should_wait_for_reminder_hour",
            table: "notice_deliveries",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "taken_until",
            table: "notice_deliveries",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "push_choices",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                topic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_choices", x => new { x.person_id, x.topic });
                table.ForeignKey(
                    name: "fk_push_choices_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "push_choices");

        migrationBuilder.DropColumn(
            name: "is_push_on",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "reminder_hour",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "should_wait_for_reminder_hour",
            table: "notice_deliveries");

        migrationBuilder.DropColumn(
            name: "taken_until",
            table: "notice_deliveries");
    }
}
