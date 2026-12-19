using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDeliverableKinds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "deliverable_kind_id",
            table: "review_types",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "kind_id",
            table: "deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "link",
            table: "deliverables",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "deliverable_kinds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                carries = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                link_host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                icon = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                is_offered = table.Column<bool>(type: "boolean", nullable: false),
                is_built_in = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deliverable_kinds", x => x.id);
                table.ForeignKey(
                    name: "fk_deliverable_kinds_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_review_types_deliverable_kind_id",
            table: "review_types",
            column: "deliverable_kind_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverables_kind_id",
            table: "deliverables",
            column: "kind_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverable_kinds_team_id",
            table: "deliverable_kinds",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_deliverables_deliverable_kinds_kind_id",
            table: "deliverables",
            column: "kind_id",
            principalTable: "deliverable_kinds",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_review_types_deliverable_kinds_deliverable_kind_id",
            table: "review_types",
            column: "deliverable_kind_id",
            principalTable: "deliverable_kinds",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_deliverables_deliverable_kinds_kind_id",
            table: "deliverables");

        migrationBuilder.DropForeignKey(
            name: "fk_review_types_deliverable_kinds_deliverable_kind_id",
            table: "review_types");

        migrationBuilder.DropTable(
            name: "deliverable_kinds");

        migrationBuilder.DropIndex(
            name: "ix_review_types_deliverable_kind_id",
            table: "review_types");

        migrationBuilder.DropIndex(
            name: "ix_deliverables_kind_id",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "deliverable_kind_id",
            table: "review_types");

        migrationBuilder.DropColumn(
            name: "kind_id",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "link",
            table: "deliverables");
    }
}
