using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddPublicFormLimits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "form_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "outside_days",
            columns: table => new
            {
                form_id = table.Column<long>(type: "bigint", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                requests = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outside_days", x => x.form_id);
                table.ForeignKey(
                    name: "fk_outside_days_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "outside_sendings",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                connection = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outside_sendings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "used_sums",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_used_sums", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_form_id",
            table: "inbox_items",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_outside_sendings_at",
            table: "outside_sendings",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_outside_sendings_connection_at",
            table: "outside_sendings",
            columns: new[] { "connection", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_used_sums_expires_at",
            table: "used_sums",
            column: "expires_at");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_forms_form_id",
            table: "inbox_items",
            column: "form_id",
            principalTable: "forms",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_forms_form_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "outside_days");

        migrationBuilder.DropTable(
            name: "outside_sendings");

        migrationBuilder.DropTable(
            name: "used_sums");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_form_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "form_id",
            table: "inbox_items");
    }
}
