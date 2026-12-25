using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGroupsReadAt : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "groups_read_at",
            table: "provider_token_trades",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "groups_read_at",
            table: "agent_connections",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "groups_read_at",
            table: "agent_authorization_codes",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "groups_read_at",
            table: "provider_token_trades");

        migrationBuilder.DropColumn(
            name: "groups_read_at",
            table: "agent_connections");

        migrationBuilder.DropColumn(
            name: "groups_read_at",
            table: "agent_authorization_codes");
    }
}
