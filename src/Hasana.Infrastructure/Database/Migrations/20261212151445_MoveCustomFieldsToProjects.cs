using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class MoveCustomFieldsToProjects : Migration
{
    private const string INDEX_NAMES_OF_A_PROJECT = "CREATE UNIQUE INDEX ix_custom_fields_project_id_lower_name ON custom_fields (project_id, lower(name))";

    /// <summary>
    ///     Replaces each workspace-wide field with a copy in every project that lists a top-level task holding a value for it, in the task
    ///     or a subtask, moving the values and chosen options to the copies. A field without values gets a copy off the list of every
    ///     project. A copy whose name its project already has, ignoring case, gets a number after it.
    /// </summary>
    private const string COPY_FIELDS_INTO_PROJECTS = """
        DO $$
        DECLARE
            listing record;
            old_option record;
            field_copy_id bigint;
            option_copy_id bigint;
            copy_name text;
            suffix text;
            attempt int;
        BEGIN
            CREATE TEMP TABLE field_places AS
            WITH RECURSIVE ancestors AS (
                SELECT v.task_id, v.custom_field_id AS field_id, t.id AS ancestor_id, t.parent_id, t.project_id
                FROM task_field_values v JOIN tasks t ON t.id = v.task_id
                UNION ALL
                SELECT a.task_id, a.field_id, t.id, t.parent_id, t.project_id
                FROM ancestors a JOIN tasks t ON t.id = a.parent_id
            )
            SELECT a.task_id, a.field_id, h.project_id FROM ancestors a JOIN task_homes h ON h.task_id = a.ancestor_id WHERE a.parent_id IS NULL
            UNION
            SELECT task_id, field_id, project_id FROM ancestors WHERE parent_id IS NULL;

            CREATE TEMP TABLE field_copies (source_id bigint, project_id bigint, copy_id bigint);
            CREATE TEMP TABLE option_copies (source_id bigint, project_id bigint, copy_id bigint);

            FOR listing IN
                SELECT f.id AS field_id, f.name, f.kind, placed.project_id, placed.is_off_list
                FROM (
                    SELECT DISTINCT field_id, project_id, false AS is_off_list FROM field_places
                    UNION ALL
                    SELECT unused.id, projects.id, true FROM custom_fields unused CROSS JOIN projects
                    WHERE NOT EXISTS (SELECT 1 FROM field_places WHERE field_places.field_id = unused.id)
                ) placed JOIN custom_fields f ON f.id = placed.field_id
                ORDER BY placed.project_id, placed.is_off_list, f.id
            LOOP
                copy_name := listing.name;
                attempt := 1;
                WHILE EXISTS (SELECT 1 FROM custom_fields WHERE project_id = listing.project_id AND lower(name) = lower(copy_name)) LOOP
                    attempt := attempt + 1;
                    suffix := ' (' || attempt || ')';
                    copy_name := left(listing.name, 200 - length(suffix)) || suffix;
                END LOOP;

                INSERT INTO custom_fields (project_id, name, kind, position, is_off_list)
                VALUES (listing.project_id, copy_name, listing.kind,
                        (SELECT count(*) + 1 FROM custom_fields WHERE project_id = listing.project_id), listing.is_off_list)
                RETURNING id INTO field_copy_id;
                INSERT INTO field_copies VALUES (listing.field_id, listing.project_id, field_copy_id);

                FOR old_option IN SELECT id, name, position FROM custom_field_options WHERE custom_field_id = listing.field_id ORDER BY position, id LOOP
                    INSERT INTO custom_field_options (custom_field_id, name, position)
                    VALUES (field_copy_id, old_option.name, old_option.position)
                    RETURNING id INTO option_copy_id;
                    INSERT INTO option_copies VALUES (old_option.id, listing.project_id, option_copy_id);
                END LOOP;
            END LOOP;

            INSERT INTO task_field_values (task_id, custom_field_id, text, number, option_id)
            SELECT v.task_id, c.copy_id, v.text, v.number, o.copy_id
            FROM task_field_values v
            JOIN field_places p ON p.task_id = v.task_id AND p.field_id = v.custom_field_id
            JOIN field_copies c ON c.source_id = v.custom_field_id AND c.project_id = p.project_id
            LEFT JOIN option_copies o ON o.source_id = v.option_id AND o.project_id = p.project_id;

            DELETE FROM task_field_values WHERE custom_field_id IN (SELECT id FROM custom_fields WHERE project_id IS NULL);
            DELETE FROM custom_fields WHERE project_id IS NULL;
            DROP TABLE field_places, field_copies, option_copies;
        END $$
        """;

    private const string NUMBER_NAMES_SHARED_ACROSS_PROJECTS =
        "UPDATE custom_fields SET name = left(name, 180) || ' (' || id || ')' WHERE id NOT IN (SELECT min(id) FROM custom_fields GROUP BY name)";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_custom_fields_name",
            table: "custom_fields");

        migrationBuilder.AddColumn<bool>(
            name: "is_off_list",
            table: "custom_fields",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "position",
            table: "custom_fields",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "custom_fields",
            type: "bigint",
            nullable: true);

        migrationBuilder.Sql(INDEX_NAMES_OF_A_PROJECT);
        migrationBuilder.Sql(COPY_FIELDS_INTO_PROJECTS);

        migrationBuilder.AlterColumn<long>(
            name: "project_id",
            table: "custom_fields",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_custom_fields_project_id_position",
            table: "custom_fields",
            columns: new[] { "project_id", "position" });

        migrationBuilder.AddForeignKey(
            name: "fk_custom_fields_projects_project_id",
            table: "custom_fields",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_custom_fields_projects_project_id",
            table: "custom_fields");

        migrationBuilder.DropIndex(
            name: "ix_custom_fields_project_id_position",
            table: "custom_fields");

        migrationBuilder.DropColumn(
            name: "is_off_list",
            table: "custom_fields");

        migrationBuilder.DropColumn(
            name: "position",
            table: "custom_fields");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "custom_fields");

        migrationBuilder.Sql(NUMBER_NAMES_SHARED_ACROSS_PROJECTS);

        migrationBuilder.CreateIndex(
            name: "ix_custom_fields_name",
            table: "custom_fields",
            column: "name",
            unique: true);
    }
}
