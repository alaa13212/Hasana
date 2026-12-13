using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAttachments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "revision",
            table: "review_verdicts",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "revision",
            table: "review_rounds",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "attachments",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                comment_id = table.Column<long>(type: "bigint", nullable: true),
                review_round_id = table.Column<long>(type: "bigint", nullable: true),
                decision_round_id = table.Column<long>(type: "bigint", nullable: true),
                is_draft = table.Column<bool>(type: "boolean", nullable: false),
                name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                storage_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                size = table.Column<long>(type: "bigint", nullable: false),
                added_by_id = table.Column<long>(type: "bigint", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_attachments", x => x.id);
                table.ForeignKey(
                    name: "fk_attachments_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_decision_rounds_decision_round_id",
                    column: x => x.decision_round_id,
                    principalTable: "decision_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_people_added_by_id",
                    column: x => x.added_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_attachments_review_rounds_review_round_id",
                    column: x => x.review_round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_added_by_id",
            table: "attachments",
            column: "added_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_comment_id",
            table: "attachments",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_decision_round_id",
            table: "attachments",
            column: "decision_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_review_round_id",
            table: "attachments",
            column: "review_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_storage_key",
            table: "attachments",
            column: "storage_key");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_task_id",
            table: "attachments",
            column: "task_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "attachments");

        migrationBuilder.DropColumn(
            name: "revision",
            table: "review_verdicts");

        migrationBuilder.DropColumn(
            name: "revision",
            table: "review_rounds");
    }
}
