using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class KeepGitHubReviewState : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_approved_by_merge",
            table: "review_rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "mirrored_at",
            table: "review_rounds",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "decision",
            table: "pull_requests",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "standing_reviews",
            table: "pull_requests",
            type: "jsonb",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_approved_by_merge",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "mirrored_at",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "decision",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "standing_reviews",
            table: "pull_requests");
    }
}
