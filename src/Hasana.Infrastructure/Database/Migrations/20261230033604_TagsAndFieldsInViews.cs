using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TagsAndFieldsInViews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<List<long>>(
            name: "field_ids",
            table: "saved_views",
            type: "bigint[]",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.AddColumn<bool>(
            name: "has_tags_hidden",
            table: "saved_views",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "field_ids",
            table: "saved_views");

        migrationBuilder.DropColumn(
            name: "has_tags_hidden",
            table: "saved_views");
    }
}
