using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddReviewStanding : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE FUNCTION hasana_working_days(timestamptz, timestamptz) RETURNS integer
            AS $$
                SELECT count(*)::integer
                FROM organisations AS workspace
                CROSS JOIN LATERAL generate_series(
                    ($1 AT TIME ZONE workspace.time_zone)::date + interval '1 day',
                    ($2 AT TIME ZONE workspace.time_zone)::date::timestamp,
                    interval '1 day') AS day
                WHERE extract(dow FROM day)::integer = ANY (workspace.work_week)
            $$
            LANGUAGE sql STABLE PARALLEL SAFE STRICT
            """);
        migrationBuilder.AddColumn<bool>(
            name: "has_stale_approval",
            table: "work_reviews",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "state",
            table: "work_reviews",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP FUNCTION hasana_working_days(timestamptz, timestamptz)");

        migrationBuilder.DropColumn(
            name: "has_stale_approval",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "state",
            table: "work_reviews");
    }
}
