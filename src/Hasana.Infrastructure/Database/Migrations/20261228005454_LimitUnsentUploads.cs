using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class LimitUnsentUploads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "uploads_in_progress",
            columns: table => new
            {
                storage_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_uploads_in_progress", x => x.storage_key);
                table.ForeignKey(
                    name: "fk_uploads_in_progress_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_uploads_in_progress_person_id",
            table: "uploads_in_progress",
            column: "person_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "uploads_in_progress");
    }
}
