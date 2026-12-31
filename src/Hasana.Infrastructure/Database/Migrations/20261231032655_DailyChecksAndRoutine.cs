using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class DailyChecksAndRoutine : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "has_daily_checks",
            table: "slack_connections",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "daily_routine_audience",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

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

        migrationBuilder.AddColumn<int[]>(
            name: "daily_routine_steps",
            table: "organisations",
            type: "integer[]",
            nullable: false,
            defaultValue: new int[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "daily_routine_team_ids",
            table: "organisations",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "daily_routine_unreminded_ids",
            table: "organisations",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<bool>(
            name: "is_daily_routine_on",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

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

        migrationBuilder.AddColumn<string>(
            name: "daily_check_channel",
            table: "inbox_items",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "daily_check_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "daily_checks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                channel_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                channel_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                reasons = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                leave_emoji = table.Column<string[]>(type: "text[]", nullable: false),
                skip_dates = table.Column<DateOnly[]>(type: "date[]", nullable: false),
                settled_on = table.Column<DateOnly>(type: "date", nullable: true),
                passed_over_on = table.Column<DateOnly>(type: "date", nullable: true),
                begun_on = table.Column<DateOnly>(type: "date", nullable: true),
                reported_accounts = table.Column<string[]>(type: "text[]", nullable: false),
                unanswered_messages = table.Column<int>(type: "integer", nullable: false),
                taken_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                next_try_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failures = table.Column<int>(type: "integer", nullable: false),
                did_last_run_fail = table.Column<bool>(type: "boolean", nullable: false),
                problem = table.Column<int>(type: "integer", nullable: true),
                is_problem_told = table.Column<bool>(type: "boolean", nullable: false),
                left_out = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_checks", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "daily_routine_days",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                outcome = table.Column<int>(type: "integer", nullable: false),
                is_done_said = table.Column<bool>(type: "boolean", nullable: false),
                is_reminded = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_routine_days", x => x.person_id);
                table.ForeignKey(
                    name: "fk_daily_routine_days_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "slack_ties",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                slack_user_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                account_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_slack_ties", x => x.id);
                table.ForeignKey(
                    name: "fk_slack_ties_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "todays_updates",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                text = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todays_updates", x => x.person_id);
                table.ForeignKey(
                    name: "fk_todays_updates_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_recipient_id",
            table: "notice_deliveries",
            column: "recipient_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_daily_check_id",
            table: "inbox_items",
            column: "daily_check_id");

        migrationBuilder.CreateIndex(
            name: "ix_daily_checks_channel_id",
            table: "daily_checks",
            column: "channel_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_slack_ties_person_id",
            table: "slack_ties",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_slack_ties_slack_user_id",
            table: "slack_ties",
            column: "slack_user_id",
            unique: true);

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

        migrationBuilder.DropTable(
            name: "daily_checks");

        migrationBuilder.DropTable(
            name: "daily_routine_days");

        migrationBuilder.DropTable(
            name: "slack_ties");

        migrationBuilder.DropTable(
            name: "todays_updates");

        migrationBuilder.DropIndex(
            name: "ix_notice_deliveries_recipient_id",
            table: "notice_deliveries");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_daily_check_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "has_daily_checks",
            table: "slack_connections");

        migrationBuilder.DropColumn(
            name: "daily_routine_audience",
            table: "organisations");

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
            name: "daily_routine_steps",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_team_ids",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_unreminded_ids",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "is_daily_routine_on",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "recipient_id",
            table: "notice_deliveries");

        migrationBuilder.DropColumn(
            name: "daily_check_channel",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "daily_check_id",
            table: "inbox_items");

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
