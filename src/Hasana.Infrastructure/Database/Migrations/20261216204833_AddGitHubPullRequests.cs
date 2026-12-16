using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGitHubPullRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_by_git_hub",
            table: "task_activities",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_mirrored",
            table: "review_rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_started_by_git_hub",
            table: "review_rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "mirrored_outcome",
            table: "review_rounds",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<bool>(
            name: "should_require_merge",
            table: "review_rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "should_require_merge",
            table: "projects",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "git_hub_connections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                server_address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                app_id = table.Column<long>(type: "bigint", nullable: false),
                slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                private_key = table.Column<string>(type: "text", nullable: false),
                webhook_secret = table.Column<string>(type: "text", nullable: false),
                should_count_bot_reviews = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_git_hub_connections", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "git_hub_reviews",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                node_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                login = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_git_hub_reviews", x => x.id);
                table.ForeignKey(
                    name: "fk_git_hub_reviews_review_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "pull_requests",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                deliverable_id = table.Column<long>(type: "bigint", nullable: false),
                owner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                repository = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                is_draft = table.Column<bool>(type: "boolean", nullable: false),
                is_unreadable = table.Column<bool>(type: "boolean", nullable: false),
                is_awaiting_merge = table.Column<bool>(type: "boolean", nullable: false),
                requested_names = table.Column<List<string>>(type: "text[]", nullable: false),
                approvals = table.Column<int>(type: "integer", nullable: false),
                read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                read_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pull_requests", x => x.id);
                table.ForeignKey(
                    name: "fk_pull_requests_deliverables_deliverable_id",
                    column: x => x.deliverable_id,
                    principalTable: "deliverables",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_git_hub_reviews_round_id",
            table: "git_hub_reviews",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_pull_requests_deliverable_id",
            table: "pull_requests",
            column: "deliverable_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pull_requests_owner_repository_number",
            table: "pull_requests",
            columns: new[] { "owner", "repository", "number" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "git_hub_connections");

        migrationBuilder.DropTable(
            name: "git_hub_reviews");

        migrationBuilder.DropTable(
            name: "pull_requests");

        migrationBuilder.DropColumn(
            name: "is_by_git_hub",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "is_mirrored",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "is_started_by_git_hub",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "mirrored_outcome",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "should_require_merge",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "should_require_merge",
            table: "projects");
    }
}
