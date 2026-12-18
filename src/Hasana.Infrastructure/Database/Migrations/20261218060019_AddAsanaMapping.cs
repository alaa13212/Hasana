using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAsanaMapping : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "asana_project_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "mapping_rows",
            table: "inbox_items",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "asana_users",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                email = table.Column<string>(type: "text", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                is_guest = table.Column<bool>(type: "boolean", nullable: false),
                arrival = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "project_mappings",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                asana_team_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                sign_off = table.Column<int>(type: "integer", nullable: false),
                decided_by_id = table.Column<long>(type: "bigint", nullable: true),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_mappings", x => x.project_id);
                table.ForeignKey(
                    name: "fk_project_mappings_asana_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "asana_projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_mappings_people_decided_by_id",
                    column: x => x.decided_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_project_mappings_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_asana_project_id",
            table: "inbox_items",
            column: "asana_project_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_users_gid",
            table: "asana_users",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_project_mappings_decided_by_id",
            table: "project_mappings",
            column: "decided_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_mappings_team_id",
            table: "project_mappings",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_asana_projects_asana_project_id",
            table: "inbox_items",
            column: "asana_project_id",
            principalTable: "asana_projects",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_asana_projects_asana_project_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "asana_users");

        migrationBuilder.DropTable(
            name: "project_mappings");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_asana_project_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "asana_project_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "mapping_rows",
            table: "inbox_items");
    }
}
