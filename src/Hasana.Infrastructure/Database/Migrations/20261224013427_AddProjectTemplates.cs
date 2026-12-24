using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProjectTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_saved_views_page_project_id_team_id_owner_id",
            table: "saved_views");

        migrationBuilder.AddColumn<long>(
            name: "project_template_id",
            table: "saved_views",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "project_templates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                project_visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                description = table.Column<string>(type: "text", nullable: false),
                shift_mode = table.Column<int>(type: "integer", nullable: false),
                status_cadence = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_by_id = table.Column<long>(type: "bigint", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_templates", x => x.id);
                table.ForeignKey(
                    name: "fk_project_templates_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_templates_people_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_templates_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_fields",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                option_names = table.Column<string[]>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_fields", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_fields_project_templates_project_template_",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_members",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_members", x => new { x.project_template_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_template_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_members_project_templates_project_template",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_portfolios",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_portfolios", x => new { x.project_template_id, x.portfolio_id });
                table.ForeignKey(
                    name: "fk_project_template_portfolios_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_portfolios_project_templates_project_templ",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_sections_project_templates_project_templat",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_tags",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_tags", x => new { x.project_template_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_project_template_tags_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_page_project_id_project_template_id_team_id_own",
            table: "saved_views",
            columns: new[] { "page", "project_id", "project_template_id", "team_id", "owner_id" },
            unique: true,
            filter: "is_default")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_project_template_id",
            table: "saved_views",
            column: "project_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_fields_project_template_id_position",
            table: "project_template_fields",
            columns: new[] { "project_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_members_person_id",
            table: "project_template_members",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_portfolios_portfolio_id",
            table: "project_template_portfolios",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_sections_project_template_id_position",
            table: "project_template_sections",
            columns: new[] { "project_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_tags_tag_id",
            table: "project_template_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_changed_by_id",
            table: "project_templates",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_created_by_id",
            table: "project_templates",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_team_id",
            table: "project_templates",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_saved_views_project_templates_project_template_id",
            table: "saved_views",
            column: "project_template_id",
            principalTable: "project_templates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_saved_views_project_templates_project_template_id",
            table: "saved_views");

        migrationBuilder.DropTable(
            name: "project_template_fields");

        migrationBuilder.DropTable(
            name: "project_template_members");

        migrationBuilder.DropTable(
            name: "project_template_portfolios");

        migrationBuilder.DropTable(
            name: "project_template_sections");

        migrationBuilder.DropTable(
            name: "project_template_tags");

        migrationBuilder.DropTable(
            name: "project_templates");

        migrationBuilder.DropIndex(
            name: "ix_saved_views_page_project_id_project_template_id_team_id_own",
            table: "saved_views");

        migrationBuilder.DropIndex(
            name: "ix_saved_views_project_template_id",
            table: "saved_views");

        migrationBuilder.DropColumn(
            name: "project_template_id",
            table: "saved_views");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_page_project_id_team_id_owner_id",
            table: "saved_views",
            columns: new[] { "page", "project_id", "team_id", "owner_id" },
            unique: true,
            filter: "is_default")
            .Annotation("Npgsql:NullsDistinct", false);
    }
}
