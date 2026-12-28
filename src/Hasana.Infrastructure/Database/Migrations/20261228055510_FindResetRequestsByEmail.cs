using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class FindResetRequestsByEmail : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_handed_over",
            table: "password_resets",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_jobs_payload",
            table: "jobs",
            column: "payload",
            filter: "type = 'Hasana.Infrastructure.PasswordResets.SendPasswordReset'")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_jobs_payload",
            table: "jobs");

        migrationBuilder.DropColumn(
            name: "is_handed_over",
            table: "password_resets");
    }
}
