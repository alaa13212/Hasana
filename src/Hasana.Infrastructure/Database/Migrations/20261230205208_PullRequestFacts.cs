using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class PullRequestFacts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "additions",
            table: "pull_requests",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "changed_files",
            table: "pull_requests",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "closed_at",
            table: "pull_requests",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "deletions",
            table: "pull_requests",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "opened_at",
            table: "pull_requests",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<string>(
            name: "opened_by",
            table: "pull_requests",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "source_branch",
            table: "pull_requests",
            type: "character varying(255)",
            maxLength: 255,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "target_branch",
            table: "pull_requests",
            type: "character varying(255)",
            maxLength: 255,
            nullable: false,
            defaultValue: "");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "additions",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "changed_files",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "closed_at",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "deletions",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "opened_at",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "opened_by",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "source_branch",
            table: "pull_requests");

        migrationBuilder.DropColumn(
            name: "target_branch",
            table: "pull_requests");
    }
}
