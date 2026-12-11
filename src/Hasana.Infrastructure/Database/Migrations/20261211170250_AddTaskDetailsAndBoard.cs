using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTaskDetailsAndBoard : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "custom_fields",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_custom_fields", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tags", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "task_followers",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_followers", x => new { x.task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_task_followers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_followers_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_homes",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_homes", x => new { x.task_id, x.project_id });
                table.ForeignKey(
                    name: "fk_task_homes_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_homes_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_task_homes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "custom_field_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                custom_field_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_custom_field_options", x => x.id);
                table.ForeignKey(
                    name: "fk_custom_field_options_custom_fields_custom_field_id",
                    column: x => x.custom_field_id,
                    principalTable: "custom_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_tags",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_tags", x => new { x.task_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_task_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_tags_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_field_values",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                custom_field_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_field_values", x => new { x.task_id, x.custom_field_id });
                table.ForeignKey(
                    name: "fk_task_field_values_custom_field_options_option_id",
                    column: x => x.option_id,
                    principalTable: "custom_field_options",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_task_field_values_custom_fields_custom_field_id",
                    column: x => x.custom_field_id,
                    principalTable: "custom_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_field_values_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.Sql(
            """
            INSERT INTO task_homes (task_id, project_id, section_id, position)
            SELECT id, project_id, section_id, position FROM tasks WHERE parent_id IS NULL
            """);

        migrationBuilder.Sql("UPDATE tasks SET position = 0 WHERE parent_id IS NULL");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_sections_section_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_project_id_section_id_position",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_section_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "section_id",
            table: "tasks");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_project_id",
            table: "tasks",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_custom_field_options_custom_field_id_position",
            table: "custom_field_options",
            columns: new[] { "custom_field_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_custom_fields_name",
            table: "custom_fields",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_tags_name",
            table: "tags",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_task_field_values_custom_field_id",
            table: "task_field_values",
            column: "custom_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_field_values_option_id",
            table: "task_field_values",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_followers_person_id",
            table: "task_followers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_homes_project_id_section_id_position",
            table: "task_homes",
            columns: new[] { "project_id", "section_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_task_homes_section_id",
            table: "task_homes",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_tags_tag_id",
            table: "task_tags",
            column: "tag_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "task_field_values");

        migrationBuilder.DropTable(
            name: "task_followers");

        migrationBuilder.DropTable(
            name: "task_tags");

        migrationBuilder.DropTable(
            name: "custom_field_options");

        migrationBuilder.DropTable(
            name: "tags");

        migrationBuilder.DropTable(
            name: "custom_fields");

        migrationBuilder.DropIndex(
            name: "ix_tasks_project_id",
            table: "tasks");

        migrationBuilder.AddColumn<long>(
            name: "section_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tasks_project_id_section_id_position",
            table: "tasks",
            columns: new[] { "project_id", "section_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_section_id",
            table: "tasks",
            column: "section_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_sections_section_id",
            table: "tasks",
            column: "section_id",
            principalTable: "sections",
            principalColumn: "id");

        migrationBuilder.Sql(
            """
            UPDATE tasks SET section_id = home.section_id, position = home.position
            FROM task_homes home WHERE home.task_id = tasks.id AND home.project_id = tasks.project_id
            """);

        migrationBuilder.DropTable(
            name: "task_homes");
    }
}
