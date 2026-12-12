using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ListTagsInProjects : Migration
{
    private const string INDEX_TAG_NAMES = "CREATE UNIQUE INDEX ix_tags_lower_name ON tags (lower(name))";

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

        migrationBuilder.Sql(INDEX_TAG_NAMES);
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
