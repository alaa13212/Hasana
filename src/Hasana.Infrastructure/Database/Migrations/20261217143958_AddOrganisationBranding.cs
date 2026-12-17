using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddOrganisationBranding : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "colour",
            table: "organisations",
            type: "character varying(7)",
            maxLength: 7,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "dark_colour",
            table: "organisations",
            type: "character varying(7)",
            maxLength: 7,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "dark_logo_id",
            table: "organisations",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "logo_id",
            table: "organisations",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "brand_logos",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                email_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                favicon_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                home_icon_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_brand_logos", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_organisations_dark_logo_id",
            table: "organisations",
            column: "dark_logo_id");

        migrationBuilder.CreateIndex(
            name: "ix_organisations_logo_id",
            table: "organisations",
            column: "logo_id");

        migrationBuilder.AddForeignKey(
            name: "fk_organisations_brand_logos_dark_logo_id",
            table: "organisations",
            column: "dark_logo_id",
            principalTable: "brand_logos",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_organisations_brand_logos_logo_id",
            table: "organisations",
            column: "logo_id",
            principalTable: "brand_logos",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_organisations_brand_logos_dark_logo_id",
            table: "organisations");

        migrationBuilder.DropForeignKey(
            name: "fk_organisations_brand_logos_logo_id",
            table: "organisations");

        migrationBuilder.DropTable(
            name: "brand_logos");

        migrationBuilder.DropIndex(
            name: "ix_organisations_dark_logo_id",
            table: "organisations");

        migrationBuilder.DropIndex(
            name: "ix_organisations_logo_id",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "colour",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "dark_colour",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "dark_logo_id",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "logo_id",
            table: "organisations");
    }
}
