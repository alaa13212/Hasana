using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAsanaCrawl : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "refused_items",
            table: "inbox_items",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "asana_imports",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token = table.Column<string>(type: "text", nullable: false),
                token_ending = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                token_saved_by_id = table.Column<long>(type: "bigint", nullable: false),
                token_saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                workspace_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                workspace_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                state = table.Column<int>(type: "integer", nullable: false),
                run = table.Column<int>(type: "integer", nullable: false),
                slice = table.Column<int>(type: "integer", nullable: false),
                round = table.Column<int>(type: "integer", nullable: false),
                started_by_id = table.Column<long>(type: "bigint", nullable: true),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                fetched_in_run = table.Column<int>(type: "integer", nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                waits_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                problem = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_imports", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_imports_people_token_saved_by_id",
                    column: x => x.token_saved_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asana_projects",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                is_excluded = table.Column<bool>(type: "boolean", nullable: false),
                is_unavailable = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_projects", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "raw_items",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                kind = table.Column<int>(type: "integer", nullable: false),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                storage_key = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                is_stored = table.Column<bool>(type: "boolean", nullable: false),
                pending_key = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: true),
                next_page = table.Column<string>(type: "text", nullable: true),
                is_refused = table.Column<bool>(type: "boolean", nullable: false),
                round = table.Column<int>(type: "integer", nullable: false),
                is_fetched = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_raw_items", x => x.id);
                table.ForeignKey(
                    name: "fk_raw_items_asana_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "asana_projects",
                    principalColumn: "id");
            });

        migrationBuilder.CreateIndex(
            name: "ix_asana_imports_token_saved_by_id",
            table: "asana_imports",
            column: "token_saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_projects_gid",
            table: "asana_projects",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_gid",
            table: "raw_items",
            column: "gid");

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_pending_key",
            table: "raw_items",
            column: "pending_key");

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_project_id_path",
            table: "raw_items",
            columns: new[] { "project_id", "path" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_round_is_fetched_kind",
            table: "raw_items",
            columns: new[] { "round", "is_fetched", "kind" });

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_storage_key",
            table: "raw_items",
            column: "storage_key");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "asana_imports");

        migrationBuilder.DropTable(
            name: "raw_items");

        migrationBuilder.DropTable(
            name: "asana_projects");

        migrationBuilder.DropColumn(
            name: "refused_items",
            table: "inbox_items");
    }
}
