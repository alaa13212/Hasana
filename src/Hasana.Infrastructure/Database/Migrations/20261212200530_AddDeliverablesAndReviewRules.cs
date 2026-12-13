using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDeliverablesAndReviewRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_review_reviewers_work_reviews_review_id",
            table: "review_reviewers");

        migrationBuilder.DropForeignKey(
            name: "fk_review_rounds_work_reviews_review_id",
            table: "review_rounds");

        migrationBuilder.DropForeignKey(
            name: "fk_work_reviews_people_author_id",
            table: "work_reviews");

        migrationBuilder.DropIndex(
            name: "ix_work_reviews_author_id",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "approvals_asked",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "author_id",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "rule",
            table: "work_reviews");

        migrationBuilder.RenameColumn(
            name: "review_id",
            table: "review_rounds",
            newName: "deliverable_id");

        migrationBuilder.RenameIndex(
            name: "ix_review_rounds_review_id_number",
            table: "review_rounds",
            newName: "ix_review_rounds_deliverable_id_number");

        migrationBuilder.RenameColumn(
            name: "review_id",
            table: "review_reviewers",
            newName: "deliverable_id");

        migrationBuilder.AddColumn<long>(
            name: "author_id",
            table: "review_rounds",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<bool>(
            name: "should_keep_approvals",
            table: "review_rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_required",
            table: "review_reviewers",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "should_complete_on_approval",
            table: "projects",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "should_count_stale_approvals",
            table: "projects",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "deliverables",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                review_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                is_optional = table.Column<bool>(type: "boolean", nullable: false),
                rule = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                approvals_asked = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deliverables", x => x.id);
                table.ForeignKey(
                    name: "fk_deliverables_work_reviews_review_id",
                    column: x => x.review_id,
                    principalTable: "work_reviews",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_required_reviewers",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_required_reviewers", x => new { x.project_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_required_reviewers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_required_reviewers_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_review_rounds_author_id",
            table: "review_rounds",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverables_review_id",
            table: "deliverables",
            column: "review_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_required_reviewers_person_id",
            table: "project_required_reviewers",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_review_reviewers_deliverables_deliverable_id",
            table: "review_reviewers",
            column: "deliverable_id",
            principalTable: "deliverables",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_review_rounds_deliverables_deliverable_id",
            table: "review_rounds",
            column: "deliverable_id",
            principalTable: "deliverables",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_review_rounds_people_author_id",
            table: "review_rounds",
            column: "author_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_review_reviewers_deliverables_deliverable_id",
            table: "review_reviewers");

        migrationBuilder.DropForeignKey(
            name: "fk_review_rounds_deliverables_deliverable_id",
            table: "review_rounds");

        migrationBuilder.DropForeignKey(
            name: "fk_review_rounds_people_author_id",
            table: "review_rounds");

        migrationBuilder.DropTable(
            name: "deliverables");

        migrationBuilder.DropTable(
            name: "project_required_reviewers");

        migrationBuilder.DropIndex(
            name: "ix_review_rounds_author_id",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "author_id",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "should_keep_approvals",
            table: "review_rounds");

        migrationBuilder.DropColumn(
            name: "is_required",
            table: "review_reviewers");

        migrationBuilder.DropColumn(
            name: "should_complete_on_approval",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "should_count_stale_approvals",
            table: "projects");

        migrationBuilder.RenameColumn(
            name: "deliverable_id",
            table: "review_rounds",
            newName: "review_id");

        migrationBuilder.RenameIndex(
            name: "ix_review_rounds_deliverable_id_number",
            table: "review_rounds",
            newName: "ix_review_rounds_review_id_number");

        migrationBuilder.RenameColumn(
            name: "deliverable_id",
            table: "review_reviewers",
            newName: "review_id");

        migrationBuilder.AddColumn<int>(
            name: "approvals_asked",
            table: "work_reviews",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "author_id",
            table: "work_reviews",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<string>(
            name: "rule",
            table: "work_reviews",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "ix_work_reviews_author_id",
            table: "work_reviews",
            column: "author_id");

        migrationBuilder.AddForeignKey(
            name: "fk_review_reviewers_work_reviews_review_id",
            table: "review_reviewers",
            column: "review_id",
            principalTable: "work_reviews",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_review_rounds_work_reviews_review_id",
            table: "review_rounds",
            column: "review_id",
            principalTable: "work_reviews",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_work_reviews_people_author_id",
            table: "work_reviews",
            column: "author_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
