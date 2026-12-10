using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAuthenticatorCodes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "authenticator_last_step",
            table: "people",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "encrypted_authenticator_secret",
            table: "people",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_authenticator_code_required",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "authenticator_last_step",
            table: "people");

        migrationBuilder.DropColumn(
            name: "encrypted_authenticator_secret",
            table: "people");

        migrationBuilder.DropColumn(
            name: "is_authenticator_code_required",
            table: "organisations");
    }
}
