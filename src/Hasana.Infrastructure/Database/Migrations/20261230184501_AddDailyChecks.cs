using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDailyChecks : Migration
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
                settled_on = table.Column<DateOnly>(type: "date", nullable: true),
                passed_over_on = table.Column<DateOnly>(type: "date", nullable: true),
                begun_on = table.Column<DateOnly>(type: "date", nullable: true),
                reported_accounts = table.Column<string[]>(type: "text[]", nullable: false),
                unanswered_messages = table.Column<int>(type: "integer", nullable: false),
                taken_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                next_try_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failures = table.Column<int>(type: "integer", nullable: false),
                did_last_run_fail = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_checks", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_daily_checks_channel_id",
            table: "daily_checks",
            column: "channel_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "daily_checks");

        migrationBuilder.DropColumn(
            name: "has_daily_checks",
            table: "slack_connections");
    }
}
