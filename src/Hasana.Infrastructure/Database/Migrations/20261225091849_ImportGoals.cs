using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ImportGoals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "asana_gid",
            table: "goals",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "import_load_id",
            table: "goals",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "asana_goal_teams",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_goal_teams", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_goal_teams_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "asana_goals",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                goal_team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_goals", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_goals_asana_goal_teams_goal_team_id",
                    column: x => x.goal_team_id,
                    principalTable: "asana_goal_teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "asana_goal_connections",
            columns: table => new
            {
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_goal_connections", x => new { x.goal_id, x.gid });
                table.ForeignKey(
                    name: "fk_asana_goal_connections_asana_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "asana_goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "import_load_goals",
            columns: table => new
            {
                load_id = table.Column<long>(type: "bigint", nullable: false),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                is_done = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_load_goals", x => new { x.load_id, x.goal_id });
                table.ForeignKey(
                    name: "fk_import_load_goals_asana_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "asana_goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_goals_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_goals_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateIndex(
            name: "ix_goals_import_load_id_asana_gid",
            table: "goals",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_asana_goal_connections_gid",
            table: "asana_goal_connections",
            column: "gid");

        migrationBuilder.CreateIndex(
            name: "ix_asana_goal_teams_gid",
            table: "asana_goal_teams",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_goal_teams_team_id",
            table: "asana_goal_teams",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_goals_gid",
            table: "asana_goals",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_goals_goal_team_id",
            table: "asana_goals",
            column: "goal_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_goals_goal_id",
            table: "import_load_goals",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_goals_team_id",
            table: "import_load_goals",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_goals_import_loads_import_load_id",
            table: "goals",
            column: "import_load_id",
            principalTable: "import_loads",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_goals_import_loads_import_load_id",
            table: "goals");

        migrationBuilder.DropTable(
            name: "asana_goal_connections");

        migrationBuilder.DropTable(
            name: "import_load_goals");

        migrationBuilder.DropTable(
            name: "asana_goals");

        migrationBuilder.DropTable(
            name: "asana_goal_teams");

        migrationBuilder.DropIndex(
            name: "ix_goals_import_load_id_asana_gid",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "asana_gid",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "import_load_id",
            table: "goals");
    }
}
