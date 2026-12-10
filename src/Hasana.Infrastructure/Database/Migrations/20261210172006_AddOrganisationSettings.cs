using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddOrganisationSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "attachment_size_limit_megabytes",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "backlog_completion_window_days",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string[]>(
            name: "due_date_reason_presets",
            table: "organisations",
            type: "text[]",
            nullable: false,
            defaultValue: new string[0]);

        migrationBuilder.AddColumn<int>(
            name: "member_capacity",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "organisation_setting_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                setting = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                from = table.Column<string[]>(type: "text[]", nullable: false),
                to = table.Column<string[]>(type: "text[]", nullable: false),
                changed_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_organisation_setting_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_organisation_setting_changes_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_organisation_setting_changes_changed_at",
            table: "organisation_setting_changes",
            column: "changed_at");

        migrationBuilder.CreateIndex(
            name: "ix_organisation_setting_changes_changed_by_id",
            table: "organisation_setting_changes",
            column: "changed_by_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "organisation_setting_changes");

        migrationBuilder.DropColumn(
            name: "attachment_size_limit_megabytes",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "backlog_completion_window_days",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "due_date_reason_presets",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "member_capacity",
            table: "organisations");
    }
}
