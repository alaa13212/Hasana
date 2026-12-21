using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAccessRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "access_request_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "access_requests",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                requester_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                answered_by_id = table.Column<long>(type: "bigint", nullable: true),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_access_requests", x => x.id);
                table.CheckConstraint("ck_access_requests_one_item", "(project_id IS NULL) <> (portfolio_id IS NULL)");
                table.ForeignKey(
                    name: "fk_access_requests_people_answered_by_id",
                    column: x => x.answered_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_access_requests_people_requester_id",
                    column: x => x.requester_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_access_requests_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_access_requests_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_access_request_id",
            table: "inbox_items",
            column: "access_request_id");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_answered_by_id",
            table: "access_requests",
            column: "answered_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_open_portfolio",
            table: "access_requests",
            columns: new[] { "requester_id", "portfolio_id" },
            unique: true,
            filter: "state = 'Open' AND portfolio_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_open_project",
            table: "access_requests",
            columns: new[] { "requester_id", "project_id" },
            unique: true,
            filter: "state = 'Open' AND project_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_portfolio_id",
            table: "access_requests",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_project_id",
            table: "access_requests",
            column: "project_id");

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_access_requests_access_request_id",
            table: "inbox_items",
            column: "access_request_id",
            principalTable: "access_requests",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_access_requests_access_request_id",
            table: "inbox_items");

        migrationBuilder.DropTable(
            name: "access_requests");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_access_request_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "access_request_id",
            table: "inbox_items");
    }
}
