using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class GroupViews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "group_by",
            table: "saved_views",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddColumn<long>(
            name: "group_field_id",
            table: "saved_views",
            type: "bigint",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "group_by",
            table: "saved_views");

        migrationBuilder.DropColumn(
            name: "group_field_id",
            table: "saved_views");
    }
}
