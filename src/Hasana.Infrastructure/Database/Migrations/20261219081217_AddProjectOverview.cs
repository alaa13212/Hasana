using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProjectOverview : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "description",
            table: "projects",
            type: "character varying(100000)",
            maxLength: 100000,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "project_activities",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                from = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                to = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_project_activities_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_activities_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_description_revisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                activity_id = table.Column<long>(type: "bigint", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_description_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_project_description_revisions_project_activities_activity_id",
                    column: x => x.activity_id,
                    principalTable: "project_activities",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_project_id",
            table: "inbox_items",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_actor_id",
            table: "project_activities",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_project_id_at",
            table: "project_activities",
            columns: new[] { "project_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_project_description_revisions_activity_id",
            table: "project_description_revisions",
            column: "activity_id",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_projects_project_id",
            table: "inbox_items",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_projects_project_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "project_description_revisions");

        migrationBuilder.DropTable(
            name: "project_activities");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_project_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "description",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "inbox_items");
    }
}
