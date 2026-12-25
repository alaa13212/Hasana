using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class SlackMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "push_choices");

        migrationBuilder.DropIndex(
            name: "ix_notice_deliveries_push_device_id",
            table: "notice_deliveries");

        migrationBuilder.RenameColumn(
            name: "push_device_id",
            table: "notice_deliveries",
            newName: "receiver_id");

        migrationBuilder.AddColumn<bool>(
            name: "can_slack_name_private_work",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_slack_on",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "channel",
            table: "notice_deliveries",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "notice_choices",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                topic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notice_choices", x => new { x.person_id, x.channel, x.topic });
                table.ForeignKey(
                    name: "fk_notice_choices_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "slack_connections",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                workspace_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                workspace_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                encrypted_token = table.Column<string>(type: "text", nullable: false),
                client_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                encrypted_client_secret = table.Column<string>(type: "text", nullable: false),
                problem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                paused_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_slack_connections", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "slack_links",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                slack_user_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                is_refused = table.Column<bool>(type: "boolean", nullable: false),
                next_message_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_slack_links", x => x.id);
                table.ForeignKey(
                    name: "fk_slack_links_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_channel_receiver_id",
            table: "notice_deliveries",
            columns: new[] { "channel", "receiver_id" });

        migrationBuilder.CreateIndex(
            name: "ix_slack_links_person_id",
            table: "slack_links",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_slack_links_slack_user_id",
            table: "slack_links",
            column: "slack_user_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "notice_choices");

        migrationBuilder.DropTable(
            name: "slack_connections");

        migrationBuilder.DropTable(
            name: "slack_links");

        migrationBuilder.DropIndex(
            name: "ix_notice_deliveries_channel_receiver_id",
            table: "notice_deliveries");

        migrationBuilder.DropColumn(
            name: "can_slack_name_private_work",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "is_slack_on",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "channel",
            table: "notice_deliveries");

        migrationBuilder.RenameColumn(
            name: "receiver_id",
            table: "notice_deliveries",
            newName: "push_device_id");

        migrationBuilder.CreateTable(
            name: "push_choices",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                topic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_choices", x => new { x.person_id, x.topic });
                table.ForeignKey(
                    name: "fk_push_choices_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_push_device_id",
            table: "notice_deliveries",
            column: "push_device_id");
    }
}
