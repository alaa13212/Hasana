using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGoalStatusUpdates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "goal_result",
            table: "inbox_items",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "closing_update_id",
            table: "goals",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "status",
            table: "goal_activities",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "status_update_title",
            table: "goal_activities",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "goal_status_updates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                progress_current = table.Column<decimal>(type: "numeric", nullable: true),
                progress_measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                progress_measure_start = table.Column<decimal>(type: "numeric", nullable: true),
                progress_measure_target = table.Column<decimal>(type: "numeric", nullable: true),
                progress_measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                value = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                current_progress = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                next_steps = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_edited = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_status_updates", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_status_updates_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_status_updates_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "goal_status_update_likes",
            columns: table => new
            {
                status_update_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_status_update_likes", x => new { x.status_update_id, x.person_id });
                table.ForeignKey(
                    name: "fk_goal_status_update_likes_goal_status_updates_status_update_",
                    column: x => x.status_update_id,
                    principalTable: "goal_status_updates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_status_update_likes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_goals_closing_update_id",
            table: "goals",
            column: "closing_update_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_status_update_likes_person_id",
            table: "goal_status_update_likes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_status_updates_author_id",
            table: "goal_status_updates",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_status_updates_goal_id_posted_at",
            table: "goal_status_updates",
            columns: new[] { "goal_id", "posted_at" });

        migrationBuilder.AddForeignKey(
            name: "fk_goals_goal_status_updates_closing_update_id",
            table: "goals",
            column: "closing_update_id",
            principalTable: "goal_status_updates",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_goals_goal_status_updates_closing_update_id",
            table: "goals");

        migrationBuilder.DropTable(
            name: "goal_status_update_likes");

        migrationBuilder.DropTable(
            name: "goal_status_updates");

        migrationBuilder.DropIndex(
            name: "ix_goals_closing_update_id",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "goal_result",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "closing_update_id",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "status",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "status_update_title",
            table: "goal_activities");
    }
}
