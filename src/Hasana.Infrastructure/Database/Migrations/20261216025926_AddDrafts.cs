using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDrafts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "draft_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "drafts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                text = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                based_on = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                is_task_closed_at_start = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                links = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_drafts", x => x.id);
                table.ForeignKey(
                    name: "fk_drafts_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_drafts_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attachments_draft_id",
            table: "attachments",
            column: "draft_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_task_id_kind",
            table: "drafts",
            columns: new[] { "author_id", "task_id", "kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_task_id",
            table: "drafts",
            column: "task_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_drafts_draft_id",
            table: "attachments",
            column: "draft_id",
            principalTable: "drafts",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_drafts_draft_id",
            table: "attachments");

        migrationBuilder.DropTable(
            name: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_attachments_draft_id",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "draft_id",
            table: "attachments");
    }
}
