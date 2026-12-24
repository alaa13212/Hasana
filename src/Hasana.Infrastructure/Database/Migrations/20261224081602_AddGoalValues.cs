using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGoalValues : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "line",
            table: "goals",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "line_started_at",
            table: "goals",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<string>(
            name: "measure_kind",
            table: "goals",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<decimal>(
            name: "measure_start",
            table: "goals",
            type: "numeric",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "measure_target",
            table: "goals",
            type: "numeric",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<string>(
            name: "measure_unit",
            table: "goals",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "from_measure_kind",
            table: "goal_activities",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "from_measure_start",
            table: "goal_activities",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "from_measure_target",
            table: "goal_activities",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "from_measure_unit",
            table: "goal_activities",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "to_measure_kind",
            table: "goal_activities",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "to_measure_start",
            table: "goal_activities",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "to_measure_target",
            table: "goal_activities",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "to_measure_unit",
            table: "goal_activities",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "goal_values",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                line = table.Column<int>(type: "integer", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                number = table.Column<decimal>(type: "numeric", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_values", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_values_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_values_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_goal_values_goal_id_at",
            table: "goal_values",
            columns: new[] { "goal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_goal_values_person_id",
            table: "goal_values",
            column: "person_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "goal_values");

        migrationBuilder.DropColumn(
            name: "line",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "line_started_at",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "measure_kind",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "measure_start",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "measure_target",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "measure_unit",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "from_measure_kind",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "from_measure_start",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "from_measure_target",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "from_measure_unit",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_measure_kind",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_measure_start",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_measure_target",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_measure_unit",
            table: "goal_activities");
    }
}
