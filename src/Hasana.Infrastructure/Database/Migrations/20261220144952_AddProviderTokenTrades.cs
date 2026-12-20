using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProviderTokenTrades : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "provider_token_trades",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                traded_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                encrypted_given_token = table.Column<string>(type: "text", nullable: false),
                traded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_provider_token_trades", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_provider_token_trades_traded_at",
            table: "provider_token_trades",
            column: "traded_at");

        migrationBuilder.CreateIndex(
            name: "ix_provider_token_trades_traded_token_hash",
            table: "provider_token_trades",
            column: "traded_token_hash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "provider_token_trades");
    }
}
