using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class KeepWizardOrders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<List<string>>(
            name: "order",
            table: "wizard_answers",
            type: "text[]",
            nullable: true);

        migrationBuilder.AddColumn<List<string>>(
            name: "winners",
            table: "wizard_answers",
            type: "text[]",
            nullable: false,
            defaultValue: new List<string>());
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "order",
            table: "wizard_answers");

        migrationBuilder.DropColumn(
            name: "winners",
            table: "wizard_answers");
    }
}
