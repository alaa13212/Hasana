using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddSignInMethods : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "sign_in_method",
            table: "agent_connections",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Password");

        migrationBuilder.AddColumn<string>(
            name: "sign_in_method",
            table: "agent_authorization_codes",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Password");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "sign_in_method",
            table: "agent_connections");

        migrationBuilder.DropColumn(
            name: "sign_in_method",
            table: "agent_authorization_codes");
    }
}
