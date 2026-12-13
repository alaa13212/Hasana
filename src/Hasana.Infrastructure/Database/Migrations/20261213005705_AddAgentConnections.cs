using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAgentConnections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "task_activities",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "agent_connection_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "inbox_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "comments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "agent_clients",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                client_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                blocked_hosts = table.Column<string[]>(type: "text[]", nullable: false),
                return_addresses = table.Column<string[]>(type: "text[]", nullable: false),
                is_metadata_document = table.Column<bool>(type: "boolean", nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                blocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agent_clients", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "agent_connections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                agent_client_id = table.Column<long>(type: "bigint", nullable: false),
                return_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                access = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                resource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                access_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                access_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                refresh_family_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                refresh_secret_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                encrypted_provider_token = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agent_connections", x => x.id);
                table.ForeignKey(
                    name: "fk_agent_connections_agent_clients_agent_client_id",
                    column: x => x.agent_client_id,
                    principalTable: "agent_clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_agent_connections_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "agent_authorization_codes",
            columns: table => new
            {
                hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                agent_client_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                return_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                code_challenge = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                access = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                resource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                encrypted_provider_token = table.Column<string>(type: "text", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                connection_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agent_authorization_codes", x => x.hash);
                table.ForeignKey(
                    name: "fk_agent_authorization_codes_agent_clients_agent_client_id",
                    column: x => x.agent_client_id,
                    principalTable: "agent_clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_agent_authorization_codes_agent_connections_connection_id",
                    column: x => x.connection_id,
                    principalTable: "agent_connections",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_agent_authorization_codes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_agent_connection_id",
            table: "inbox_items",
            column: "agent_connection_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_agent_client_id",
            table: "agent_authorization_codes",
            column: "agent_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_connection_id",
            table: "agent_authorization_codes",
            column: "connection_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_expires_at",
            table: "agent_authorization_codes",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_person_id",
            table: "agent_authorization_codes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_clients_client_id",
            table: "agent_clients",
            column: "client_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_access_token_hash",
            table: "agent_connections",
            column: "access_token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_agent_client_id",
            table: "agent_connections",
            column: "agent_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_person_id",
            table: "agent_connections",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_refresh_family_hash",
            table: "agent_connections",
            column: "refresh_family_hash",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_agent_connections_agent_connection_id",
            table: "inbox_items",
            column: "agent_connection_id",
            principalTable: "agent_connections",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_agent_connections_agent_connection_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "agent_authorization_codes");

        migrationBuilder.DropTable(
            name: "agent_connections");

        migrationBuilder.DropTable(
            name: "agent_clients");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_agent_connection_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "agent_connection_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "comments");

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "inbox_items",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
