using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPush : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "status_update_comment_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "verdict_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "notice_deliveries",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                inbox_item_id = table.Column<long>(type: "bigint", nullable: false),
                push_device_id = table.Column<long>(type: "bigint", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                failing_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notice_deliveries", x => x.id);
                table.ForeignKey(
                    name: "fk_notice_deliveries_inbox_items_inbox_item_id",
                    column: x => x.inbox_item_id,
                    principalTable: "inbox_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "push_devices",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                browser_key = table.Column<Guid>(type: "uuid", nullable: false),
                address = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                public_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                secret = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                browser = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                system = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                turned_on_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_devices", x => x.id);
                table.ForeignKey(
                    name: "fk_push_devices_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "push_key_pairs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                public_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                encrypted_private_key = table.Column<string>(type: "text", nullable: false),
                contact = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_key_pairs", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_status_update_comment_id",
            table: "inbox_items",
            column: "status_update_comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_verdict_id",
            table: "inbox_items",
            column: "verdict_id");

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_due_at",
            table: "notice_deliveries",
            column: "due_at");

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_inbox_item_id",
            table: "notice_deliveries",
            column: "inbox_item_id");

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_push_device_id",
            table: "notice_deliveries",
            column: "push_device_id");

        migrationBuilder.CreateIndex(
            name: "ix_push_devices_address",
            table: "push_devices",
            column: "address",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_devices_browser_key",
            table: "push_devices",
            column: "browser_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_devices_person_id",
            table: "push_devices",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_review_verdicts_verdict_id",
            table: "inbox_items",
            column: "verdict_id",
            principalTable: "review_verdicts",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_status_update_comments_status_update_comment_id",
            table: "inbox_items",
            column: "status_update_comment_id",
            principalTable: "status_update_comments",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_review_verdicts_verdict_id",
            table: "inbox_items");

        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_status_update_comments_status_update_comment_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "notice_deliveries");

        migrationBuilder.DropTable(
            name: "push_devices");

        migrationBuilder.DropTable(
            name: "push_key_pairs");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_status_update_comment_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_verdict_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "status_update_comment_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "verdict_id",
            table: "inbox_items");
    }
}
