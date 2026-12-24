using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class GroupMyTasksBySections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "has_left",
            table: "my_task_places",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "left_by_token",
            table: "my_task_places",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "my_task_folds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                kind = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_my_task_folds", x => x.id);
                table.ForeignKey(
                    name: "fk_my_task_folds_my_task_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "my_task_sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_my_task_folds_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_my_task_folds_person_id_section_id_kind",
            table: "my_task_folds",
            columns: new[] { "person_id", "section_id", "kind" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_my_task_folds_section_id",
            table: "my_task_folds",
            column: "section_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "my_task_folds");

        migrationBuilder.DropColumn(
            name: "has_left",
            table: "my_task_places");

        migrationBuilder.DropColumn(
            name: "left_by_token",
            table: "my_task_places");
    }
}
