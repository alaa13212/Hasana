using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddImportLoads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "asana_gid",
            table: "tasks",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "import_load_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "asana_gid",
            table: "tags",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "import_load_id",
            table: "tags",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "asana_gid",
            table: "projects",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "import_load_id",
            table: "projects",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "comment_likes",
            columns: table => new
            {
                comment_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_comment_likes", x => new { x.comment_id, x.person_id });
                table.ForeignKey(
                    name: "fk_comment_likes_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_comment_likes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "import_loads",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kind = table.Column<int>(type: "integer", nullable: false),
                state = table.Column<int>(type: "integer", nullable: false),
                started_by_id = table.Column<long>(type: "bigint", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                slice = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_loads", x => x.id);
                table.ForeignKey(
                    name: "fk_import_loads_people_started_by_id",
                    column: x => x.started_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_likes",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_likes", x => new { x.task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_task_likes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_likes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "import_load_projects",
            columns: table => new
            {
                load_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_done = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_load_projects", x => new { x.load_id, x.project_id });
                table.ForeignKey(
                    name: "fk_import_load_projects_asana_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "asana_projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_projects_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_import_load_id_asana_gid",
            table: "tasks",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_tags_import_load_id_asana_gid",
            table: "tags",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_projects_import_load_id_asana_gid",
            table: "projects",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_comment_likes_person_id",
            table: "comment_likes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_projects_project_id",
            table: "import_load_projects",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_loads_started_by_id",
            table: "import_loads",
            column: "started_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_likes_person_id",
            table: "task_likes",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_projects_import_loads_import_load_id",
            table: "projects",
            column: "import_load_id",
            principalTable: "import_loads",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_tags_import_loads_import_load_id",
            table: "tags",
            column: "import_load_id",
            principalTable: "import_loads",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_import_loads_import_load_id",
            table: "tasks",
            column: "import_load_id",
            principalTable: "import_loads",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_projects_import_loads_import_load_id",
            table: "projects");

        migrationBuilder.DropForeignKey(
            name: "fk_tags_import_loads_import_load_id",
            table: "tags");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_import_loads_import_load_id",
            table: "tasks");

        migrationBuilder.DropTable(
            name: "comment_likes");

        migrationBuilder.DropTable(
            name: "import_load_projects");

        migrationBuilder.DropTable(
            name: "task_likes");

        migrationBuilder.DropTable(
            name: "import_loads");

        migrationBuilder.DropIndex(
            name: "ix_tasks_import_load_id_asana_gid",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tags_import_load_id_asana_gid",
            table: "tags");

        migrationBuilder.DropIndex(
            name: "ix_projects_import_load_id_asana_gid",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "asana_gid",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "import_load_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "asana_gid",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "import_load_id",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "asana_gid",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "import_load_id",
            table: "projects");
    }
}
