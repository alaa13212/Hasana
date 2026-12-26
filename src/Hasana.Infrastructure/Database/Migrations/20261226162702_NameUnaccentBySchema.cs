using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <summary>
///     Names the schema of <c>unaccent</c> inside <c>hasana_unaccent</c>. pg_restore runs with an empty search path, where
///     the bare name is not found, so every search index built on the function was missing after a restore.
/// </summary>
internal partial class NameUnaccentBySchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $do$
            DECLARE home text := (SELECT extnamespace::regnamespace::text FROM pg_extension WHERE extname = 'unaccent');
            BEGIN
                EXECUTE format(
                    'CREATE OR REPLACE FUNCTION hasana_unaccent(text) RETURNS text AS %L LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT',
                    format(' SELECT %s.unaccent(%L, $1) ', home, home || '.unaccent'));
            END
            $do$
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION hasana_unaccent(text) RETURNS text
            AS $$ SELECT unaccent('unaccent', $1) $$
            LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
            """);
    }
}
