using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TrackAccess : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "groups_read_at",
            table: "provider_token_trades",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "provider_email",
            table: "people",
            type: "character varying(320)",
            maxLength: 320,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "session_version",
            table: "people",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<bool>(
            name: "is_guest",
            table: "asana_users",
            type: "boolean",
            nullable: true,
            oldClrType: typeof(bool),
            oldType: "boolean");

        migrationBuilder.AlterColumn<bool>(
            name: "is_active",
            table: "asana_users",
            type: "boolean",
            nullable: true,
            oldClrType: typeof(bool),
            oldType: "boolean");

        migrationBuilder.AddColumn<bool>(
            name: "is_arrival_chosen",
            table: "asana_users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "groups_read_at",
            table: "agent_connections",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "session_version",
            table: "agent_connections",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "groups_read_at",
            table: "agent_authorization_codes",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "session_version",
            table: "agent_authorization_codes",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "groups_read_at",
            table: "provider_token_trades");

        migrationBuilder.DropColumn(
            name: "provider_email",
            table: "people");

        migrationBuilder.DropColumn(
            name: "session_version",
            table: "people");

        migrationBuilder.DropColumn(
            name: "is_arrival_chosen",
            table: "asana_users");

        migrationBuilder.DropColumn(
            name: "groups_read_at",
            table: "agent_connections");

        migrationBuilder.DropColumn(
            name: "session_version",
            table: "agent_connections");

        migrationBuilder.DropColumn(
            name: "groups_read_at",
            table: "agent_authorization_codes");

        migrationBuilder.DropColumn(
            name: "session_version",
            table: "agent_authorization_codes");

        migrationBuilder.AlterColumn<bool>(
            name: "is_guest",
            table: "asana_users",
            type: "boolean",
            nullable: false,
            defaultValue: false,
            oldClrType: typeof(bool),
            oldType: "boolean",
            oldNullable: true);

        migrationBuilder.AlterColumn<bool>(
            name: "is_active",
            table: "asana_users",
            type: "boolean",
            nullable: false,
            defaultValue: false,
            oldClrType: typeof(bool),
            oldType: "boolean",
            oldNullable: true);
    }
}
