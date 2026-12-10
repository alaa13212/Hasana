using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddInvites : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "language",
            table: "people",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "en");

        migrationBuilder.Sql("UPDATE people SET language = organisations.default_language FROM organisations");

        migrationBuilder.CreateTable(
            name: "invites",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                invited_by_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_invites", x => x.id);
                table.ForeignKey(
                    name: "fk_invites_people_invited_by_id",
                    column: x => x.invited_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_invites_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "password_resets",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_password_resets", x => x.id);
                table.ForeignKey(
                    name: "fk_password_resets_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_invites_invited_by_id",
            table: "invites",
            column: "invited_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_invites_person_id",
            table: "invites",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_invites_token_hash",
            table: "invites",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_password_resets_person_id",
            table: "password_resets",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_password_resets_token_hash",
            table: "password_resets",
            column: "token_hash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "invites");

        migrationBuilder.DropTable(
            name: "password_resets");

        migrationBuilder.DropColumn(
            name: "language",
            table: "people");
    }
}
