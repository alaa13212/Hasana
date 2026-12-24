using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGoals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "goal_year_start_month",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<long>(
            name: "goal_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "goals",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                owner_id = table.Column<long>(type: "bigint", nullable: true),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                period_ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                period_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                period_number = table.Column<int>(type: "integer", nullable: false),
                period_starts_on = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goals", x => x.id);
                table.ForeignKey(
                    name: "fk_goals_people_owner_id",
                    column: x => x.owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goals_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "goal_activities",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: true),
                actor_kind = table.Column<int>(type: "integer", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                from_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                to_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                from_owner_id = table.Column<long>(type: "bigint", nullable: true),
                to_owner_id = table.Column<long>(type: "bigint", nullable: true),
                from_period_ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                from_period_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                from_period_number = table.Column<int>(type: "integer", nullable: true),
                from_period_starts_on = table.Column<DateOnly>(type: "date", nullable: true),
                to_period_ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                to_period_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                to_period_number = table.Column<int>(type: "integer", nullable: true),
                to_period_starts_on = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_activities_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_activities_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goal_activities_people_from_owner_id",
                    column: x => x.from_owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goal_activities_people_to_owner_id",
                    column: x => x.to_owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "goal_description_revisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                activity_id = table.Column<long>(type: "bigint", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_description_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_description_revisions_goal_activities_activity_id",
                    column: x => x.activity_id,
                    principalTable: "goal_activities",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_goal_id",
            table: "inbox_items",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_actor_id",
            table: "goal_activities",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_from_owner_id",
            table: "goal_activities",
            column: "from_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_goal_id_at",
            table: "goal_activities",
            columns: new[] { "goal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_to_owner_id",
            table: "goal_activities",
            column: "to_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_description_revisions_activity_id",
            table: "goal_description_revisions",
            column: "activity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goals_owner_id",
            table: "goals",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_goals_team_id",
            table: "goals",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_goals_goal_id",
            table: "inbox_items",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_goals_goal_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "goal_description_revisions");

        migrationBuilder.DropTable(
            name: "goal_activities");

        migrationBuilder.DropTable(
            name: "goals");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_goal_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "goal_year_start_month",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "goal_id",
            table: "inbox_items");
    }
}
