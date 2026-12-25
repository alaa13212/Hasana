using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AppreciationNotices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "seen_at",
            table: "appreciations",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "appreciation_news",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                giver_id = table.Column<long>(type: "bigint", nullable: false),
                recipient_id = table.Column<long>(type: "bigint", nullable: false),
                told_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appreciation_news", x => new { x.task_id, x.giver_id, x.recipient_id });
                table.ForeignKey(
                    name: "fk_appreciation_news_people_giver_id",
                    column: x => x.giver_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appreciation_news_people_recipient_id",
                    column: x => x.recipient_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appreciation_news_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_appreciation_news_giver_id",
            table: "appreciation_news",
            column: "giver_id");

        migrationBuilder.CreateIndex(
            name: "ix_appreciation_news_recipient_id",
            table: "appreciation_news",
            column: "recipient_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "appreciation_news");

        migrationBuilder.DropColumn(
            name: "seen_at",
            table: "appreciations");
    }
}
