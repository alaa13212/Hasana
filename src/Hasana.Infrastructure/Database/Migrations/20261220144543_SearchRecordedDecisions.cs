using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class SearchRecordedDecisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "what_search_text",
            table: "recorded_decisions",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql("CREATE INDEX ix_recorded_decisions_search_text_words ON recorded_decisions USING gin (to_tsvector('hasana_english'::regconfig, hasana_unaccent(search_text)))");
        migrationBuilder.Sql("CREATE INDEX ix_recorded_decisions_search_text_parts ON recorded_decisions USING gin (hasana_unaccent(search_text) gin_trgm_ops)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX ix_recorded_decisions_search_text_parts");
        migrationBuilder.Sql("DROP INDEX ix_recorded_decisions_search_text_words");

        migrationBuilder.DropColumn(
            name: "what_search_text",
            table: "recorded_decisions");
    }
}
