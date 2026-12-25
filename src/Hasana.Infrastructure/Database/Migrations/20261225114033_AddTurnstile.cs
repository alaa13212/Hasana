using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTurnstile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "turnstile_keys",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                site_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                encrypted_secret = table.Column<string>(type: "text", nullable: false),
                state = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_turnstile_keys", x => x.id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "turnstile_keys");
    }
}
