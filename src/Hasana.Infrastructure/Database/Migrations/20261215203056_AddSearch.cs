using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddSearch : Migration
{
    private static readonly string[] SEARCHED_TABLES =
    [
        "tasks", "comments", "attachments", "review_verdicts", "deliverables", "decision_rounds", "decision_options", "task_field_values", "projects", "teams", "people",
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .Annotation("Npgsql:PostgresExtension:unaccent", ",,");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "teams",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "name_search_text",
            table: "tasks",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "tasks",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "task_field_values",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "review_verdicts",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "projects",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "people",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "deliverables",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "decision_rounds",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "decision_options",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "comments",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "attachments",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql("""
            CREATE FUNCTION hasana_unaccent(text) RETURNS text
            AS $$ SELECT unaccent('unaccent', $1) $$
            LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
            """);
        migrationBuilder.Sql("CREATE TEXT SEARCH DICTIONARY hasana_english_stem (TEMPLATE = snowball, Language = english)");
        migrationBuilder.Sql("CREATE TEXT SEARCH CONFIGURATION hasana_english (COPY = pg_catalog.english)");
        migrationBuilder.Sql("ALTER TEXT SEARCH CONFIGURATION hasana_english ALTER MAPPING REPLACE english_stem WITH hasana_english_stem");
        migrationBuilder.Sql("""
            CREATE FUNCTION hasana_prefix_query(text) RETURNS tsquery
            AS $$
                SELECT to_tsquery('hasana_english'::regconfig, string_agg('''' || replace(replace(hasana_unaccent(word), '\', '\\'), '''', '''''') || ''':*', ' | '))
                FROM unnest(string_to_array($1, ' ')) AS word
            $$
            LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
            """);
        foreach (string table in SEARCHED_TABLES)
        {
            migrationBuilder.Sql($"CREATE INDEX ix_{table}_search_text_words ON {table} USING gin (to_tsvector('hasana_english'::regconfig, hasana_unaccent(search_text)))");
            migrationBuilder.Sql($"CREATE INDEX ix_{table}_search_text_parts ON {table} USING gin (hasana_unaccent(search_text) gin_trgm_ops)");
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP FUNCTION hasana_prefix_query(text)");
        migrationBuilder.Sql("DROP FUNCTION hasana_unaccent(text) CASCADE");
        migrationBuilder.Sql("DROP TEXT SEARCH CONFIGURATION hasana_english");
        migrationBuilder.Sql("DROP TEXT SEARCH DICTIONARY hasana_english_stem");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "teams");

        migrationBuilder.DropColumn(
            name: "name_search_text",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "task_field_values");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "review_verdicts");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "people");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "decision_rounds");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "decision_options");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "comments");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "attachments");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");
    }
}
