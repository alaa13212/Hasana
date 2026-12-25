using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class SearchGoalsAndForms : Migration
{
    private static readonly string[] SEARCHED_TABLES = ["goals", "forms"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "name_search_text",
            table: "goals",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "goals",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "forms",
            type: "text",
            nullable: false,
            defaultValue: "");

        foreach (string table in SEARCHED_TABLES)
        {
            migrationBuilder.Sql($"CREATE INDEX ix_{table}_search_text_words ON {table} USING gin (to_tsvector('hasana_english'::regconfig, hasana_unaccent(search_text)))");
            migrationBuilder.Sql($"CREATE INDEX ix_{table}_search_text_parts ON {table} USING gin (hasana_unaccent(search_text) gin_trgm_ops)");
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "name_search_text",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "forms");
    }
}
