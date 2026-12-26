using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class IndexHotReads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_tasks_deleted_at",
            table: "tasks",
            column: "deleted_at",
            filter: "deleted_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_target_id",
            table: "task_activities",
            column: "target_id",
            filter: "kind = 'MergedInto'");

        migrationBuilder.CreateIndex(
            name: "ix_comments_deleted_at",
            table: "comments",
            column: "deleted_at",
            filter: "deleted_at IS NOT NULL");

        migrationBuilder.Sql("CREATE INDEX ix_tasks_name_search_text_words ON tasks USING gin (to_tsvector('hasana_english'::regconfig, hasana_unaccent(name_search_text)))");
        migrationBuilder.Sql("CREATE INDEX ix_tasks_name_search_text_parts ON tasks USING gin (hasana_unaccent(name_search_text) gin_trgm_ops)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX ix_tasks_name_search_text_words");
        migrationBuilder.Sql("DROP INDEX ix_tasks_name_search_text_parts");

        migrationBuilder.DropIndex(
            name: "ix_tasks_deleted_at",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_task_activities_target_id",
            table: "task_activities");

        migrationBuilder.DropIndex(
            name: "ix_comments_deleted_at",
            table: "comments");
    }
}
