using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class RememberRefreshTokens : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "has_refresh_tokens",
            table: "sign_in_providers",
            newName: "has_listed_refresh_tokens");

        migrationBuilder.AddColumn<bool>(
            name: "did_provider_give_refresh_token",
            table: "people",
            type: "boolean",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "did_provider_give_refresh_token",
            table: "people");

        migrationBuilder.RenameColumn(
            name: "has_listed_refresh_tokens",
            table: "sign_in_providers",
            newName: "has_refresh_tokens");
    }
}
