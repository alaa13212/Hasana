using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTeamSource : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "team_source",
            table: "organisations",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "group_mappings",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                group = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_group_mappings", x => x.id);
                table.ForeignKey(
                    name: "fk_group_mappings_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "seen_groups",
            columns: table => new
            {
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_seen_groups", x => x.name);
            });

        migrationBuilder.CreateIndex(
            name: "ix_group_mappings_group_team_id",
            table: "group_mappings",
            columns: new[] { "group", "team_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_group_mappings_team_id",
            table: "group_mappings",
            column: "team_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "group_mappings");

        migrationBuilder.DropTable(
            name: "seen_groups");

        migrationBuilder.DropColumn(
            name: "team_source",
            table: "organisations");
    }
}
