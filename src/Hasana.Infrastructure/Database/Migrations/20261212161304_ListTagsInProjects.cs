using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ListTagsInProjects : Migration
{
    /// <summary>Puts every task of a tag on the oldest tag of its name, ignoring case, and removes the others.</summary>
    private const string MERGE_TAGS_THAT_DIFFER_IN_CASE = """
        CREATE TEMP TABLE tag_merges AS SELECT id AS old_id, min(id) OVER (PARTITION BY lower(name)) AS kept_id FROM tags;
        INSERT INTO task_tags (task_id, tag_id)
        SELECT t.task_id, m.kept_id FROM task_tags t JOIN tag_merges m ON m.old_id = t.tag_id WHERE m.old_id <> m.kept_id
        ON CONFLICT DO NOTHING;
        DELETE FROM tags WHERE id IN (SELECT old_id FROM tag_merges WHERE old_id <> kept_id);
        DROP TABLE tag_merges;
        """;

    private const string INDEX_TAG_NAMES = "CREATE UNIQUE INDEX ix_tags_lower_name ON tags (lower(name))";

    private const string KEEP_THE_COLOURS_SHOWN_BEFORE = "UPDATE tags SET colour = id % 8";

    /// <summary>
    ///     Gives each project the tags of the tasks it lists and of their subtasks at any depth, and each project that owns a
    ///     top-level task its tags too.
    /// </summary>
    private const string LIST_TAGS_IN_PROJECTS = """
        WITH RECURSIVE ancestors AS (
            SELECT tt.tag_id, t.id AS ancestor_id, t.parent_id, t.project_id FROM task_tags tt JOIN tasks t ON t.id = tt.task_id
            UNION
            SELECT a.tag_id, t.id, t.parent_id, t.project_id FROM ancestors a JOIN tasks t ON t.id = a.parent_id
        )
        INSERT INTO project_tags (project_id, tag_id)
        SELECT h.project_id, a.tag_id FROM ancestors a JOIN task_homes h ON h.task_id = a.ancestor_id WHERE a.parent_id IS NULL
        UNION
        SELECT project_id, tag_id FROM ancestors WHERE parent_id IS NULL
        """;

    private const string NAME_THE_TAGS_OF_ACTIVITY = """
        UPDATE task_activities a SET target_id = t.id FROM tags t
        WHERE a.kind IN ('TagAdded', 'TagRemoved') AND lower(t.name) = lower(coalesce(a."to", a."from"))
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_tags_name",
            table: "tags");

        migrationBuilder.AddColumn<int>(
            name: "colour",
            table: "tags",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "project_tags",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_tags", x => new { x.project_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_project_tags_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_project_tags_tag_id",
            table: "project_tags",
            column: "tag_id");

        migrationBuilder.Sql(MERGE_TAGS_THAT_DIFFER_IN_CASE);
        migrationBuilder.Sql(INDEX_TAG_NAMES);
        migrationBuilder.Sql(KEEP_THE_COLOURS_SHOWN_BEFORE);
        migrationBuilder.Sql(LIST_TAGS_IN_PROJECTS);
        migrationBuilder.Sql(NAME_THE_TAGS_OF_ACTIVITY);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "project_tags");

        migrationBuilder.Sql("DROP INDEX ix_tags_lower_name");

        migrationBuilder.DropColumn(
            name: "colour",
            table: "tags");

        migrationBuilder.CreateIndex(
            name: "ix_tags_name",
            table: "tags",
            column: "name",
            unique: true);
    }
}
