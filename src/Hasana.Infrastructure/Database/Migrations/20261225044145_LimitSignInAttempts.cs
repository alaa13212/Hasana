using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class LimitSignInAttempts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "emailed_at",
            table: "password_resets",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "wrong_password_counts",
            columns: table => new
            {
                email_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                count = table.Column<int>(type: "integer", nullable: false),
                last_tried_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wrong_password_counts", x => x.email_hash);
            });

        migrationBuilder.CreateIndex(
            name: "ix_wrong_password_counts_last_tried_at",
            table: "wrong_password_counts",
            column: "last_tried_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "wrong_password_counts");

        migrationBuilder.DropColumn(
            name: "emailed_at",
            table: "password_resets");
    }
}
