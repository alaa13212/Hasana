using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddInboxItemRounds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "inbox_item_decision_rounds",
            columns: table => new
            {
                inbox_item_id = table.Column<long>(type: "bigint", nullable: false),
                decision_round_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_item_decision_rounds", x => new { x.inbox_item_id, x.decision_round_id });
                table.ForeignKey(
                    name: "fk_inbox_item_decision_rounds_decision_rounds_decision_round_id",
                    column: x => x.decision_round_id,
                    principalTable: "decision_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_item_decision_rounds_inbox_items_inbox_item_id",
                    column: x => x.inbox_item_id,
                    principalTable: "inbox_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "inbox_item_review_rounds",
            columns: table => new
            {
                inbox_item_id = table.Column<long>(type: "bigint", nullable: false),
                review_round_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_item_review_rounds", x => new { x.inbox_item_id, x.review_round_id });
                table.ForeignKey(
                    name: "fk_inbox_item_review_rounds_inbox_items_inbox_item_id",
                    column: x => x.inbox_item_id,
                    principalTable: "inbox_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_item_review_rounds_review_rounds_review_round_id",
                    column: x => x.review_round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_item_decision_rounds_decision_round_id",
            table: "inbox_item_decision_rounds",
            column: "decision_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_item_review_rounds_review_round_id",
            table: "inbox_item_review_rounds",
            column: "review_round_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "inbox_item_decision_rounds");

        migrationBuilder.DropTable(
            name: "inbox_item_review_rounds");
    }
}
