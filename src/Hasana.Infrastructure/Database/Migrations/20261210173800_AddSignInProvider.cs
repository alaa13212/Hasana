using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddSignInProvider : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "provider_subject",
            table: "people",
            type: "character varying(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "admin_sign_in_links",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_admin_sign_in_links", x => x.id);
                table.ForeignKey(
                    name: "fk_admin_sign_in_links_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "sign_in_providers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                issuer = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                client_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                encrypted_client_secret = table.Column<string>(type: "text", nullable: false),
                allowed_domains = table.Column<string[]>(type: "text[]", nullable: false),
                has_refresh_tokens = table.Column<bool>(type: "boolean", nullable: false),
                is_password_sign_in_off = table.Column<bool>(type: "boolean", nullable: false),
                connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sign_in_providers", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_people_provider_subject",
            table: "people",
            column: "provider_subject",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_admin_sign_in_links_person_id",
            table: "admin_sign_in_links",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_admin_sign_in_links_token_hash",
            table: "admin_sign_in_links",
            column: "token_hash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "admin_sign_in_links");

        migrationBuilder.DropTable(
            name: "sign_in_providers");

        migrationBuilder.DropIndex(
            name: "ix_people_provider_subject",
            table: "people");

        migrationBuilder.DropColumn(
            name: "provider_subject",
            table: "people");
    }
}
