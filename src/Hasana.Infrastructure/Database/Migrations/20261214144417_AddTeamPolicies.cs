using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTeamPolicies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "triage_target_working_days",
            table: "teams",
            type: "integer",
            nullable: false,
            defaultValue: 2);

        migrationBuilder.CreateTable(
            name: "team_policy_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                policy = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                from = table.Column<string[]>(type: "text[]", nullable: false),
                to = table.Column<string[]>(type: "text[]", nullable: false),
                changed_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_team_policy_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_team_policy_changes_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_team_policy_changes_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_team_policy_changes_changed_by_id",
            table: "team_policy_changes",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_team_policy_changes_team_id_changed_at",
            table: "team_policy_changes",
            columns: new[] { "team_id", "changed_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "team_policy_changes");

        migrationBuilder.DropColumn(
            name: "triage_target_working_days",
            table: "teams");
    }
}
