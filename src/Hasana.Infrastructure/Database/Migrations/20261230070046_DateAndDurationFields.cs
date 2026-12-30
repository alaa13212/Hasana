using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class DateAndDurationFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "date",
            table: "template_task_own_fields",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "seconds",
            table: "template_task_own_fields",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "date",
            table: "template_task_fields",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "seconds",
            table: "template_task_fields",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "date",
            table: "task_field_values",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "seconds",
            table: "task_field_values",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "value_kind",
            table: "task_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "field_date",
            table: "rule_run_actions",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "field_seconds",
            table: "rule_run_actions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "field_date",
            table: "rule_actions",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "field_seconds",
            table: "rule_actions",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "date",
            table: "template_task_own_fields");

        migrationBuilder.DropColumn(
            name: "seconds",
            table: "template_task_own_fields");

        migrationBuilder.DropColumn(
            name: "date",
            table: "template_task_fields");

        migrationBuilder.DropColumn(
            name: "seconds",
            table: "template_task_fields");

        migrationBuilder.DropColumn(
            name: "date",
            table: "task_field_values");

        migrationBuilder.DropColumn(
            name: "seconds",
            table: "task_field_values");

        migrationBuilder.DropColumn(
            name: "value_kind",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "field_date",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "field_seconds",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "field_date",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "field_seconds",
            table: "rule_actions");
    }
}
