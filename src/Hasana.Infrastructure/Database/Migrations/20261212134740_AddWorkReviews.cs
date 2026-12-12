using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddWorkReviews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "work_reviews",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                rule = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                approvals_asked = table.Column<int>(type: "integer", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_work_reviews", x => x.id);
                table.ForeignKey(
                    name: "fk_work_reviews_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_work_reviews_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "review_reviewers",
            columns: table => new
            {
                review_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_reviewers", x => new { x.review_id, x.person_id });
                table.ForeignKey(
                    name: "fk_review_reviewers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_review_reviewers_work_reviews_review_id",
                    column: x => x.review_id,
                    principalTable: "work_reviews",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "review_rounds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                review_id = table.Column<long>(type: "bigint", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_rounds", x => x.id);
                table.ForeignKey(
                    name: "fk_review_rounds_work_reviews_review_id",
                    column: x => x.review_id,
                    principalTable: "work_reviews",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "review_verdicts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                reviewer_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                comment = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_verdicts", x => x.id);
                table.ForeignKey(
                    name: "fk_review_verdicts_people_reviewer_id",
                    column: x => x.reviewer_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_review_verdicts_review_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_review_reviewers_person_id",
            table: "review_reviewers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_rounds_review_id_number",
            table: "review_rounds",
            columns: new[] { "review_id", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_review_verdicts_reviewer_id",
            table: "review_verdicts",
            column: "reviewer_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_verdicts_round_id",
            table: "review_verdicts",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_work_reviews_author_id",
            table: "work_reviews",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_work_reviews_task_id",
            table: "work_reviews",
            column: "task_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "review_reviewers");

        migrationBuilder.DropTable(
            name: "review_verdicts");

        migrationBuilder.DropTable(
            name: "review_rounds");

        migrationBuilder.DropTable(
            name: "work_reviews");
    }
}
