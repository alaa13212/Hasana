using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class UndoMerge : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_merge",
            table: "status_changes",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "merge_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                original_id = table.Column<long>(type: "bigint", nullable: false),
                added_like_person_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                removed_related_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                added_related_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false),
                cause_id = table.Column<Guid>(type: "uuid", nullable: true),
                added_dependencies = table.Column<string>(type: "jsonb", nullable: true),
                moved_places = table.Column<string>(type: "jsonb", nullable: true),
                removed_dependencies = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_merge_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_merge_changes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_merge_changes_task_id",
            table: "merge_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_merge_changes_token",
            table: "merge_changes",
            column: "token",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "merge_changes");

        migrationBuilder.DropColumn(
            name: "is_merge",
            table: "status_changes");
    }
}
