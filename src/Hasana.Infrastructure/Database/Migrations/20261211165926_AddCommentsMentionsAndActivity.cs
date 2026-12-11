using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddCommentsMentionsAndActivity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "comments",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_comments", x => x.id);
                table.ForeignKey(
                    name: "fk_comments_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_comments_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_comments_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_activities",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                from = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                to = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                target_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_task_activities_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_activities_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "mentions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                comment_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                target_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_mentions", x => x.id);
                table.ForeignKey(
                    name: "fk_mentions_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_comments_author_id",
            table: "comments",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_deleted_by_id",
            table: "comments",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_task_id_created_at",
            table: "comments",
            columns: new[] { "task_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_mentions_comment_id",
            table: "mentions",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_mentions_kind_target_id",
            table: "mentions",
            columns: new[] { "kind", "target_id" });

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_actor_id",
            table: "task_activities",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_task_id_at",
            table: "task_activities",
            columns: new[] { "task_id", "at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "mentions");

        migrationBuilder.DropTable(
            name: "task_activities");

        migrationBuilder.DropTable(
            name: "comments");
    }
}
