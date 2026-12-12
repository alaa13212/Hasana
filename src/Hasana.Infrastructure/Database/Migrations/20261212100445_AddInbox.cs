using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddInbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "inbox_items",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                recipient_id = table.Column<long>(type: "bigint", nullable: false),
                queue = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                comment_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                snoozed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_items", x => x.id);
                table.ForeignKey(
                    name: "fk_inbox_items_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inbox_items_people_recipient_id",
                    column: x => x.recipient_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_actor_id",
            table: "inbox_items",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_comment_id",
            table: "inbox_items",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_recipient_id_queue_created_at",
            table: "inbox_items",
            columns: new[] { "recipient_id", "queue", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_task_id",
            table: "inbox_items",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_team_id",
            table: "inbox_items",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "inbox_items");
    }
}
