using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDescriptionRevisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "description_revisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                activity_id = table.Column<long>(type: "bigint", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_description_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_description_revisions_task_activities_activity_id",
                    column: x => x.activity_id,
                    principalTable: "task_activities",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_description_revisions_activity_id",
            table: "description_revisions",
            column: "activity_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "description_revisions");
    }
}
