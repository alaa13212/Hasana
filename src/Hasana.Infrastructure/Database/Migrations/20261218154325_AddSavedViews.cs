using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddSavedViews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "saved_views",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                page = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                owner_id = table.Column<long>(type: "bigint", nullable: true),
                layout = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                completion_filter = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                window_days = table.Column<int>(type: "integer", nullable: true),
                since = table.Column<DateOnly>(type: "date", nullable: true),
                filter_text = table.Column<string>(type: "text", nullable: true),
                sort = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                is_sort_descending = table.Column<bool>(type: "boolean", nullable: false),
                is_done_grouped = table.Column<bool>(type: "boolean", nullable: false),
                queue = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_views", x => x.id);
                table.ForeignKey(
                    name: "fk_saved_views_people_owner_id",
                    column: x => x.owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_views_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_views_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_owner_id",
            table: "saved_views",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_page_project_id_team_id_owner_id",
            table: "saved_views",
            columns: new[] { "page", "project_id", "team_id", "owner_id" },
            unique: true,
            filter: "is_default")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_project_id",
            table: "saved_views",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_team_id",
            table: "saved_views",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "saved_views");
    }
}
