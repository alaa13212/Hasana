using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class SearchPortfolios : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "search_text",
            table: "portfolios",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql("CREATE INDEX ix_portfolios_search_text_words ON portfolios USING gin (to_tsvector('hasana_english'::regconfig, hasana_unaccent(search_text)))");
        migrationBuilder.Sql("CREATE INDEX ix_portfolios_search_text_parts ON portfolios USING gin (hasana_unaccent(search_text) gin_trgm_ops)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX ix_portfolios_search_text_parts");
        migrationBuilder.Sql("DROP INDEX ix_portfolios_search_text_words");

        migrationBuilder.DropColumn(
            name: "search_text",
            table: "portfolios");
    }
}
