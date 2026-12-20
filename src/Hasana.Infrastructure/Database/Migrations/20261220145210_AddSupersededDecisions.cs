using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddSupersededDecisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long[]>(
            name: "superseded_decision_ids",
            table: "recorded_decision_changes",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "superseded_request_ids",
            table: "recorded_decision_changes",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "unsuperseded_decision_ids",
            table: "recorded_decision_changes",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "unsuperseded_request_ids",
            table: "recorded_decision_changes",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.CreateTable(
            name: "superseded_decisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                earlier_decision_id = table.Column<long>(type: "bigint", nullable: true),
                request_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_superseded_decisions", x => x.id);
                table.CheckConstraint("ck_superseded_decisions_one_earlier", "(earlier_decision_id IS NULL) <> (request_id IS NULL)");
                table.ForeignKey(
                    name: "fk_superseded_decisions_decision_requests_request_id",
                    column: x => x.request_id,
                    principalTable: "decision_requests",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_superseded_decisions_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_superseded_decisions_recorded_decisions_earlier_decision_id",
                    column: x => x.earlier_decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_superseded_decisions_decision_id",
            table: "superseded_decisions",
            column: "decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_superseded_decisions_earlier_decision_id",
            table: "superseded_decisions",
            column: "earlier_decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_superseded_decisions_request_id",
            table: "superseded_decisions",
            column: "request_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "superseded_decisions");

        migrationBuilder.DropColumn(
            name: "superseded_decision_ids",
            table: "recorded_decision_changes");

        migrationBuilder.DropColumn(
            name: "superseded_request_ids",
            table: "recorded_decision_changes");

        migrationBuilder.DropColumn(
            name: "unsuperseded_decision_ids",
            table: "recorded_decision_changes");

        migrationBuilder.DropColumn(
            name: "unsuperseded_request_ids",
            table: "recorded_decision_changes");
    }
}
