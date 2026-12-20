using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddStatusUpdates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "kind",
            table: "inbox_items",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30);

        migrationBuilder.CreateTable(
            name: "status_updates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                current_progress = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                next_steps = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_edited = table.Column<bool>(type: "boolean", nullable: false),
                is_imported = table.Column<bool>(type: "boolean", nullable: false),
                progress_task_count = table.Column<int>(type: "integer", nullable: true),
                progress_completed_task_count = table.Column<int>(type: "integer", nullable: true),
                progress_milestone_count = table.Column<int>(type: "integer", nullable: true),
                progress_reached_milestone_count = table.Column<int>(type: "integer", nullable: true),
                progress_late_task_count = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_status_updates", x => x.id);
                table.ForeignKey(
                    name: "fk_status_updates_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_status_updates_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_status_updates_author_id",
            table: "status_updates",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_updates_project_id_posted_at",
            table: "status_updates",
            columns: new[] { "project_id", "posted_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "status_updates");

        migrationBuilder.AlterColumn<string>(
            name: "kind",
            table: "inbox_items",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(40)",
            oldMaxLength: 40);
    }
}
