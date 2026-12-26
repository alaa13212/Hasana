using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class Initial : Migration
{
    private static readonly string[] SEARCHED_TABLES =
    [
        "tasks", "comments", "attachments", "review_verdicts", "deliverables", "decision_rounds", "decision_options", "task_field_values", "projects", "teams", "people",
        "recorded_decisions", "portfolios", "goals", "forms",
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .Annotation("Npgsql:PostgresExtension:unaccent", ",,");

        migrationBuilder.CreateTable(
            name: "agent_clients",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                client_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                return_addresses = table.Column<string[]>(type: "text[]", nullable: false),
                is_metadata_document = table.Column<bool>(type: "boolean", nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                blocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                blocked_hosts = table.Column<string[]>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agent_clients", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "asana_projects",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                is_excluded = table.Column<bool>(type: "boolean", nullable: false),
                is_unavailable = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_projects", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "brand_logos",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                email_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                favicon_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                home_icon_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_brand_logos", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "data_protection_keys",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                friendly_name = table.Column<string>(type: "text", nullable: true),
                xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_data_protection_keys", x => x.id);
            });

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
            name: "gone_teams",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_gone_teams", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "jobs",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_jobs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "outside_sendings",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                connection = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outside_sendings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "people",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                is_workspace_admin = table.Column<bool>(type: "boolean", nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: true),
                language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                has_letter_shortcuts = table.Column<bool>(type: "boolean", nullable: false),
                provider_subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                provider_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                did_provider_give_refresh_token = table.Column<bool>(type: "boolean", nullable: true),
                encrypted_authenticator_secret = table.Column<string>(type: "text", nullable: true),
                authenticator_last_step = table.Column<long>(type: "bigint", nullable: true),
                authenticator_failed_attempts = table.Column<int>(type: "integer", nullable: false),
                authenticator_locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                session_version = table.Column<int>(type: "integer", nullable: false),
                pull_request_reads = table.Column<int>(type: "integer", nullable: false),
                pull_request_reads_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deactivated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_people", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "provider_token_trades",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                traded_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                encrypted_given_token = table.Column<string>(type: "text", nullable: false),
                traded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                groups_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_provider_token_trades", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "push_key_pairs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                public_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                encrypted_private_key = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_key_pairs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "rule_gone_names",
            columns: table => new
            {
                thing = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                thing_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                role_filling = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_gone_names", x => new { x.thing, x.thing_id, x.project_id });
            });

        migrationBuilder.CreateTable(
            name: "rule_progress",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                rule_place = table.Column<int>(type: "integer", nullable: false),
                action_position = table.Column<int>(type: "integer", nullable: false),
                run_id = table.Column<long>(type: "bigint", nullable: true),
                rule_version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_progress", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "seen_groups",
            columns: table => new
            {
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_seen_groups", x => x.name);
            });

        migrationBuilder.CreateTable(
            name: "sign_in_providers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                issuer = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                client_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                encrypted_client_secret = table.Column<string>(type: "text", nullable: false),
                allowed_domains = table.Column<string[]>(type: "text[]", nullable: false),
                has_listed_refresh_tokens = table.Column<bool>(type: "boolean", nullable: false),
                is_password_sign_in_off = table.Column<bool>(type: "boolean", nullable: false),
                connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sign_in_providers", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "slack_connections",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                workspace_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                workspace_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                encrypted_token = table.Column<string>(type: "text", nullable: false),
                client_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                encrypted_client_secret = table.Column<string>(type: "text", nullable: false),
                problem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                paused_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_slack_connections", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "taken_saves",
            columns: table => new
            {
                editor_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                taken_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_taken_saves", x => x.editor_id);
            });

        migrationBuilder.CreateTable(
            name: "teams",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                parent_id = table.Column<long>(type: "bigint", nullable: true),
                is_lead_only = table.Column<bool>(type: "boolean", nullable: false),
                is_claiming_allowed = table.Column<bool>(type: "boolean", nullable: false),
                triage_target_working_days = table.Column<int>(type: "integer", nullable: false),
                is_form_required = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_teams", x => x.id);
                table.ForeignKey(
                    name: "fk_teams_teams_parent_id",
                    column: x => x.parent_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "turnstile_keys",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                site_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                encrypted_secret = table.Column<string>(type: "text", nullable: false),
                state = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_turnstile_keys", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "used_sums",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_used_sums", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "weekly_capacity_defaults",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kind = table.Column<int>(type: "integer", nullable: false),
                field_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                value = table.Column<decimal>(type: "numeric", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_weekly_capacity_defaults", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "wrong_password_counts",
            columns: table => new
            {
                email_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                count = table.Column<int>(type: "integer", nullable: false),
                last_tried_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wrong_password_counts", x => x.email_hash);
            });

        migrationBuilder.CreateTable(
            name: "raw_items",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                kind = table.Column<int>(type: "integer", nullable: false),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                storage_key = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                is_stored = table.Column<bool>(type: "boolean", nullable: false),
                has_plan = table.Column<bool>(type: "boolean", nullable: false),
                pending_key = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: true),
                next_page = table.Column<string>(type: "text", nullable: true),
                is_refused = table.Column<bool>(type: "boolean", nullable: false),
                round = table.Column<int>(type: "integer", nullable: false),
                is_fetched = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_raw_items", x => x.id);
                table.ForeignKey(
                    name: "fk_raw_items_asana_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "asana_projects",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "organisations",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                time_zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                work_week = table.Column<int[]>(type: "integer[]", nullable: false),
                default_language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                set_up_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                member_capacity = table.Column<int>(type: "integer", nullable: false),
                backlog_completion_window_days = table.Column<int>(type: "integer", nullable: false),
                due_date_reason_presets = table.Column<string[]>(type: "text[]", nullable: false),
                attachment_size_limit_megabytes = table.Column<int>(type: "integer", nullable: false),
                goal_year_start_month = table.Column<int>(type: "integer", nullable: false),
                is_authenticator_code_required = table.Column<bool>(type: "boolean", nullable: false),
                is_push_on = table.Column<bool>(type: "boolean", nullable: false),
                is_slack_on = table.Column<bool>(type: "boolean", nullable: false),
                can_slack_name_private_work = table.Column<bool>(type: "boolean", nullable: false),
                reminder_hour = table.Column<int>(type: "integer", nullable: false),
                has_named_figures = table.Column<bool>(type: "boolean", nullable: false),
                can_open_forms_to_anyone = table.Column<bool>(type: "boolean", nullable: false),
                team_source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                colour = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                dark_colour = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                logo_id = table.Column<long>(type: "bigint", nullable: true),
                dark_logo_id = table.Column<long>(type: "bigint", nullable: true),
                rule_dates_checked_for = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_organisations", x => x.id);
                table.ForeignKey(
                    name: "fk_organisations_brand_logos_dark_logo_id",
                    column: x => x.dark_logo_id,
                    principalTable: "brand_logos",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_organisations_brand_logos_logo_id",
                    column: x => x.logo_id,
                    principalTable: "brand_logos",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "admin_sign_in_links",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_admin_sign_in_links", x => x.id);
                table.ForeignKey(
                    name: "fk_admin_sign_in_links_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "agent_connections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                agent_client_id = table.Column<long>(type: "bigint", nullable: false),
                return_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                access = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                resource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                access_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                access_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                refresh_family_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                refresh_secret_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sign_in_method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                session_version = table.Column<int>(type: "integer", nullable: false),
                encrypted_provider_token = table.Column<string>(type: "text", nullable: true),
                groups_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agent_connections", x => x.id);
                table.ForeignKey(
                    name: "fk_agent_connections_agent_clients_agent_client_id",
                    column: x => x.agent_client_id,
                    principalTable: "agent_clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_agent_connections_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "asana_imports",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token = table.Column<string>(type: "text", nullable: false),
                token_ending = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                token_saved_by_id = table.Column<long>(type: "bigint", nullable: false),
                token_saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                workspace_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                workspace_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                state = table.Column<int>(type: "integer", nullable: false),
                run = table.Column<int>(type: "integer", nullable: false),
                slice = table.Column<int>(type: "integer", nullable: false),
                round = table.Column<int>(type: "integer", nullable: false),
                started_by_id = table.Column<long>(type: "bigint", nullable: true),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                fetched_in_run = table.Column<int>(type: "integer", nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                waits_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                problem = table.Column<int>(type: "integer", nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_imports", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_imports_people_token_saved_by_id",
                    column: x => x.token_saved_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asana_users",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                email = table.Column<string>(type: "text", nullable: true),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: true),
                is_guest = table.Column<bool>(type: "boolean", nullable: true),
                arrival = table.Column<int>(type: "integer", nullable: false),
                is_arrival_chosen = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_users", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_users_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "home_pages",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_home_pages", x => x.person_id);
                table.ForeignKey(
                    name: "fk_home_pages_people_person_id",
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
                slice = table.Column<int>(type: "integer", nullable: false),
                is_kept = table.Column<bool>(type: "boolean", nullable: false),
                is_joined = table.Column<bool>(type: "boolean", nullable: false),
                join_failures = table.Column<int>(type: "integer", nullable: false),
                link_failures = table.Column<int>(type: "integer", nullable: false)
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
            name: "invites",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                invited_by_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_invites", x => x.id);
                table.ForeignKey(
                    name: "fk_invites_people_invited_by_id",
                    column: x => x.invited_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_invites_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "my_task_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_my_task_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_my_task_sections_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notice_choices",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                topic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notice_choices", x => new { x.person_id, x.channel, x.topic });
                table.ForeignKey(
                    name: "fk_notice_choices_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "organisation_setting_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                setting = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                from = table.Column<string[]>(type: "text[]", nullable: false),
                to = table.Column<string[]>(type: "text[]", nullable: false),
                changed_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_organisation_setting_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_organisation_setting_changes_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "password_resets",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                emailed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_password_resets", x => x.id);
                table.ForeignKey(
                    name: "fk_password_resets_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "pending_mentions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                item_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                target_id = table.Column<long>(type: "bigint", nullable: false),
                writer_id = table.Column<long>(type: "bigint", nullable: false),
                is_new = table.Column<bool>(type: "boolean", nullable: false),
                written_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pending_mentions", x => x.id);
                table.ForeignKey(
                    name: "fk_pending_mentions_people_writer_id",
                    column: x => x.writer_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "private_notes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                title_version = table.Column<int>(type: "integer", nullable: false),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_private_notes", x => x.id);
                table.ForeignKey(
                    name: "fk_private_notes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "push_devices",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                browser_key = table.Column<Guid>(type: "uuid", nullable: false),
                address = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                public_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                secret = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                browser = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                system = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_devices", x => x.id);
                table.ForeignKey(
                    name: "fk_push_devices_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "saved_searches",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                owner_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                filter_text = table.Column<string>(type: "text", nullable: true),
                scope_text = table.Column<string>(type: "text", nullable: true),
                report_text = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_searches", x => x.id);
                table.ForeignKey(
                    name: "fk_saved_searches_people_owner_id",
                    column: x => x.owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "slack_links",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                slack_user_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                is_refused = table.Column<bool>(type: "boolean", nullable: false),
                next_message_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_slack_links", x => x.id);
                table.ForeignKey(
                    name: "fk_slack_links_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "weekly_capacity_overrides",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                field_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                value = table.Column<decimal>(type: "numeric", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_weekly_capacity_overrides", x => x.id);
                table.ForeignKey(
                    name: "fk_weekly_capacity_overrides_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asana_goal_teams",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_goal_teams", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_goal_teams_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "asana_portfolios",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                is_unavailable = table.Column<bool>(type: "boolean", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_portfolios", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_portfolios_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "deliverable_kinds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                carries = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                link_host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                icon = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                is_offered = table.Column<bool>(type: "boolean", nullable: false),
                is_built_in = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deliverable_kinds", x => x.id);
                table.ForeignKey(
                    name: "fk_deliverable_kinds_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "group_mappings",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                group = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_group_mappings", x => x.id);
                table.ForeignKey(
                    name: "fk_group_mappings_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_mappings",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                asana_team_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                kind = table.Column<int>(type: "integer", nullable: false),
                sign_off = table.Column<int>(type: "integer", nullable: false),
                decided_by_id = table.Column<long>(type: "bigint", nullable: true),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_mappings", x => x.project_id);
                table.ForeignKey(
                    name: "fk_project_mappings_asana_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "asana_projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_mappings_people_decided_by_id",
                    column: x => x.decided_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_project_mappings_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "project_templates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                project_visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                description = table.Column<string>(type: "text", nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false),
                shift_mode = table.Column<int>(type: "integer", nullable: false),
                status_cadence = table.Column<int>(type: "integer", nullable: false),
                should_complete_on_approval = table.Column<bool>(type: "boolean", nullable: false),
                should_count_stale_approvals = table.Column<bool>(type: "boolean", nullable: false),
                should_require_merge = table.Column<bool>(type: "boolean", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_by_id = table.Column<long>(type: "bigint", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_templates", x => x.id);
                table.ForeignKey(
                    name: "fk_project_templates_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_templates_people_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_templates_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_project_templates_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_gone_projects",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                visibility = table.Column<int>(type: "integer", nullable: false),
                member_ids = table.Column<long[]>(type: "bigint[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_gone_projects", x => x.project_id);
                table.ForeignKey(
                    name: "fk_rule_gone_projects_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "team_departures",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                left_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_team_departures", x => x.id);
                table.ForeignKey(
                    name: "fk_team_departures_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_team_departures_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "team_memberships",
            columns: table => new
            {
                team_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_team_memberships", x => new { x.team_id, x.person_id });
                table.ForeignKey(
                    name: "fk_team_memberships_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_team_memberships_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "team_policy_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                policy = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                from = table.Column<string[]>(type: "text[]", nullable: false),
                to = table.Column<string[]>(type: "text[]", nullable: false),
                changed_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_team_policy_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_team_policy_changes_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_team_policy_changes_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "agent_authorization_codes",
            columns: table => new
            {
                hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                agent_client_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                return_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                code_challenge = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                access = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                resource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                sign_in_method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                session_version = table.Column<int>(type: "integer", nullable: false),
                encrypted_provider_token = table.Column<string>(type: "text", nullable: true),
                groups_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                connection_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agent_authorization_codes", x => x.hash);
                table.ForeignKey(
                    name: "fk_agent_authorization_codes_agent_clients_agent_client_id",
                    column: x => x.agent_client_id,
                    principalTable: "agent_clients",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_agent_authorization_codes_agent_connections_connection_id",
                    column: x => x.connection_id,
                    principalTable: "agent_connections",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_agent_authorization_codes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "placed_widgets",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_full_width = table.Column<bool>(type: "boolean", nullable: false),
                team_ids = table.Column<List<long>>(type: "bigint[]", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_placed_widgets", x => new { x.person_id, x.kind });
                table.ForeignKey(
                    name: "fk_placed_widgets_home_pages_person_id",
                    column: x => x.person_id,
                    principalTable: "home_pages",
                    principalColumn: "person_id",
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

        migrationBuilder.CreateTable(
            name: "import_report_entries",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                load_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                source_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                source_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                subject_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                waits_on = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                date = table.Column<DateOnly>(type: "date", nullable: true),
                asana_figure_current = table.Column<decimal>(type: "numeric", nullable: true),
                asana_figure_measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                asana_figure_measure_start = table.Column<decimal>(type: "numeric", nullable: true),
                asana_figure_measure_target = table.Column<decimal>(type: "numeric", nullable: true),
                asana_figure_measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                figure_current = table.Column<decimal>(type: "numeric", nullable: true),
                figure_measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                figure_measure_start = table.Column<decimal>(type: "numeric", nullable: true),
                figure_measure_target = table.Column<decimal>(type: "numeric", nullable: true),
                figure_measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_report_entries", x => x.id);
                table.ForeignKey(
                    name: "fk_import_report_entries_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "imported_dependencies",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                load_id = table.Column<long>(type: "bigint", nullable: false),
                source_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                source_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                blocking_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                blocking_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                blocked_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                blocked_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                type = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_imported_dependencies", x => x.id);
                table.ForeignKey(
                    name: "fk_imported_dependencies_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolios",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                columns = table.Column<int[]>(type: "integer[]", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
                import_load_id = table.Column<long>(type: "bigint", nullable: true),
                asana_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolios", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolios_import_loads_import_load_id",
                    column: x => x.import_load_id,
                    principalTable: "import_loads",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_portfolios_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "projects",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                owner_id = table.Column<long>(type: "bigint", nullable: true),
                should_complete_on_approval = table.Column<bool>(type: "boolean", nullable: false),
                should_count_stale_approvals = table.Column<bool>(type: "boolean", nullable: false),
                should_require_merge = table.Column<bool>(type: "boolean", nullable: false),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_by_id = table.Column<long>(type: "bigint", nullable: true),
                is_reopened = table.Column<bool>(type: "boolean", nullable: false),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                status_cadence = table.Column<int>(type: "integer", nullable: false),
                status_cadence_set_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status_late_carried_for = table.Column<DateOnly>(type: "date", nullable: true),
                status_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                status_late_told_for = table.Column<DateOnly>(type: "date", nullable: true),
                shift_mode = table.Column<int>(type: "integer", nullable: false),
                start_date = table.Column<DateOnly>(type: "date", nullable: true),
                target_finish = table.Column<DateOnly>(type: "date", nullable: true),
                first_target_finish = table.Column<DateOnly>(type: "date", nullable: true),
                past_target_finish_told_for = table.Column<DateOnly>(type: "date", nullable: true),
                import_load_id = table.Column<long>(type: "bigint", nullable: true),
                asana_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_projects", x => x.id);
                table.ForeignKey(
                    name: "fk_projects_import_loads_import_load_id",
                    column: x => x.import_load_id,
                    principalTable: "import_loads",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_projects_people_completed_by_id",
                    column: x => x.completed_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_projects_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_projects_people_owner_id",
                    column: x => x.owner_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_projects_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                colour = table.Column<int>(type: "integer", nullable: false),
                import_load_id = table.Column<long>(type: "bigint", nullable: true),
                asana_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tags", x => x.id);
                table.ForeignKey(
                    name: "fk_tags_import_loads_import_load_id",
                    column: x => x.import_load_id,
                    principalTable: "import_loads",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "my_task_folds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                kind = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_my_task_folds", x => x.id);
                table.ForeignKey(
                    name: "fk_my_task_folds_my_task_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "my_task_sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_my_task_folds_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asana_goals",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                goal_team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_goals", x => x.id);
                table.ForeignKey(
                    name: "fk_asana_goals_asana_goal_teams_goal_team_id",
                    column: x => x.goal_team_id,
                    principalTable: "asana_goal_teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "asana_portfolio_items",
            columns: table => new
            {
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_portfolio_items", x => new { x.portfolio_id, x.gid });
                table.ForeignKey(
                    name: "fk_asana_portfolio_items_asana_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "asana_portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "import_load_portfolios",
            columns: table => new
            {
                load_id = table.Column<long>(type: "bigint", nullable: false),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                is_done = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_load_portfolios", x => new { x.load_id, x.portfolio_id });
                table.ForeignKey(
                    name: "fk_import_load_portfolios_asana_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "asana_portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_portfolios_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_portfolios_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "review_types",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                default_reviewer = table.Column<int>(type: "integer", nullable: false),
                due_working_days = table.Column<int>(type: "integer", nullable: false),
                rule = table.Column<int>(type: "integer", nullable: false),
                approvals_asked = table.Column<int>(type: "integer", nullable: true),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                deliverable_kind_id = table.Column<long>(type: "bigint", nullable: true),
                outcomes_declined = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                outcomes_is_decline_hidden = table.Column<bool>(type: "boolean", nullable: false),
                outcomes_revision_asked = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_approve = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_is_reject_hidden = table.Column<bool>(type: "boolean", nullable: false),
                verdicts_reject = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_request_changes = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_types", x => x.id);
                table.ForeignKey(
                    name: "fk_review_types_deliverable_kinds_deliverable_kind_id",
                    column: x => x.deliverable_kind_id,
                    principalTable: "deliverable_kinds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_review_types_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_members",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_members", x => new { x.project_template_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_template_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_members_project_templates_project_template",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false),
                content = table.Column<string>(type: "jsonb", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                saved_by_id = table.Column<long>(type: "bigint", nullable: false),
                saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_parts", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_parts_people_saved_by_id",
                    column: x => x.saved_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_template_parts_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_required_reviewers",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_required_reviewers", x => new { x.project_template_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_template_required_reviewers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_required_reviewers_project_templates_proje",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_roles",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_roles", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_roles_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_sections_project_templates_project_templat",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_fields",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_fields", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolio_fields_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_members",
            columns: table => new
            {
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_members", x => new { x.portfolio_id, x.person_id });
                table.ForeignKey(
                    name: "fk_portfolio_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_members_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_portfolios",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_portfolios", x => new { x.project_template_id, x.portfolio_id });
                table.ForeignKey(
                    name: "fk_project_template_portfolios_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_portfolios_project_templates_project_templ",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "custom_fields",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_off_list = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_custom_fields", x => x.id);
                table.ForeignKey(
                    name: "fk_custom_fields_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_fields",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('custom_fields_id_seq')"),
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_fields", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_fields_project_templates_project_template_",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "opened_reports",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_opened_reports", x => x.id);
                table.CheckConstraint("ck_opened_reports_one_subject", "num_nonnulls(team_id, project_id, portfolio_id) = 1");
                table.ForeignKey(
                    name: "fk_opened_reports_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_opened_reports_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_opened_reports_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_opened_reports_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_items",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                portfolio_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                nested_portfolio_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_items", x => x.id);
                table.CheckConstraint("ck_portfolio_items_one_item", "(project_id IS NULL) <> (nested_portfolio_id IS NULL)");
                table.ForeignKey(
                    name: "fk_portfolio_items_portfolios_nested_portfolio_id",
                    column: x => x.nested_portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_items_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_items_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_members",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_members", x => new { x.project_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_members_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_pins",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_pins", x => new { x.person_id, x.project_id });
                table.ForeignKey(
                    name: "fk_project_pins_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_pins_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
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

        migrationBuilder.CreateTable(
            name: "project_roles",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_roles", x => new { x.project_id, x.person_id });
                table.ForeignKey(
                    name: "fk_project_roles_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_roles_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                what = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                why = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                decided_on = table.Column<DateOnly>(type: "date", nullable: false),
                listed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                withdrawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                withdrawn_by_id = table.Column<long>(type: "bigint", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false),
                what_search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decisions", x => x.id);
                table.ForeignKey(
                    name: "fk_recorded_decisions_people_withdrawn_by_id",
                    column: x => x.withdrawn_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_recorded_decisions_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rules",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                is_on = table.Column<bool>(type: "boolean", nullable: false),
                waits_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                trigger_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                trigger_choice = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                trigger_section_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                trigger_person_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_team_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_role_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_field_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_option_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_tag_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_form_id = table.Column<long>(type: "bigint", nullable: true),
                trigger_date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                trigger_day_offset = table.Column<int>(type: "integer", nullable: true),
                trigger_day_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                conditions_text = table.Column<string>(type: "text", nullable: true),
                can_run_on_subtasks = table.Column<bool>(type: "boolean", nullable: false),
                can_be_set_off_by_rules = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                saved_by_id = table.Column<long>(type: "bigint", nullable: false),
                saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                health = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rules", x => x.id);
                table.CheckConstraint("ck_rules_one_holder", "num_nonnulls(project_id, team_id, person_id) = 1");
                table.ForeignKey(
                    name: "fk_rules_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rules_people_saved_by_id",
                    column: x => x.saved_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_rules_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rules_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "saved_views",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                page = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                project_template_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                owner_id = table.Column<long>(type: "bigint", nullable: true),
                layout = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                calendar_span = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                completion_filter = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                window_days = table.Column<int>(type: "integer", nullable: true),
                since = table.Column<DateOnly>(type: "date", nullable: true),
                filter_text = table.Column<string>(type: "text", nullable: true),
                sort = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                is_sort_descending = table.Column<bool>(type: "boolean", nullable: false),
                is_done_grouped = table.Column<bool>(type: "boolean", nullable: false),
                queue = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_views", x => x.id);
                table.ForeignKey(
                    name: "fk_saved_views_people_owner_id",
                    column: x => x.owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_views_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_views_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_views_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_sections_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "status_updates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                progress_task_count = table.Column<int>(type: "integer", nullable: true),
                progress_completed_task_count = table.Column<int>(type: "integer", nullable: true),
                progress_milestone_count = table.Column<int>(type: "integer", nullable: true),
                progress_reached_milestone_count = table.Column<int>(type: "integer", nullable: true),
                progress_late_task_count = table.Column<int>(type: "integer", nullable: true),
                value = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                current_progress = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                next_steps = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: true),
                posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_edited = table.Column<bool>(type: "boolean", nullable: false),
                is_imported = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_status_updates", x => x.id);
                table.ForeignKey(
                    name: "fk_status_updates_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_status_updates_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_templates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                project_template_id = table.Column<long>(type: "bigint", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<long>(type: "bigint", nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_by_id = table.Column<long>(type: "bigint", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_templates", x => x.id);
                table.CheckConstraint("ck_task_templates_one_owner", "num_nonnulls(project_id, project_template_id) = 1");
                table.ForeignKey(
                    name: "fk_task_templates_people_changed_by_id",
                    column: x => x.changed_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_templates_people_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_templates_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_task_templates_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_templates_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "former_project_tags",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_former_project_tags", x => new { x.project_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_former_project_tags_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_former_project_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_tags",
            columns: table => new
            {
                project_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_tags", x => new { x.project_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_project_tags_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_template_tags",
            columns: table => new
            {
                project_template_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_tags", x => new { x.project_template_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_project_template_tags_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_template_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "asana_goal_connections",
            columns: table => new
            {
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_asana_goal_connections", x => new { x.goal_id, x.gid });
                table.ForeignKey(
                    name: "fk_asana_goal_connections_asana_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "asana_goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "import_load_goals",
            columns: table => new
            {
                load_id = table.Column<long>(type: "bigint", nullable: false),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                is_done = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_load_goals", x => new { x.load_id, x.goal_id });
                table.ForeignKey(
                    name: "fk_import_load_goals_asana_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "asana_goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_goals_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_import_load_goals_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "portfolio_field_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                portfolio_field_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_field_options", x => x.id);
                table.ForeignKey(
                    name: "fk_portfolio_field_options_portfolio_fields_portfolio_field_id",
                    column: x => x.portfolio_field_id,
                    principalTable: "portfolio_fields",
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
            name: "project_template_field_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('custom_field_options_id_seq')"),
                project_template_field_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_template_field_options", x => x.id);
                table.ForeignKey(
                    name: "fk_project_template_field_options_project_template_fields_proj",
                    column: x => x.project_template_field_id,
                    principalTable: "project_template_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decision_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                from_what = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                from_why = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: true),
                from_decided_on = table.Column<DateOnly>(type: "date", nullable: true),
                from_deciders = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                linked_task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                unlinked_task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                superseded_decision_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                unsuperseded_decision_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                superseded_request_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                unsuperseded_request_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                attachment_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decision_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_recorded_decision_changes_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_recorded_decision_changes_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decision_deciders",
            columns: table => new
            {
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decision_deciders", x => new { x.decision_id, x.person_id });
                table.ForeignKey(
                    name: "fk_recorded_decision_deciders_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_recorded_decision_deciders_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_activities",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: true),
                actor_kind = table.Column<int>(type: "integer", nullable: false),
                rule_id = table.Column<long>(type: "bigint", nullable: true),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                from_visibility = table.Column<int>(type: "integer", nullable: true),
                to_visibility = table.Column<int>(type: "integer", nullable: true),
                from_cadence = table.Column<int>(type: "integer", nullable: true),
                to_cadence = table.Column<int>(type: "integer", nullable: true),
                from_shift_mode = table.Column<int>(type: "integer", nullable: true),
                to_shift_mode = table.Column<int>(type: "integer", nullable: true),
                from_date = table.Column<DateOnly>(type: "date", nullable: true),
                to_date = table.Column<DateOnly>(type: "date", nullable: true),
                milestone_id = table.Column<long>(type: "bigint", nullable: true),
                from_owner_id = table.Column<long>(type: "bigint", nullable: true),
                to_owner_id = table.Column<long>(type: "bigint", nullable: true),
                role_person_id = table.Column<long>(type: "bigint", nullable: true),
                from_label_or_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                to_label_or_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_project_activities_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_project_activities_people_from_owner_id",
                    column: x => x.from_owner_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_project_activities_people_role_person_id",
                    column: x => x.role_person_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_project_activities_people_to_owner_id",
                    column: x => x.to_owner_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_project_activities_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_project_activities_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "rule_actions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                role_id = table.Column<long>(type: "bigint", nullable: true),
                comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                follower_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                follower_role_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                roles = table.Column<int>(type: "integer", nullable: false),
                field_id = table.Column<long>(type: "bigint", nullable: true),
                field_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                field_number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true),
                tag_id = table.Column<long>(type: "bigint", nullable: true),
                date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                counted_from = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                day_offset = table.Column<int>(type: "integer", nullable: true),
                day_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                new_tasks = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_actions", x => x.id);
                table.ForeignKey(
                    name: "fk_rule_actions_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_field_namings",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                field_ids = table.Column<long[]>(type: "bigint[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_field_namings", x => new { x.rule_id, x.name, x.kind });
                table.ForeignKey(
                    name: "fk_rule_field_namings_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_namings",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                thing = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                thing_id = table.Column<long>(type: "bigint", nullable: false),
                is_needed_to_run = table.Column<bool>(type: "boolean", nullable: false),
                fault = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_namings", x => new { x.rule_id, x.thing, x.thing_id });
                table.ForeignKey(
                    name: "fk_rule_namings_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_seats",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_seats", x => new { x.rule_id, x.person_id });
                table.ForeignKey(
                    name: "fk_rule_seats_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_seats_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "forms",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                introduction = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                after_sending = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                audience = table.Column<int>(type: "integer", nullable: false),
                link_key = table.Column<Guid>(type: "uuid", nullable: false),
                pace = table.Column<int>(type: "integer", nullable: false),
                name_ask = table.Column<int>(type: "integer", nullable: false),
                email_ask = table.Column<int>(type: "integer", nullable: false),
                is_offered = table.Column<bool>(type: "boolean", nullable: false),
                is_named_by_pattern = table.Column<bool>(type: "boolean", nullable: false),
                is_assigning_nobody = table.Column<bool>(type: "boolean", nullable: false),
                intake_team_id = table.Column<long>(type: "bigint", nullable: true),
                deleted_team_id = table.Column<long>(type: "bigint", nullable: true),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                saves = table.Column<int>(type: "integer", nullable: false),
                saved_by_id = table.Column<long>(type: "bigint", nullable: false),
                saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_forms", x => x.id);
                table.ForeignKey(
                    name: "fk_forms_gone_teams_deleted_team_id",
                    column: x => x.deleted_team_id,
                    principalTable: "gone_teams",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_forms_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_forms_people_saved_by_id",
                    column: x => x.saved_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_forms_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_forms_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_forms_teams_intake_team_id",
                    column: x => x.intake_team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "section_folds",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_section_folds", x => new { x.person_id, x.section_id });
                table.ForeignKey(
                    name: "fk_section_folds_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_section_folds_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "status_update_comments",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                status_update_id = table.Column<long>(type: "bigint", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_status_update_comments", x => x.id);
                table.ForeignKey(
                    name: "fk_status_update_comments_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_status_update_comments_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_status_update_comments_status_updates_status_update_id",
                    column: x => x.status_update_id,
                    principalTable: "status_updates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "status_update_likes",
            columns: table => new
            {
                status_update_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_status_update_likes", x => new { x.status_update_id, x.person_id });
                table.ForeignKey(
                    name: "fk_status_update_likes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_status_update_likes_status_updates_status_update_id",
                    column: x => x.status_update_id,
                    principalTable: "status_updates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_template_tasks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_template_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                depth = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false),
                start_after = table.Column<int>(type: "integer", nullable: true),
                due_after = table.Column<int>(type: "integer", nullable: true),
                assignee_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id = table.Column<long>(type: "bigint", nullable: true),
                deleted_team_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_role_id = table.Column<long>(type: "bigint", nullable: true),
                is_milestone = table.Column<bool>(type: "boolean", nullable: false),
                repeat_interval = table.Column<int>(type: "integer", nullable: true),
                repeat_kind = table.Column<int>(type: "integer", nullable: true),
                repeat_unit = table.Column<int>(type: "integer", nullable: true),
                repeat_weekdays = table.Column<int[]>(type: "integer[]", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_template_tasks", x => x.id);
                table.ForeignKey(
                    name: "fk_task_template_tasks_gone_teams_deleted_team_id",
                    column: x => x.deleted_team_id,
                    principalTable: "gone_teams",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_task_template_tasks_people_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_template_tasks_project_template_roles_assignee_role_id",
                    column: x => x.assignee_role_id,
                    principalTable: "project_template_roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_task_template_tasks_task_templates_task_template_id",
                    column: x => x.task_template_id,
                    principalTable: "task_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_template_tasks_teams_assignee_team_id",
                    column: x => x.assignee_team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "portfolio_field_values",
            columns: table => new
            {
                portfolio_item_id = table.Column<long>(type: "bigint", nullable: false),
                portfolio_field_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_portfolio_field_values", x => new { x.portfolio_item_id, x.portfolio_field_id });
                table.ForeignKey(
                    name: "fk_portfolio_field_values_portfolio_field_options_option_id",
                    column: x => x.option_id,
                    principalTable: "portfolio_field_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_field_values_portfolio_fields_portfolio_field_id",
                    column: x => x.portfolio_field_id,
                    principalTable: "portfolio_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_portfolio_field_values_portfolio_items_portfolio_item_id",
                    column: x => x.portfolio_item_id,
                    principalTable: "portfolio_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_description_revisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                activity_id = table.Column<long>(type: "bigint", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_description_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_project_description_revisions_project_activities_activity_id",
                    column: x => x.activity_id,
                    principalTable: "project_activities",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "form_questions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                form_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                fills = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                custom_field_id = table.Column<long>(type: "bigint", nullable: true),
                label = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                help_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                is_section_picker = table.Column<bool>(type: "boolean", nullable: false),
                min_number = table.Column<decimal>(type: "numeric", nullable: true),
                max_number = table.Column<decimal>(type: "numeric", nullable: true),
                is_whole_number = table.Column<bool>(type: "boolean", nullable: false),
                max_characters = table.Column<int>(type: "integer", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_questions", x => x.id);
                table.ForeignKey(
                    name: "fk_form_questions_custom_fields_custom_field_id",
                    column: x => x.custom_field_id,
                    principalTable: "custom_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_form_questions_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "outside_days",
            columns: table => new
            {
                form_id = table.Column<long>(type: "bigint", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                requests = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outside_days", x => x.form_id);
                table.ForeignKey(
                    name: "fk_outside_days_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_dependencies",
            columns: table => new
            {
                blocking_task_id = table.Column<long>(type: "bigint", nullable: false),
                blocked_task_id = table.Column<long>(type: "bigint", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_dependencies", x => new { x.blocking_task_id, x.blocked_task_id });
                table.ForeignKey(
                    name: "fk_template_dependencies_task_template_tasks_blocked_task_id",
                    column: x => x.blocked_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_dependencies_task_template_tasks_blocking_task_id",
                    column: x => x.blocking_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_fields",
            columns: table => new
            {
                custom_field_id = table.Column<long>(type: "bigint", nullable: false),
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_fields", x => new { x.task_template_task_id, x.custom_field_id });
                table.ForeignKey(
                    name: "fk_template_task_fields_custom_field_options_option_id",
                    column: x => x.option_id,
                    principalTable: "custom_field_options",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_template_task_fields_custom_fields_custom_field_id",
                    column: x => x.custom_field_id,
                    principalTable: "custom_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_fields_task_template_tasks_task_template_task",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_followers",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_followers", x => new { x.task_template_task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_template_task_followers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_followers_task_template_tasks_task_template_t",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_own_fields",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                field_id = table.Column<long>(type: "bigint", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_own_fields", x => new { x.task_template_task_id, x.field_id });
                table.ForeignKey(
                    name: "fk_template_task_own_fields_project_template_field_options_opt",
                    column: x => x.option_id,
                    principalTable: "project_template_field_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_own_fields_project_template_fields_field_id",
                    column: x => x.field_id,
                    principalTable: "project_template_fields",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_own_fields_task_template_tasks_task_template_",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_projects",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_projects", x => new { x.task_template_task_id, x.project_id });
                table.ForeignKey(
                    name: "fk_template_task_projects_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_projects_task_template_tasks_task_template_ta",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "template_task_tags",
            columns: table => new
            {
                task_template_task_id = table.Column<long>(type: "bigint", nullable: false),
                tag_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_template_task_tags", x => new { x.task_template_task_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_template_task_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_template_task_tags_task_template_tasks_task_template_task_id",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "form_name_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                form_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                question_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_name_parts", x => x.id);
                table.ForeignKey(
                    name: "fk_form_name_parts_form_questions_question_id",
                    column: x => x.question_id,
                    principalTable: "form_questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_form_name_parts_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "form_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                question_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_yes = table.Column<bool>(type: "boolean", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                field_option_id = table.Column<long>(type: "bigint", nullable: true),
                tag_id = table.Column<long>(type: "bigint", nullable: true),
                section_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_options", x => x.id);
                table.ForeignKey(
                    name: "fk_form_options_custom_field_options_field_option_id",
                    column: x => x.field_option_id,
                    principalTable: "custom_field_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_form_options_form_questions_question_id",
                    column: x => x.question_id,
                    principalTable: "form_questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_form_options_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_form_options_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "form_conditions",
            columns: table => new
            {
                question_id = table.Column<long>(type: "bigint", nullable: false),
                option_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_conditions", x => new { x.question_id, x.option_id });
                table.ForeignKey(
                    name: "fk_form_conditions_form_options_option_id",
                    column: x => x.option_id,
                    principalTable: "form_options",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_form_conditions_form_questions_question_id",
                    column: x => x.question_id,
                    principalTable: "form_questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "access_requests",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                requester_id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                goal_id = table.Column<long>(type: "bigint", nullable: true),
                state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                answered_by_id = table.Column<long>(type: "bigint", nullable: true),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_access_requests", x => x.id);
                table.CheckConstraint("ck_access_requests_one_item", "num_nonnulls(project_id, portfolio_id, goal_id) = 1");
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

        migrationBuilder.CreateTable(
            name: "appreciation_news",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                giver_id = table.Column<long>(type: "bigint", nullable: false),
                recipient_id = table.Column<long>(type: "bigint", nullable: false),
                told_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appreciation_news", x => new { x.task_id, x.giver_id, x.recipient_id });
                table.ForeignKey(
                    name: "fk_appreciation_news_people_giver_id",
                    column: x => x.giver_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appreciation_news_people_recipient_id",
                    column: x => x.recipient_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "appreciations",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                celebration = table.Column<int>(type: "integer", nullable: false),
                given_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                thanked_person_id = table.Column<long>(type: "bigint", nullable: true),
                seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appreciations", x => new { x.task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_appreciations_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appreciations_people_thanked_person_id",
                    column: x => x.thanked_person_id,
                    principalTable: "people",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "assignment_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                assignee_id_before = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id_before = table.Column<long>(type: "bigint", nullable: true),
                suggested_assignee_id_before = table.Column<long>(type: "bigint", nullable: true),
                assigned_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                intake_entered_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                triage_target_reminded_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                requester_id_before = table.Column<long>(type: "bigint", nullable: true),
                start_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                did_drop_start_date = table.Column<bool>(type: "boolean", nullable: false),
                assignee_id_after = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id_after = table.Column<long>(type: "bigint", nullable: true),
                suggested_assignee_id_after = table.Column<long>(type: "bigint", nullable: true),
                requester_id_after = table.Column<long>(type: "bigint", nullable: true),
                is_closed = table.Column<bool>(type: "boolean", nullable: false),
                is_milestone = table.Column<bool>(type: "boolean", nullable: false),
                added_follower_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                added_hand_off_id = table.Column<long>(type: "bigint", nullable: true),
                held_assigned_to_person_id = table.Column<long>(type: "bigint", nullable: true),
                held_landed_in_team_id = table.Column<long>(type: "bigint", nullable: true),
                question_asker_after_person_id = table.Column<long>(type: "bigint", nullable: true),
                question_asker_after_team_id = table.Column<long>(type: "bigint", nullable: true),
                question_asker_before_person_id = table.Column<long>(type: "bigint", nullable: true),
                question_asker_before_team_id = table.Column<long>(type: "bigint", nullable: true),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false),
                cause_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_assignment_changes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "attachments",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                recorded_decision_id = table.Column<long>(type: "bigint", nullable: true),
                form_id = table.Column<long>(type: "bigint", nullable: true),
                task_template_id = table.Column<long>(type: "bigint", nullable: true),
                task_template_task_id = table.Column<long>(type: "bigint", nullable: true),
                private_note_id = table.Column<long>(type: "bigint", nullable: true),
                goal_id = table.Column<long>(type: "bigint", nullable: true),
                project_template_id = table.Column<long>(type: "bigint", nullable: true),
                is_text_picture = table.Column<bool>(type: "boolean", nullable: false),
                left_text_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment_id = table.Column<long>(type: "bigint", nullable: true),
                review_round_id = table.Column<long>(type: "bigint", nullable: true),
                decision_round_id = table.Column<long>(type: "bigint", nullable: true),
                is_draft = table.Column<bool>(type: "boolean", nullable: false),
                draft_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                storage_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                size = table.Column<long>(type: "bigint", nullable: false),
                scan = table.Column<int>(type: "integer", nullable: false),
                has_small_copy = table.Column<bool>(type: "boolean", nullable: false),
                added_by_id = table.Column<long>(type: "bigint", nullable: true),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_attachments", x => x.id);
                table.CheckConstraint("ck_attachments_one_owner", "num_nonnulls(task_id, project_id, form_id, task_template_id, private_note_id, goal_id, project_template_id) = 1");
                table.ForeignKey(
                    name: "fk_attachments_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_people_added_by_id",
                    column: x => x.added_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_attachments_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_attachments_private_notes_private_note_id",
                    column: x => x.private_note_id,
                    principalTable: "private_notes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_project_templates_project_template_id",
                    column: x => x.project_template_id,
                    principalTable: "project_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_recorded_decisions_recorded_decision_id",
                    column: x => x.recorded_decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_task_template_tasks_task_template_task_id",
                    column: x => x.task_template_task_id,
                    principalTable: "task_template_tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_attachments_task_templates_task_template_id",
                    column: x => x.task_template_id,
                    principalTable: "task_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "wizard_answers_files",
            columns: table => new
            {
                attachment_id = table.Column<long>(type: "bigint", nullable: false),
                round_id = table.Column<long>(type: "bigint", nullable: true),
                answered = table.Column<int>(type: "integer", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                replies = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_answers_files", x => x.attachment_id);
                table.ForeignKey(
                    name: "fk_wizard_answers_files_attachments_attachment_id",
                    column: x => x.attachment_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_answers_files_attachments_round_id",
                    column: x => x.round_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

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
                    name: "fk_comment_likes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "comments",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: true),
                author_kind = table.Column<int>(type: "integer", nullable: false),
                rule_id = table.Column<long>(type: "bigint", nullable: true),
                body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_comments", x => x.id);
                table.ForeignKey(
                    name: "fk_comments_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_comments_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_comments_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "mentions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                comment_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                target_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_mentions", x => x.id);
                table.ForeignKey(
                    name: "fk_mentions_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "date_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                original_due_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                is_shift = table.Column<bool>(type: "boolean", nullable: false),
                did_count_push = table.Column<bool>(type: "boolean", nullable: false),
                pause_id = table.Column<long>(type: "bigint", nullable: true),
                pause_due_date_changed_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                milestone_activity_id = table.Column<long>(type: "bigint", nullable: true),
                should_tell_requester = table.Column<bool>(type: "boolean", nullable: false),
                did_pass_requested = table.Column<bool>(type: "boolean", nullable: false),
                held_blocking_task_id = table.Column<long>(type: "bigint", nullable: true),
                due_from = table.Column<DateOnly>(type: "date", nullable: true),
                due_to = table.Column<DateOnly>(type: "date", nullable: true),
                start_from = table.Column<DateOnly>(type: "date", nullable: true),
                start_to = table.Column<DateOnly>(type: "date", nullable: true),
                stopped_repeat_anchor = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_interval = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_kind = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_scheduled_date = table.Column<DateOnly>(type: "date", nullable: true),
                stopped_repeat_started_by_id = table.Column<long>(type: "bigint", nullable: true),
                stopped_repeat_unit = table.Column<int>(type: "integer", nullable: true),
                stopped_repeat_weekdays = table.Column<int[]>(type: "integer[]", nullable: true),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false),
                cause_id = table.Column<Guid>(type: "uuid", nullable: true),
                held_milestone_late_for = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_date_changes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "decision_options",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                trade_off = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                is_chosen = table.Column<bool>(type: "boolean", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_decision_options", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "decision_requests",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                type_id = table.Column<long>(type: "bigint", nullable: true),
                type_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                outcomes_declined = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                outcomes_is_decline_hidden = table.Column<bool>(type: "boolean", nullable: false),
                outcomes_revision_asked = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_decision_requests", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "decision_rounds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                request_id = table.Column<long>(type: "bigint", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                decider_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                question = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                context = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                answer_by = table.Column<DateOnly>(type: "date", nullable: false),
                answer_working_days = table.Column<int>(type: "integer", nullable: false),
                answer_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                due_soon_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                late_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                author_late_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                answer = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_decision_rounds", x => x.id);
                table.ForeignKey(
                    name: "fk_decision_rounds_decision_requests_request_id",
                    column: x => x.request_id,
                    principalTable: "decision_requests",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_decision_rounds_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_decision_rounds_people_decider_id",
                    column: x => x.decider_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_decision_rounds_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "superseded_decisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                earlier_decision_id = table.Column<long>(type: "bigint", nullable: true),
                request_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_superseded_decisions", x => x.id);
                table.CheckConstraint("ck_superseded_decisions_one_earlier", "(earlier_decision_id IS NULL) <> (request_id IS NULL)");
                table.ForeignKey(
                    name: "fk_superseded_decisions_decision_requests_request_id",
                    column: x => x.request_id,
                    principalTable: "decision_requests",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_superseded_decisions_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_superseded_decisions_recorded_decisions_earlier_decision_id",
                    column: x => x.earlier_decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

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
                approvals_asked = table.Column<int>(type: "integer", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                is_awaited = table.Column<bool>(type: "boolean", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
                type_id = table.Column<long>(type: "bigint", nullable: true),
                type_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                kind_id = table.Column<long>(type: "bigint", nullable: true),
                link = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                verdicts_approve = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_is_reject_hidden = table.Column<bool>(type: "boolean", nullable: false),
                verdicts_reject = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                verdicts_request_changes = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deliverables", x => x.id);
                table.ForeignKey(
                    name: "fk_deliverables_deliverable_kinds_kind_id",
                    column: x => x.kind_id,
                    principalTable: "deliverable_kinds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_deliverables_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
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

        migrationBuilder.CreateTable(
            name: "review_reviewers",
            columns: table => new
            {
                deliverable_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                is_awaited = table.Column<bool>(type: "boolean", nullable: false),
                due_soon_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                late_reminded_for = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_reviewers", x => new { x.deliverable_id, x.person_id });
                table.ForeignKey(
                    name: "fk_review_reviewers_deliverables_deliverable_id",
                    column: x => x.deliverable_id,
                    principalTable: "deliverables",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_review_reviewers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_review_reviewers_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "review_rounds",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                deliverable_id = table.Column<long>(type: "bigint", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                should_keep_approvals = table.Column<bool>(type: "boolean", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                due_date = table.Column<DateOnly>(type: "date", nullable: false),
                due_working_days = table.Column<int>(type: "integer", nullable: false),
                due_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                team_due_soon_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                team_late_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                author_late_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                is_mirrored = table.Column<bool>(type: "boolean", nullable: false),
                mirrored_outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                should_require_merge = table.Column<bool>(type: "boolean", nullable: false),
                is_started_by_git_hub = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_review_rounds", x => x.id);
                table.ForeignKey(
                    name: "fk_review_rounds_deliverables_deliverable_id",
                    column: x => x.deliverable_id,
                    principalTable: "deliverables",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_review_rounds_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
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
            name: "review_verdicts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                reviewer_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                comment = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                is_before_return = table.Column<bool>(type: "boolean", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false)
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

        migrationBuilder.CreateTable(
            name: "dependencies",
            columns: table => new
            {
                blocking_task_id = table.Column<long>(type: "bigint", nullable: false),
                blocked_task_id = table.Column<long>(type: "bigint", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_dependencies", x => new { x.blocking_task_id, x.blocked_task_id });
            });

        migrationBuilder.CreateTable(
            name: "description_revisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                activity_id = table.Column<long>(type: "bigint", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_description_revisions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "drafts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                author_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                goal_id = table.Column<long>(type: "bigint", nullable: true),
                status_update_id = table.Column<long>(type: "bigint", nullable: true),
                deliverable_id = table.Column<long>(type: "bigint", nullable: true),
                form_id = table.Column<long>(type: "bigint", nullable: true),
                text = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                next_steps = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                value = table.Column<int>(type: "integer", nullable: true),
                goal_status = table.Column<int>(type: "integer", nullable: true),
                answers = table.Column<string>(type: "json", nullable: true),
                is_task_closed_at_start = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                links = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_drafts", x => x.id);
                table.CheckConstraint("ck_drafts_one_place", "num_nonnulls(task_id, project_id, goal_id, status_update_id, deliverable_id, form_id) = 1");
                table.ForeignKey(
                    name: "fk_drafts_deliverables_deliverable_id",
                    column: x => x.deliverable_id,
                    principalTable: "deliverables",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_drafts_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_drafts_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_drafts_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_drafts_status_updates_status_update_id",
                    column: x => x.status_update_id,
                    principalTable: "status_updates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "due_date_pauses",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                paused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                resumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                due_date_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                late_days = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_due_date_pauses", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "filled_forms",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                form_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_filled_forms", x => new { x.task_id, x.form_id });
                table.ForeignKey(
                    name: "fk_filled_forms_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "goal_activities",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: true),
                actor_kind = table.Column<int>(type: "integer", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                from_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                to_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                from_owner_id = table.Column<long>(type: "bigint", nullable: true),
                to_owner_id = table.Column<long>(type: "bigint", nullable: true),
                from_cadence = table.Column<int>(type: "integer", nullable: true),
                to_cadence = table.Column<int>(type: "integer", nullable: true),
                item_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                subgoal_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                from_weight = table.Column<int>(type: "integer", nullable: true),
                to_weight = table.Column<int>(type: "integer", nullable: true),
                from_visibility = table.Column<int>(type: "integer", nullable: true),
                to_visibility = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                status_update_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                from_measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                from_measure_start = table.Column<decimal>(type: "numeric", nullable: true),
                from_measure_target = table.Column<decimal>(type: "numeric", nullable: true),
                from_measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                from_period_ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                from_period_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                from_period_number = table.Column<int>(type: "integer", nullable: true),
                from_period_starts_on = table.Column<DateOnly>(type: "date", nullable: true),
                to_measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                to_measure_start = table.Column<decimal>(type: "numeric", nullable: true),
                to_measure_target = table.Column<decimal>(type: "numeric", nullable: true),
                to_measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                to_period_ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                to_period_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                to_period_number = table.Column<int>(type: "integer", nullable: true),
                to_period_starts_on = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_activities_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goal_activities_people_from_owner_id",
                    column: x => x.from_owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goal_activities_people_to_owner_id",
                    column: x => x.to_owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goal_activities_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_goal_activities_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "goal_description_revisions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                activity_id = table.Column<long>(type: "bigint", nullable: false),
                before = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                after = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_description_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_description_revisions_goal_activities_activity_id",
                    column: x => x.activity_id,
                    principalTable: "goal_activities",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "goal_connections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                subgoal_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                weight = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_connections", x => x.id);
                table.CheckConstraint("ck_goal_connections_one_item", "num_nonnulls(subgoal_id, project_id, portfolio_id) = 1");
                table.ForeignKey(
                    name: "fk_goal_connections_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_connections_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "goal_members",
            columns: table => new
            {
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_members", x => new { x.goal_id, x.person_id });
                table.ForeignKey(
                    name: "fk_goal_members_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "goal_status_update_likes",
            columns: table => new
            {
                status_update_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_status_update_likes", x => new { x.status_update_id, x.person_id });
                table.ForeignKey(
                    name: "fk_goal_status_update_likes_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "goal_status_updates",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                progress_current = table.Column<decimal>(type: "numeric", nullable: true),
                progress_measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                progress_measure_start = table.Column<decimal>(type: "numeric", nullable: true),
                progress_measure_target = table.Column<decimal>(type: "numeric", nullable: true),
                progress_measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                value = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                current_progress = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                next_steps = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                author_id = table.Column<long>(type: "bigint", nullable: true),
                posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_edited = table.Column<bool>(type: "boolean", nullable: false),
                is_imported = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_status_updates", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_status_updates_people_author_id",
                    column: x => x.author_id,
                    principalTable: "people",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "goals",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                visibility = table.Column<int>(type: "integer", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                owner_id = table.Column<long>(type: "bigint", nullable: true),
                status_cadence = table.Column<int>(type: "integer", nullable: false),
                status_cadence_set_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                reminders_set_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                update_reminded_for = table.Column<DateOnly>(type: "date", nullable: true),
                period_reminded_of = table.Column<DateOnly>(type: "date", nullable: true),
                period_reminded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false),
                line = table.Column<int>(type: "integer", nullable: false),
                line_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                closing_update_id = table.Column<long>(type: "bigint", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false),
                name_search_text = table.Column<string>(type: "text", nullable: false),
                import_load_id = table.Column<long>(type: "bigint", nullable: true),
                asana_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                measure_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                measure_start = table.Column<decimal>(type: "numeric", nullable: false),
                measure_target = table.Column<decimal>(type: "numeric", nullable: false),
                measure_unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                period_ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                period_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                period_number = table.Column<int>(type: "integer", nullable: false),
                period_starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goals", x => x.id);
                table.ForeignKey(
                    name: "fk_goals_goal_status_updates_closing_update_id",
                    column: x => x.closing_update_id,
                    principalTable: "goal_status_updates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_goals_import_loads_import_load_id",
                    column: x => x.import_load_id,
                    principalTable: "import_loads",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_goals_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_goals_people_owner_id",
                    column: x => x.owner_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_goals_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "goal_values",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                goal_id = table.Column<long>(type: "bigint", nullable: false),
                line = table.Column<int>(type: "integer", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                number = table.Column<decimal>(type: "numeric", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                day = table.Column<DateOnly>(type: "date", nullable: true),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_goal_values", x => x.id);
                table.ForeignKey(
                    name: "fk_goal_values_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_goal_values_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "hand_offs",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_hand_offs", x => x.id);
                table.ForeignKey(
                    name: "fk_hand_offs_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_hand_offs_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "held_conflicts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_held_conflicts", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "inbox_item_decision_rounds",
            columns: table => new
            {
                inbox_item_id = table.Column<long>(type: "bigint", nullable: false),
                decision_round_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_item_decision_rounds", x => new { x.inbox_item_id, x.decision_round_id });
                table.ForeignKey(
                    name: "fk_inbox_item_decision_rounds_decision_rounds_decision_round_id",
                    column: x => x.decision_round_id,
                    principalTable: "decision_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "inbox_item_review_rounds",
            columns: table => new
            {
                inbox_item_id = table.Column<long>(type: "bigint", nullable: false),
                review_round_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_item_review_rounds", x => new { x.inbox_item_id, x.review_round_id });
                table.ForeignKey(
                    name: "fk_inbox_item_review_rounds_review_rounds_review_round_id",
                    column: x => x.review_round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "inbox_items",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                recipient_id = table.Column<long>(type: "bigint", nullable: false),
                queue = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: true),
                actor_kind = table.Column<int>(type: "integer", nullable: false),
                rule_id = table.Column<long>(type: "bigint", nullable: true),
                cause_id = table.Column<Guid>(type: "uuid", nullable: true),
                task_id = table.Column<long>(type: "bigint", nullable: true),
                agent_connection_id = table.Column<long>(type: "bigint", nullable: true),
                comment_id = table.Column<long>(type: "bigint", nullable: true),
                status_update_comment_id = table.Column<long>(type: "bigint", nullable: true),
                verdict_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                refused_items = table.Column<int>(type: "integer", nullable: true),
                mapping_rows = table.Column<int>(type: "integer", nullable: true),
                asana_project_id = table.Column<long>(type: "bigint", nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                form_id = table.Column<long>(type: "bigint", nullable: true),
                portfolio_id = table.Column<long>(type: "bigint", nullable: true),
                goal_id = table.Column<long>(type: "bigint", nullable: true),
                goal_result = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                goal_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                access_request_id = table.Column<long>(type: "bigint", nullable: true),
                wizard_round_id = table.Column<long>(type: "bigint", nullable: true),
                in_front_id = table.Column<long>(type: "bigint", nullable: true),
                group_key = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                group_number = table.Column<int>(type: "integer", nullable: false),
                is_group_closed = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                snoozed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                is_mentioned_in_answer = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_items", x => x.id);
                table.ForeignKey(
                    name: "fk_inbox_items_access_requests_access_request_id",
                    column: x => x.access_request_id,
                    principalTable: "access_requests",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_agent_connections_agent_connection_id",
                    column: x => x.agent_connection_id,
                    principalTable: "agent_connections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_asana_projects_asana_project_id",
                    column: x => x.asana_project_id,
                    principalTable: "asana_projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_forms_form_id",
                    column: x => x.form_id,
                    principalTable: "forms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_inbox_items_goals_goal_id",
                    column: x => x.goal_id,
                    principalTable: "goals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_inbox_items_in_front_id",
                    column: x => x.in_front_id,
                    principalTable: "inbox_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_inbox_items_people_recipient_id",
                    column: x => x.recipient_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_portfolios_portfolio_id",
                    column: x => x.portfolio_id,
                    principalTable: "portfolios",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_review_verdicts_verdict_id",
                    column: x => x.verdict_id,
                    principalTable: "review_verdicts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_inbox_items_status_update_comments_status_update_comment_id",
                    column: x => x.status_update_comment_id,
                    principalTable: "status_update_comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_inbox_items_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notice_deliveries",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                inbox_item_id = table.Column<long>(type: "bigint", nullable: false),
                channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                receiver_id = table.Column<long>(type: "bigint", nullable: false),
                queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                taken_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                should_wait_for_reminder_hour = table.Column<bool>(type: "boolean", nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                failing_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notice_deliveries", x => x.id);
                table.ForeignKey(
                    name: "fk_notice_deliveries_inbox_items_inbox_item_id",
                    column: x => x.inbox_item_id,
                    principalTable: "inbox_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "my_task_places",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                rank = table.Column<long>(type: "bigint", nullable: false),
                is_back = table.Column<bool>(type: "boolean", nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                has_left = table.Column<bool>(type: "boolean", nullable: false),
                left_by_token = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_my_task_places", x => new { x.person_id, x.task_id });
                table.ForeignKey(
                    name: "fk_my_task_places_my_task_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "my_task_sections",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_my_task_places_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recorded_decision_tasks",
            columns: table => new
            {
                decision_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recorded_decision_tasks", x => new { x.decision_id, x.task_id });
                table.ForeignKey(
                    name: "fk_recorded_decision_tasks_recorded_decisions_decision_id",
                    column: x => x.decision_id,
                    principalTable: "recorded_decisions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "related_tasks",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                related_id = table.Column<long>(type: "bigint", nullable: false),
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_related_tasks", x => new { x.task_id, x.related_id });
            });

        migrationBuilder.CreateTable(
            name: "round_asks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                review_round_id = table.Column<long>(type: "bigint", nullable: true),
                decision_round_id = table.Column<long>(type: "bigint", nullable: true),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                first_ask_id = table.Column<long>(type: "bigint", nullable: true),
                asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                due_date = table.Column<DateOnly>(type: "date", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ending = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                is_passed_on = table.Column<bool>(type: "boolean", nullable: false),
                is_from_import = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_round_asks", x => x.id);
                table.ForeignKey(
                    name: "fk_round_asks_decision_rounds_decision_round_id",
                    column: x => x.decision_round_id,
                    principalTable: "decision_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_round_asks_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_round_asks_review_rounds_review_round_id",
                    column: x => x.review_round_id,
                    principalTable: "review_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_round_asks_round_asks_first_ask_id",
                    column: x => x.first_ask_id,
                    principalTable: "round_asks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_round_asks_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "rule_date_causes",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                on = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_date_causes", x => new { x.task_id, x.date, x.on, x.rule_id });
                table.ForeignKey(
                    name: "fk_rule_date_causes_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_date_runs",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                on = table.Column<DateOnly>(type: "date", nullable: false),
                offset = table.Column<int>(type: "integer", nullable: false),
                unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_date_runs", x => new { x.rule_id, x.task_id, x.date, x.on, x.offset, x.unit });
                table.ForeignKey(
                    name: "fk_rule_date_runs_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_intake_causes",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                team_id = table.Column<long>(type: "bigint", nullable: false),
                rule_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_intake_causes", x => new { x.task_id, x.team_id, x.rule_id });
                table.ForeignKey(
                    name: "fk_rule_intake_causes_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_intake_causes_teams_team_id",
                    column: x => x.team_id,
                    principalTable: "teams",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_run_actions",
            columns: table => new
            {
                position = table.Column<int>(type: "integer", nullable: false),
                run_id = table.Column<long>(type: "bigint", nullable: false),
                skipped_for = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                person_id = table.Column<long>(type: "bigint", nullable: true),
                team_id = table.Column<long>(type: "bigint", nullable: true),
                role_id = table.Column<long>(type: "bigint", nullable: true),
                comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                follower_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                follower_role_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                roles = table.Column<int>(type: "integer", nullable: false),
                field_id = table.Column<long>(type: "bigint", nullable: true),
                field_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                field_number = table.Column<decimal>(type: "numeric", nullable: true),
                option_id = table.Column<long>(type: "bigint", nullable: true),
                tag_id = table.Column<long>(type: "bigint", nullable: true),
                date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                counted_from = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                day_offset = table.Column<int>(type: "integer", nullable: true),
                day_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                project_id = table.Column<long>(type: "bigint", nullable: true),
                new_tasks = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_run_actions", x => new { x.run_id, x.position });
            });

        migrationBuilder.CreateTable(
            name: "rule_runs",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                set_off_by_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                set_off_by_id = table.Column<long>(type: "bigint", nullable: true),
                set_off_by_rule_id = table.Column<long>(type: "bigint", nullable: true),
                cause_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_stopped = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_runs", x => x.id);
                table.ForeignKey(
                    name: "fk_rule_runs_people_set_off_by_id",
                    column: x => x.set_off_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_rule_runs_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_runs_rules_set_off_by_rule_id",
                    column: x => x.set_off_by_rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "status_changes",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                status_before = table.Column<int>(type: "integer", nullable: false),
                status_after = table.Column<int>(type: "integer", nullable: false),
                closed_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_at_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                is_decline = table.Column<bool>(type: "boolean", nullable: false),
                intake_entered_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                intake_entered_at_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                triage_target_reminded_at_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                start_date_before = table.Column<DateOnly>(type: "date", nullable: true),
                did_drop_start_date = table.Column<bool>(type: "boolean", nullable: false),
                milestone_late_told_for_before = table.Column<DateOnly>(type: "date", nullable: true),
                assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id = table.Column<long>(type: "bigint", nullable: true),
                is_milestone = table.Column<bool>(type: "boolean", nullable: false),
                ended_round_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                withdrawn_request_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                ended_pause_id = table.Column<long>(type: "bigint", nullable: true),
                milestone_activity_id = table.Column<long>(type: "bigint", nullable: true),
                held_released_task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                question_asker_before_person_id = table.Column<long>(type: "bigint", nullable: true),
                question_asker_before_team_id = table.Column<long>(type: "bigint", nullable: true),
                token = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                activity_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                is_notice_held = table.Column<bool>(type: "boolean", nullable: false),
                cause_id = table.Column<Guid>(type: "uuid", nullable: true),
                held_milestone_late_for = table.Column<DateOnly>(type: "date", nullable: true),
                moved_places = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_status_changes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "stopped_followers",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stopped_followers", x => new { x.task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_stopped_followers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "subtask_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_subtask_sections", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "tasks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                parent_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                description = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                description_version = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                pending_type_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                intake_entered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                triage_target_reminded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                requested_date = table.Column<DateOnly>(type: "date", nullable: true),
                due_date = table.Column<DateOnly>(type: "date", nullable: true),
                start_date = table.Column<DateOnly>(type: "date", nullable: true),
                original_due_date = table.Column<DateOnly>(type: "date", nullable: true),
                push_count = table.Column<int>(type: "integer", nullable: false),
                shift_push_count = table.Column<int>(type: "integer", nullable: false),
                is_milestone = table.Column<bool>(type: "boolean", nullable: false),
                is_outside = table.Column<bool>(type: "boolean", nullable: false),
                milestone_late_told_for = table.Column<DateOnly>(type: "date", nullable: true),
                assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id = table.Column<long>(type: "bigint", nullable: true),
                requester_id = table.Column<long>(type: "bigint", nullable: true),
                suggested_assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                question_asked_by_id = table.Column<long>(type: "bigint", nullable: true),
                question_asked_by_team_id = table.Column<long>(type: "bigint", nullable: true),
                is_with_reviewers = table.Column<bool>(type: "boolean", nullable: false),
                deleted_with_task_id = table.Column<long>(type: "bigint", nullable: true),
                deleted_with_project_id = table.Column<long>(type: "bigint", nullable: true),
                search_text = table.Column<string>(type: "text", nullable: false),
                name_search_text = table.Column<string>(type: "text", nullable: false),
                import_load_id = table.Column<long>(type: "bigint", nullable: true),
                asana_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                repeat_anchor = table.Column<int>(type: "integer", nullable: true),
                repeat_interval = table.Column<int>(type: "integer", nullable: true),
                repeat_kind = table.Column<int>(type: "integer", nullable: true),
                repeat_scheduled_date = table.Column<DateOnly>(type: "date", nullable: true),
                repeat_started_by_id = table.Column<long>(type: "bigint", nullable: true),
                repeat_unit = table.Column<int>(type: "integer", nullable: true),
                repeat_weekdays = table.Column<int[]>(type: "integer[]", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tasks", x => x.id);
                table.ForeignKey(
                    name: "fk_tasks_import_loads_import_load_id",
                    column: x => x.import_load_id,
                    principalTable: "import_loads",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_people_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_people_deleted_by_id",
                    column: x => x.deleted_by_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_people_requester_id",
                    column: x => x.requester_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_people_suggested_assignee_id",
                    column: x => x.suggested_assignee_id,
                    principalTable: "people",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_tasks_subtask_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "subtask_sections",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_tasks_parent_id",
                    column: x => x.parent_id,
                    principalTable: "tasks",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_tasks_teams_assignee_team_id",
                    column: x => x.assignee_team_id,
                    principalTable: "teams",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "task_activities",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: true),
                actor_kind = table.Column<int>(type: "integer", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                from = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                to = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                replaced = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                target_id = table.Column<long>(type: "bigint", nullable: true),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                rule_id = table.Column<long>(type: "bigint", nullable: true),
                set_off_by_kind = table.Column<int>(type: "integer", nullable: true),
                set_off_by_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_id = table.Column<long>(type: "bigint", nullable: true),
                assignee_team_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_task_activities_people_actor_id",
                    column: x => x.actor_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_activities_people_set_off_by_id",
                    column: x => x.set_off_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_task_activities_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_task_activities_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_ancestors",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                ancestor_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_ancestors", x => new { x.task_id, x.ancestor_id });
                table.ForeignKey(
                    name: "fk_task_ancestors_tasks_ancestor_id",
                    column: x => x.ancestor_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_ancestors_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_field_values",
            columns: table => new
            {
                custom_field_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                search_text = table.Column<string>(type: "text", nullable: false),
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
                position = table.Column<int>(type: "integer", nullable: false),
                is_expanded = table.Column<bool>(type: "boolean", nullable: false),
                did_own_task_when_project_deleted = table.Column<bool>(type: "boolean", nullable: false)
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
            name: "task_wizard_rounds",
            columns: table => new
            {
                attachment_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_wizard_rounds", x => x.attachment_id);
                table.ForeignKey(
                    name: "fk_task_wizard_rounds_attachments_attachment_id",
                    column: x => x.attachment_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_task_wizard_rounds_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "wizard_answer_sets",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                round_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                answered = table.Column<int>(type: "integer", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                finished_revision = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_answer_sets", x => x.id);
                table.ForeignKey(
                    name: "fk_wizard_answer_sets_attachments_round_id",
                    column: x => x.round_id,
                    principalTable: "attachments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_answer_sets_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_answer_sets_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "work_reviews",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                returned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                state = table.Column<int>(type: "integer", nullable: false),
                has_stale_approval = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_work_reviews", x => x.id);
                table.ForeignKey(
                    name: "fk_work_reviews_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "wizard_asks",
            columns: table => new
            {
                round_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                asked_by_id = table.Column<long>(type: "bigint", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                is_told = table.Column<bool>(type: "boolean", nullable: false),
                asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_asks", x => new { x.round_id, x.person_id });
                table.ForeignKey(
                    name: "fk_wizard_asks_people_asked_by_id",
                    column: x => x.asked_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_asks_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_asks_task_wizard_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "task_wizard_rounds",
                    principalColumn: "attachment_id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_wizard_asks_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "wizard_answers",
            columns: table => new
            {
                set_id = table.Column<long>(type: "bigint", nullable: false),
                question_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                line_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                choice = table.Column<string>(type: "text", nullable: true),
                typed = table.Column<string>(type: "text", nullable: true),
                number = table.Column<decimal>(type: "numeric", nullable: true),
                order = table.Column<List<string>>(type: "text[]", nullable: true),
                winners = table.Column<List<string>>(type: "text[]", nullable: false),
                note = table.Column<string>(type: "text", nullable: false),
                is_by_agent = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wizard_answers", x => new { x.set_id, x.question_id, x.line_id });
                table.ForeignKey(
                    name: "fk_wizard_answers_wizard_answer_sets_set_id",
                    column: x => x.set_id,
                    principalTable: "wizard_answer_sets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_answered_by_id",
            table: "access_requests",
            column: "answered_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_goal_id",
            table: "access_requests",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_access_requests_open_goal",
            table: "access_requests",
            columns: new[] { "requester_id", "goal_id" },
            unique: true,
            filter: "state = 'Open' AND goal_id IS NOT NULL");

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

        migrationBuilder.CreateIndex(
            name: "ix_admin_sign_in_links_person_id",
            table: "admin_sign_in_links",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_admin_sign_in_links_token_hash",
            table: "admin_sign_in_links",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_agent_client_id",
            table: "agent_authorization_codes",
            column: "agent_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_connection_id",
            table: "agent_authorization_codes",
            column: "connection_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_expires_at",
            table: "agent_authorization_codes",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_agent_authorization_codes_person_id",
            table: "agent_authorization_codes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_clients_client_id",
            table: "agent_clients",
            column: "client_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_access_token_hash",
            table: "agent_connections",
            column: "access_token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_agent_client_id",
            table: "agent_connections",
            column: "agent_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_person_id",
            table: "agent_connections",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_agent_connections_refresh_family_hash",
            table: "agent_connections",
            column: "refresh_family_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appreciation_news_giver_id",
            table: "appreciation_news",
            column: "giver_id");

        migrationBuilder.CreateIndex(
            name: "ix_appreciation_news_recipient_id",
            table: "appreciation_news",
            column: "recipient_id");

        migrationBuilder.CreateIndex(
            name: "ix_appreciations_person_id",
            table: "appreciations",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_appreciations_thanked_person_id",
            table: "appreciations",
            column: "thanked_person_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_goal_connections_gid",
            table: "asana_goal_connections",
            column: "gid");

        migrationBuilder.CreateIndex(
            name: "ix_asana_goal_teams_gid",
            table: "asana_goal_teams",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_goal_teams_team_id",
            table: "asana_goal_teams",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_goals_gid",
            table: "asana_goals",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_goals_goal_team_id",
            table: "asana_goals",
            column: "goal_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_imports_token_saved_by_id",
            table: "asana_imports",
            column: "token_saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_portfolio_items_gid",
            table: "asana_portfolio_items",
            column: "gid");

        migrationBuilder.CreateIndex(
            name: "ix_asana_portfolios_gid",
            table: "asana_portfolios",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_portfolios_team_id",
            table: "asana_portfolios",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_asana_projects_gid",
            table: "asana_projects",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_users_gid",
            table: "asana_users",
            column: "gid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_asana_users_person_id",
            table: "asana_users",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_changes_task_id",
            table: "assignment_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_changes_token",
            table: "assignment_changes",
            column: "token",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_attachments_added_by_id",
            table: "attachments",
            column: "added_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_comment_id",
            table: "attachments",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_decision_round_id",
            table: "attachments",
            column: "decision_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_deleted_by_id",
            table: "attachments",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_draft_id",
            table: "attachments",
            column: "draft_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_form_id",
            table: "attachments",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_goal_id",
            table: "attachments",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_left_text_at",
            table: "attachments",
            column: "left_text_at");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_private_note_id",
            table: "attachments",
            column: "private_note_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_project_id",
            table: "attachments",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_project_template_id",
            table: "attachments",
            column: "project_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_recorded_decision_id",
            table: "attachments",
            column: "recorded_decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_review_round_id",
            table: "attachments",
            column: "review_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_storage_key",
            table: "attachments",
            column: "storage_key");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_task_id",
            table: "attachments",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_task_template_id",
            table: "attachments",
            column: "task_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_task_template_task_id",
            table: "attachments",
            column: "task_template_task_id");

        migrationBuilder.CreateIndex(
            name: "ix_comment_likes_person_id",
            table: "comment_likes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_author_id",
            table: "comments",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_deleted_by_id",
            table: "comments",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_rule_id",
            table: "comments",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_task_id_created_at",
            table: "comments",
            columns: new[] { "task_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_custom_field_options_custom_field_id_position",
            table: "custom_field_options",
            columns: new[] { "custom_field_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_custom_fields_project_id_position",
            table: "custom_fields",
            columns: new[] { "project_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_date_changes_task_id",
            table: "date_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_date_changes_token_task_id",
            table: "date_changes",
            columns: new[] { "token", "task_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_decision_options_round_id",
            table: "decision_options",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_requests_task_id",
            table: "decision_requests",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_author_id",
            table: "decision_rounds",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_decider_id",
            table: "decision_rounds",
            column: "decider_id");

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_request_id_number",
            table: "decision_rounds",
            columns: new[] { "request_id", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_decision_rounds_team_id",
            table: "decision_rounds",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverable_kinds_team_id",
            table: "deliverable_kinds",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverables_kind_id",
            table: "deliverables",
            column: "kind_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverables_review_id",
            table: "deliverables",
            column: "review_id");

        migrationBuilder.CreateIndex(
            name: "ix_deliverables_team_id",
            table: "deliverables",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_dependencies_blocked_task_id",
            table: "dependencies",
            column: "blocked_task_id");

        migrationBuilder.CreateIndex(
            name: "ix_description_revisions_activity_id",
            table: "description_revisions",
            column: "activity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_task_id_project_id_goal_id_status_update_i",
            table: "drafts",
            columns: new[] { "author_id", "task_id", "project_id", "goal_id", "status_update_id", "deliverable_id", "form_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_deliverable_id",
            table: "drafts",
            column: "deliverable_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_form_id",
            table: "drafts",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_goal_id",
            table: "drafts",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_project_id",
            table: "drafts",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_status_update_id",
            table: "drafts",
            column: "status_update_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_task_id",
            table: "drafts",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_due_date_pauses_task_id",
            table: "due_date_pauses",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_filled_forms_form_id",
            table: "filled_forms",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_conditions_option_id",
            table: "form_conditions",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_name_parts_form_id",
            table: "form_name_parts",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_name_parts_question_id",
            table: "form_name_parts",
            column: "question_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_field_option_id",
            table: "form_options",
            column: "field_option_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_question_id",
            table: "form_options",
            column: "question_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_section_id",
            table: "form_options",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_tag_id",
            table: "form_options",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_questions_custom_field_id",
            table: "form_questions",
            column: "custom_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_questions_form_id_position",
            table: "form_questions",
            columns: new[] { "form_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_former_project_tags_tag_id",
            table: "former_project_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_deleted_by_id",
            table: "forms",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_deleted_team_id",
            table: "forms",
            column: "deleted_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_intake_team_id",
            table: "forms",
            column: "intake_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_link_key",
            table: "forms",
            column: "link_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_forms_project_id",
            table: "forms",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_saved_by_id",
            table: "forms",
            column: "saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_section_id",
            table: "forms",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_git_hub_reviews_round_id",
            table: "git_hub_reviews",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_actor_id",
            table: "goal_activities",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_from_owner_id",
            table: "goal_activities",
            column: "from_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_goal_id_at",
            table: "goal_activities",
            columns: new[] { "goal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_portfolio_id",
            table: "goal_activities",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_project_id",
            table: "goal_activities",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_subgoal_id",
            table: "goal_activities",
            column: "subgoal_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_activities_to_owner_id",
            table: "goal_activities",
            column: "to_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_goal_id_portfolio_id",
            table: "goal_connections",
            columns: new[] { "goal_id", "portfolio_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_goal_id_project_id",
            table: "goal_connections",
            columns: new[] { "goal_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_goal_id_subgoal_id",
            table: "goal_connections",
            columns: new[] { "goal_id", "subgoal_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_portfolio_id",
            table: "goal_connections",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_project_id",
            table: "goal_connections",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_connections_subgoal_id",
            table: "goal_connections",
            column: "subgoal_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_description_revisions_activity_id",
            table: "goal_description_revisions",
            column: "activity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_members_person_id",
            table: "goal_members",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_status_update_likes_person_id",
            table: "goal_status_update_likes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_status_updates_author_id",
            table: "goal_status_updates",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_goal_status_updates_goal_id_posted_at",
            table: "goal_status_updates",
            columns: new[] { "goal_id", "posted_at" });

        migrationBuilder.CreateIndex(
            name: "ix_goal_values_goal_id_at",
            table: "goal_values",
            columns: new[] { "goal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_goal_values_goal_id_line_day",
            table: "goal_values",
            columns: new[] { "goal_id", "line", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_values_person_id",
            table: "goal_values",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_goals_closing_update_id",
            table: "goals",
            column: "closing_update_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_goals_deleted_by_id",
            table: "goals",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_goals_import_load_id_asana_gid",
            table: "goals",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_goals_owner_id",
            table: "goals",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_goals_team_id",
            table: "goals",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_group_mappings_group_team_id",
            table: "group_mappings",
            columns: new[] { "group", "team_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_group_mappings_team_id",
            table: "group_mappings",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_hand_offs_person_id",
            table: "hand_offs",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_hand_offs_task_id",
            table: "hand_offs",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_hand_offs_team_id",
            table: "hand_offs",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_held_conflicts_task_id",
            table: "held_conflicts",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_held_conflicts_token_task_id",
            table: "held_conflicts",
            columns: new[] { "token", "task_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_import_load_goals_goal_id",
            table: "import_load_goals",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_goals_team_id",
            table: "import_load_goals",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_portfolios_portfolio_id",
            table: "import_load_portfolios",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_portfolios_team_id",
            table: "import_load_portfolios",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_load_projects_project_id",
            table: "import_load_projects",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_loads_started_by_id",
            table: "import_loads",
            column: "started_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_import_report_entries_load_id",
            table: "import_report_entries",
            column: "load_id");

        migrationBuilder.CreateIndex(
            name: "ix_imported_dependencies_load_id_blocking_gid_blocked_gid",
            table: "imported_dependencies",
            columns: new[] { "load_id", "blocking_gid", "blocked_gid" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_item_decision_rounds_decision_round_id",
            table: "inbox_item_decision_rounds",
            column: "decision_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_item_review_rounds_review_round_id",
            table: "inbox_item_review_rounds",
            column: "review_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_access_request_id",
            table: "inbox_items",
            column: "access_request_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_actor_id",
            table: "inbox_items",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_agent_connection_id",
            table: "inbox_items",
            column: "agent_connection_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_asana_project_id",
            table: "inbox_items",
            column: "asana_project_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_cause_id_task_id",
            table: "inbox_items",
            columns: new[] { "cause_id", "task_id" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_comment_id",
            table: "inbox_items",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_form_id",
            table: "inbox_items",
            column: "form_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_goal_id",
            table: "inbox_items",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_in_front_id",
            table: "inbox_items",
            column: "in_front_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_portfolio_id",
            table: "inbox_items",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_project_id",
            table: "inbox_items",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_recipient_id_group_key",
            table: "inbox_items",
            columns: new[] { "recipient_id", "group_key" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_recipient_id_queue_created_at",
            table: "inbox_items",
            columns: new[] { "recipient_id", "queue", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_rule_id",
            table: "inbox_items",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_status_update_comment_id",
            table: "inbox_items",
            column: "status_update_comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_task_id",
            table: "inbox_items",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_team_id",
            table: "inbox_items",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_verdict_id",
            table: "inbox_items",
            column: "verdict_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_wizard_round_id",
            table: "inbox_items",
            column: "wizard_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_invites_invited_by_id",
            table: "invites",
            column: "invited_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_invites_person_id",
            table: "invites",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_invites_token_hash",
            table: "invites",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_jobs_run_at",
            table: "jobs",
            column: "run_at");

        migrationBuilder.CreateIndex(
            name: "ix_mentions_comment_id",
            table: "mentions",
            column: "comment_id");

        migrationBuilder.CreateIndex(
            name: "ix_mentions_kind_target_id",
            table: "mentions",
            columns: new[] { "kind", "target_id" });

        migrationBuilder.CreateIndex(
            name: "ix_my_task_folds_person_id_section_id_kind",
            table: "my_task_folds",
            columns: new[] { "person_id", "section_id", "kind" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_my_task_folds_section_id",
            table: "my_task_folds",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_my_task_places_section_id",
            table: "my_task_places",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_my_task_places_task_id",
            table: "my_task_places",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_my_task_sections_person_id_position",
            table: "my_task_sections",
            columns: new[] { "person_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_channel_receiver_id",
            table: "notice_deliveries",
            columns: new[] { "channel", "receiver_id" });

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_due_at",
            table: "notice_deliveries",
            column: "due_at");

        migrationBuilder.CreateIndex(
            name: "ix_notice_deliveries_inbox_item_id",
            table: "notice_deliveries",
            column: "inbox_item_id");

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_person_id_portfolio_id",
            table: "opened_reports",
            columns: new[] { "person_id", "portfolio_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_person_id_project_id",
            table: "opened_reports",
            columns: new[] { "person_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_person_id_team_id",
            table: "opened_reports",
            columns: new[] { "person_id", "team_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_portfolio_id",
            table: "opened_reports",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_project_id",
            table: "opened_reports",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_opened_reports_team_id",
            table: "opened_reports",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_organisation_setting_changes_changed_at",
            table: "organisation_setting_changes",
            column: "changed_at");

        migrationBuilder.CreateIndex(
            name: "ix_organisation_setting_changes_changed_by_id",
            table: "organisation_setting_changes",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_organisations_dark_logo_id",
            table: "organisations",
            column: "dark_logo_id");

        migrationBuilder.CreateIndex(
            name: "ix_organisations_logo_id",
            table: "organisations",
            column: "logo_id");

        migrationBuilder.CreateIndex(
            name: "ix_outside_sendings_at",
            table: "outside_sendings",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_outside_sendings_connection_at",
            table: "outside_sendings",
            columns: new[] { "connection", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_password_resets_person_id",
            table: "password_resets",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_password_resets_token_hash",
            table: "password_resets",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pending_mentions_item_kind_item_id_kind_target_id",
            table: "pending_mentions",
            columns: new[] { "item_kind", "item_id", "kind", "target_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pending_mentions_writer_id",
            table: "pending_mentions",
            column: "writer_id");

        migrationBuilder.CreateIndex(
            name: "ix_people_email",
            table: "people",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_people_provider_subject",
            table: "people",
            column: "provider_subject",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_field_options_portfolio_field_id_position",
            table: "portfolio_field_options",
            columns: new[] { "portfolio_field_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_field_values_option_id",
            table: "portfolio_field_values",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_field_values_portfolio_field_id",
            table: "portfolio_field_values",
            column: "portfolio_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_fields_portfolio_id_position",
            table: "portfolio_fields",
            columns: new[] { "portfolio_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_nested_portfolio_id",
            table: "portfolio_items",
            column: "nested_portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_portfolio_id_nested_portfolio_id",
            table: "portfolio_items",
            columns: new[] { "portfolio_id", "nested_portfolio_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_portfolio_id_project_id",
            table: "portfolio_items",
            columns: new[] { "portfolio_id", "project_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_items_project_id",
            table: "portfolio_items",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolio_members_person_id",
            table: "portfolio_members",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_portfolios_import_load_id_asana_gid",
            table: "portfolios",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_portfolios_team_id",
            table: "portfolios",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_private_notes_person_id",
            table: "private_notes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_actor_id",
            table: "project_activities",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_from_owner_id",
            table: "project_activities",
            column: "from_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_project_id_at",
            table: "project_activities",
            columns: new[] { "project_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_role_person_id",
            table: "project_activities",
            column: "role_person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_rule_id",
            table: "project_activities",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_activities_to_owner_id",
            table: "project_activities",
            column: "to_owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_description_revisions_activity_id",
            table: "project_description_revisions",
            column: "activity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_project_mappings_decided_by_id",
            table: "project_mappings",
            column: "decided_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_mappings_team_id",
            table: "project_mappings",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_members_person_id",
            table: "project_members",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_pins_project_id",
            table: "project_pins",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_required_reviewers_person_id",
            table: "project_required_reviewers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_roles_person_id",
            table: "project_roles",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_tags_tag_id",
            table: "project_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_field_options_project_template_field_id_po",
            table: "project_template_field_options",
            columns: new[] { "project_template_field_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_fields_project_template_id_position",
            table: "project_template_fields",
            columns: new[] { "project_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_members_person_id",
            table: "project_template_members",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_parts_project_template_id_kind_position",
            table: "project_template_parts",
            columns: new[] { "project_template_id", "kind", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_parts_saved_by_id",
            table: "project_template_parts",
            column: "saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_portfolios_portfolio_id",
            table: "project_template_portfolios",
            column: "portfolio_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_required_reviewers_person_id",
            table: "project_template_required_reviewers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_template_roles_project_template_id_position",
            table: "project_template_roles",
            columns: new[] { "project_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_sections_project_template_id_position",
            table: "project_template_sections",
            columns: new[] { "project_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_project_template_tags_tag_id",
            table: "project_template_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_changed_by_id",
            table: "project_templates",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_created_by_id",
            table: "project_templates",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_deleted_by_id",
            table: "project_templates",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_team_id",
            table: "project_templates",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_completed_by_id",
            table: "projects",
            column: "completed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_deleted_by_id",
            table: "projects",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_import_load_id_asana_gid",
            table: "projects",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_projects_owner_id",
            table: "projects",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_team_id",
            table: "projects",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_provider_token_trades_traded_at",
            table: "provider_token_trades",
            column: "traded_at");

        migrationBuilder.CreateIndex(
            name: "ix_provider_token_trades_traded_token_hash",
            table: "provider_token_trades",
            column: "traded_token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pull_requests_deliverable_id",
            table: "pull_requests",
            column: "deliverable_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_pull_requests_owner_repository_number",
            table: "pull_requests",
            columns: new[] { "owner", "repository", "number" });

        migrationBuilder.CreateIndex(
            name: "ix_push_devices_address",
            table: "push_devices",
            column: "address",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_devices_browser_key",
            table: "push_devices",
            column: "browser_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_devices_person_id",
            table: "push_devices",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_gid",
            table: "raw_items",
            column: "gid");

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_pending_key",
            table: "raw_items",
            column: "pending_key");

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_project_id_path",
            table: "raw_items",
            columns: new[] { "project_id", "path" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_round_is_fetched_kind",
            table: "raw_items",
            columns: new[] { "round", "is_fetched", "kind" });

        migrationBuilder.CreateIndex(
            name: "ix_raw_items_storage_key",
            table: "raw_items",
            column: "storage_key");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_changes_actor_id",
            table: "recorded_decision_changes",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_changes_decision_id",
            table: "recorded_decision_changes",
            column: "decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_deciders_person_id",
            table: "recorded_decision_deciders",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decision_tasks_task_id",
            table: "recorded_decision_tasks",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decisions_project_id_listed_at",
            table: "recorded_decisions",
            columns: new[] { "project_id", "listed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_recorded_decisions_withdrawn_by_id",
            table: "recorded_decisions",
            column: "withdrawn_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_related_tasks_id",
            table: "related_tasks",
            column: "id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_related_tasks_related_id",
            table: "related_tasks",
            column: "related_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_reviewers_person_id",
            table: "review_reviewers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_reviewers_team_id",
            table: "review_reviewers",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_rounds_author_id",
            table: "review_rounds",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_rounds_deliverable_id_number",
            table: "review_rounds",
            columns: new[] { "deliverable_id", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_review_types_deliverable_kind_id",
            table: "review_types",
            column: "deliverable_kind_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_types_team_id",
            table: "review_types",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_verdicts_reviewer_id",
            table: "review_verdicts",
            column: "reviewer_id");

        migrationBuilder.CreateIndex(
            name: "ix_review_verdicts_round_id",
            table: "review_verdicts",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_decision_round_id",
            table: "round_asks",
            column: "decision_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_first_ask_id",
            table: "round_asks",
            column: "first_ask_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_person_id_asked_at",
            table: "round_asks",
            columns: new[] { "person_id", "asked_at" });

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_review_round_id",
            table: "round_asks",
            column: "review_round_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_task_id",
            table: "round_asks",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_round_asks_team_id",
            table: "round_asks",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_rule_id_position",
            table: "rule_actions",
            columns: new[] { "rule_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_rule_date_causes_rule_id",
            table: "rule_date_causes",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_date_runs_task_id",
            table: "rule_date_runs",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_field_namings_name",
            table: "rule_field_namings",
            column: "name");

        migrationBuilder.CreateIndex(
            name: "ix_rule_gone_names_project_id",
            table: "rule_gone_names",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_gone_projects_team_id",
            table: "rule_gone_projects",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_intake_causes_rule_id",
            table: "rule_intake_causes",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_intake_causes_team_id",
            table: "rule_intake_causes",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_namings_thing_thing_id",
            table: "rule_namings",
            columns: new[] { "thing", "thing_id" });

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_at",
            table: "rule_runs",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_cause_id",
            table: "rule_runs",
            column: "cause_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_rule_id_at",
            table: "rule_runs",
            columns: new[] { "rule_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_set_off_by_id",
            table: "rule_runs",
            column: "set_off_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_set_off_by_rule_id",
            table: "rule_runs",
            column: "set_off_by_rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_task_id",
            table: "rule_runs",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_seats_person_id",
            table: "rule_seats",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_person_id_position",
            table: "rules",
            columns: new[] { "person_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_rules_project_id_position",
            table: "rules",
            columns: new[] { "project_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_rules_saved_by_id",
            table: "rules",
            column: "saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_team_id_position",
            table: "rules",
            columns: new[] { "team_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_saved_searches_owner_id_position",
            table: "saved_searches",
            columns: new[] { "owner_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_owner_id",
            table: "saved_views",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_page_project_id_project_template_id_team_id_own",
            table: "saved_views",
            columns: new[] { "page", "project_id", "project_template_id", "team_id", "owner_id" },
            unique: true,
            filter: "is_default")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_project_id",
            table: "saved_views",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_project_template_id",
            table: "saved_views",
            column: "project_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_team_id",
            table: "saved_views",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_section_folds_section_id",
            table: "section_folds",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_sections_project_id_position",
            table: "sections",
            columns: new[] { "project_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_slack_links_person_id",
            table: "slack_links",
            column: "person_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_slack_links_slack_user_id",
            table: "slack_links",
            column: "slack_user_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_status_changes_task_id",
            table: "status_changes",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_changes_token",
            table: "status_changes",
            column: "token",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_status_update_comments_author_id",
            table: "status_update_comments",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_update_comments_deleted_by_id",
            table: "status_update_comments",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_update_comments_status_update_id_created_at",
            table: "status_update_comments",
            columns: new[] { "status_update_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_status_update_likes_person_id",
            table: "status_update_likes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_updates_author_id",
            table: "status_updates",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_status_updates_project_id_posted_at",
            table: "status_updates",
            columns: new[] { "project_id", "posted_at" });

        migrationBuilder.CreateIndex(
            name: "ix_stopped_followers_person_id",
            table: "stopped_followers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_subtask_sections_task_id_position",
            table: "subtask_sections",
            columns: new[] { "task_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_superseded_decisions_decision_id",
            table: "superseded_decisions",
            column: "decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_superseded_decisions_earlier_decision_id",
            table: "superseded_decisions",
            column: "earlier_decision_id");

        migrationBuilder.CreateIndex(
            name: "ix_superseded_decisions_request_id",
            table: "superseded_decisions",
            column: "request_id");

        migrationBuilder.CreateIndex(
            name: "ix_tags_import_load_id_asana_gid",
            table: "tags",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_taken_saves_taken_at",
            table: "taken_saves",
            column: "taken_at");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_actor_id",
            table: "task_activities",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_rule_id",
            table: "task_activities",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_set_off_by_id",
            table: "task_activities",
            column: "set_off_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_activities_task_id_at",
            table: "task_activities",
            columns: new[] { "task_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_task_ancestors_ancestor_id",
            table: "task_ancestors",
            column: "ancestor_id");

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
            name: "ix_task_likes_person_id",
            table: "task_likes",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_tags_tag_id",
            table: "task_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_assignee_id",
            table: "task_template_tasks",
            column: "assignee_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_assignee_role_id",
            table: "task_template_tasks",
            column: "assignee_role_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_assignee_team_id",
            table: "task_template_tasks",
            column: "assignee_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_deleted_team_id",
            table: "task_template_tasks",
            column: "deleted_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_task_template_id_position",
            table: "task_template_tasks",
            columns: new[] { "task_template_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_changed_by_id",
            table: "task_templates",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_created_by_id",
            table: "task_templates",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_deleted_by_id",
            table: "task_templates",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_project_id",
            table: "task_templates",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_project_template_id",
            table: "task_templates",
            column: "project_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_wizard_rounds_task_id",
            table: "task_wizard_rounds",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_assignee_id",
            table: "tasks",
            column: "assignee_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_assignee_team_id_assignee_id",
            table: "tasks",
            columns: new[] { "assignee_team_id", "assignee_id" });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_deleted_by_id",
            table: "tasks",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_import_load_id_asana_gid",
            table: "tasks",
            columns: new[] { "import_load_id", "asana_gid" });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_parent_id_position",
            table: "tasks",
            columns: new[] { "parent_id", "position" });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_project_id",
            table: "tasks",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_requester_id",
            table: "tasks",
            column: "requester_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_section_id",
            table: "tasks",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_suggested_assignee_id",
            table: "tasks",
            column: "suggested_assignee_id");

        migrationBuilder.CreateIndex(
            name: "ix_team_departures_person_id_team_id",
            table: "team_departures",
            columns: new[] { "person_id", "team_id" });

        migrationBuilder.CreateIndex(
            name: "ix_team_departures_team_id",
            table: "team_departures",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_team_memberships_person_id",
            table: "team_memberships",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_team_policy_changes_changed_by_id",
            table: "team_policy_changes",
            column: "changed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_team_policy_changes_team_id_changed_at",
            table: "team_policy_changes",
            columns: new[] { "team_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_teams_parent_id",
            table: "teams",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_dependencies_blocked_task_id",
            table: "template_dependencies",
            column: "blocked_task_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_fields_custom_field_id",
            table: "template_task_fields",
            column: "custom_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_fields_option_id",
            table: "template_task_fields",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_followers_person_id",
            table: "template_task_followers",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_own_fields_field_id",
            table: "template_task_own_fields",
            column: "field_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_own_fields_option_id",
            table: "template_task_own_fields",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_projects_project_id",
            table: "template_task_projects",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_template_task_tags_tag_id",
            table: "template_task_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_used_sums_expires_at",
            table: "used_sums",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_weekly_capacity_defaults_kind_field_name",
            table: "weekly_capacity_defaults",
            columns: new[] { "kind", "field_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_weekly_capacity_overrides_person_id_kind_field_name",
            table: "weekly_capacity_overrides",
            columns: new[] { "person_id", "kind", "field_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answer_sets_person_id",
            table: "wizard_answer_sets",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answer_sets_round_id_person_id",
            table: "wizard_answer_sets",
            columns: new[] { "round_id", "person_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answer_sets_task_id",
            table: "wizard_answer_sets",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_answers_files_round_id",
            table: "wizard_answers_files",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_asks_asked_by_id",
            table: "wizard_asks",
            column: "asked_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_asks_person_id",
            table: "wizard_asks",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_wizard_asks_task_id",
            table: "wizard_asks",
            column: "task_id");

        migrationBuilder.CreateIndex(
            name: "ix_work_reviews_task_id",
            table: "work_reviews",
            column: "task_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wrong_password_counts_last_tried_at",
            table: "wrong_password_counts",
            column: "last_tried_at");

        migrationBuilder.AddForeignKey(
            name: "fk_access_requests_goals_goal_id",
            table: "access_requests",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_appreciation_news_tasks_task_id",
            table: "appreciation_news",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_appreciations_tasks_task_id",
            table: "appreciations",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_assignment_changes_tasks_task_id",
            table: "assignment_changes",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_comments_comment_id",
            table: "attachments",
            column: "comment_id",
            principalTable: "comments",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_decision_rounds_decision_round_id",
            table: "attachments",
            column: "decision_round_id",
            principalTable: "decision_rounds",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_drafts_draft_id",
            table: "attachments",
            column: "draft_id",
            principalTable: "drafts",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_goals_goal_id",
            table: "attachments",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_review_rounds_review_round_id",
            table: "attachments",
            column: "review_round_id",
            principalTable: "review_rounds",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_tasks_task_id",
            table: "attachments",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_comment_likes_comments_comment_id",
            table: "comment_likes",
            column: "comment_id",
            principalTable: "comments",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_comments_tasks_task_id",
            table: "comments",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_date_changes_tasks_task_id",
            table: "date_changes",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_decision_options_decision_rounds_round_id",
            table: "decision_options",
            column: "round_id",
            principalTable: "decision_rounds",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_decision_requests_tasks_task_id",
            table: "decision_requests",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_deliverables_work_reviews_review_id",
            table: "deliverables",
            column: "review_id",
            principalTable: "work_reviews",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_dependencies_tasks_blocked_task_id",
            table: "dependencies",
            column: "blocked_task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_dependencies_tasks_blocking_task_id",
            table: "dependencies",
            column: "blocking_task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_description_revisions_task_activities_activity_id",
            table: "description_revisions",
            column: "activity_id",
            principalTable: "task_activities",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_goals_goal_id",
            table: "drafts",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_tasks_task_id",
            table: "drafts",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_due_date_pauses_tasks_task_id",
            table: "due_date_pauses",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_filled_forms_tasks_task_id",
            table: "filled_forms",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_activities_goals_goal_id",
            table: "goal_activities",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_activities_goals_subgoal_id",
            table: "goal_activities",
            column: "subgoal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_connections_goals_goal_id",
            table: "goal_connections",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_connections_goals_subgoal_id",
            table: "goal_connections",
            column: "subgoal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_members_goals_goal_id",
            table: "goal_members",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_status_update_likes_goal_status_updates_status_update_",
            table: "goal_status_update_likes",
            column: "status_update_id",
            principalTable: "goal_status_updates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_goal_status_updates_goals_goal_id",
            table: "goal_status_updates",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_hand_offs_tasks_task_id",
            table: "hand_offs",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_held_conflicts_tasks_task_id",
            table: "held_conflicts",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_item_decision_rounds_inbox_items_inbox_item_id",
            table: "inbox_item_decision_rounds",
            column: "inbox_item_id",
            principalTable: "inbox_items",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_item_review_rounds_inbox_items_inbox_item_id",
            table: "inbox_item_review_rounds",
            column: "inbox_item_id",
            principalTable: "inbox_items",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_task_wizard_rounds_wizard_round_id",
            table: "inbox_items",
            column: "wizard_round_id",
            principalTable: "task_wizard_rounds",
            principalColumn: "attachment_id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_tasks_task_id",
            table: "inbox_items",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_my_task_places_tasks_task_id",
            table: "my_task_places",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_recorded_decision_tasks_tasks_task_id",
            table: "recorded_decision_tasks",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_related_tasks_tasks_related_id",
            table: "related_tasks",
            column: "related_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_related_tasks_tasks_task_id",
            table: "related_tasks",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_round_asks_tasks_task_id",
            table: "round_asks",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_date_causes_tasks_task_id",
            table: "rule_date_causes",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_date_runs_tasks_task_id",
            table: "rule_date_runs",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_intake_causes_tasks_task_id",
            table: "rule_intake_causes",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_rule_runs_run_id",
            table: "rule_run_actions",
            column: "run_id",
            principalTable: "rule_runs",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_runs_tasks_task_id",
            table: "rule_runs",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_status_changes_tasks_task_id",
            table: "status_changes",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_stopped_followers_tasks_task_id",
            table: "stopped_followers",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_subtask_sections_tasks_task_id",
            table: "subtask_sections",
            column: "task_id",
            principalTable: "tasks",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        AddWhatTheModelCannotHold(migrationBuilder);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP FUNCTION hasana_working_days(timestamptz, timestamptz)");
        migrationBuilder.Sql("DROP FUNCTION hasana_prefix_query(text)");
        migrationBuilder.Sql("DROP FUNCTION hasana_unaccent(text) CASCADE");
        migrationBuilder.Sql("DROP TEXT SEARCH CONFIGURATION hasana_english");
        migrationBuilder.Sql("DROP TEXT SEARCH DICTIONARY hasana_english_stem");

        migrationBuilder.DropForeignKey(
            name: "fk_goal_status_updates_goals_goal_id",
            table: "goal_status_updates");

        migrationBuilder.DropForeignKey(
            name: "fk_import_loads_people_started_by_id",
            table: "import_loads");

        migrationBuilder.DropForeignKey(
            name: "fk_projects_people_completed_by_id",
            table: "projects");

        migrationBuilder.DropForeignKey(
            name: "fk_projects_people_deleted_by_id",
            table: "projects");

        migrationBuilder.DropForeignKey(
            name: "fk_projects_people_owner_id",
            table: "projects");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_assignee_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_deleted_by_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_requester_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_suggested_assignee_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_projects_project_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_subtask_sections_tasks_task_id",
            table: "subtask_sections");

        migrationBuilder.DropTable(
            name: "admin_sign_in_links");

        migrationBuilder.DropTable(
            name: "agent_authorization_codes");

        migrationBuilder.DropTable(
            name: "appreciation_news");

        migrationBuilder.DropTable(
            name: "appreciations");

        migrationBuilder.DropTable(
            name: "asana_goal_connections");

        migrationBuilder.DropTable(
            name: "asana_imports");

        migrationBuilder.DropTable(
            name: "asana_portfolio_items");

        migrationBuilder.DropTable(
            name: "asana_users");

        migrationBuilder.DropTable(
            name: "assignment_changes");

        migrationBuilder.DropTable(
            name: "comment_likes");

        migrationBuilder.DropTable(
            name: "data_protection_keys");

        migrationBuilder.DropTable(
            name: "date_changes");

        migrationBuilder.DropTable(
            name: "decision_options");

        migrationBuilder.DropTable(
            name: "dependencies");

        migrationBuilder.DropTable(
            name: "description_revisions");

        migrationBuilder.DropTable(
            name: "due_date_pauses");

        migrationBuilder.DropTable(
            name: "filled_forms");

        migrationBuilder.DropTable(
            name: "form_conditions");

        migrationBuilder.DropTable(
            name: "form_name_parts");

        migrationBuilder.DropTable(
            name: "former_project_tags");

        migrationBuilder.DropTable(
            name: "git_hub_connections");

        migrationBuilder.DropTable(
            name: "git_hub_reviews");

        migrationBuilder.DropTable(
            name: "goal_connections");

        migrationBuilder.DropTable(
            name: "goal_description_revisions");

        migrationBuilder.DropTable(
            name: "goal_members");

        migrationBuilder.DropTable(
            name: "goal_status_update_likes");

        migrationBuilder.DropTable(
            name: "goal_values");

        migrationBuilder.DropTable(
            name: "group_mappings");

        migrationBuilder.DropTable(
            name: "hand_offs");

        migrationBuilder.DropTable(
            name: "held_conflicts");

        migrationBuilder.DropTable(
            name: "import_load_goals");

        migrationBuilder.DropTable(
            name: "import_load_portfolios");

        migrationBuilder.DropTable(
            name: "import_load_projects");

        migrationBuilder.DropTable(
            name: "import_report_entries");

        migrationBuilder.DropTable(
            name: "imported_dependencies");

        migrationBuilder.DropTable(
            name: "inbox_item_decision_rounds");

        migrationBuilder.DropTable(
            name: "inbox_item_review_rounds");

        migrationBuilder.DropTable(
            name: "invites");

        migrationBuilder.DropTable(
            name: "jobs");

        migrationBuilder.DropTable(
            name: "mentions");

        migrationBuilder.DropTable(
            name: "my_task_folds");

        migrationBuilder.DropTable(
            name: "my_task_places");

        migrationBuilder.DropTable(
            name: "notice_choices");

        migrationBuilder.DropTable(
            name: "notice_deliveries");

        migrationBuilder.DropTable(
            name: "opened_reports");

        migrationBuilder.DropTable(
            name: "organisation_setting_changes");

        migrationBuilder.DropTable(
            name: "organisations");

        migrationBuilder.DropTable(
            name: "outside_days");

        migrationBuilder.DropTable(
            name: "outside_sendings");

        migrationBuilder.DropTable(
            name: "password_resets");

        migrationBuilder.DropTable(
            name: "pending_mentions");

        migrationBuilder.DropTable(
            name: "placed_widgets");

        migrationBuilder.DropTable(
            name: "portfolio_field_values");

        migrationBuilder.DropTable(
            name: "portfolio_members");

        migrationBuilder.DropTable(
            name: "project_description_revisions");

        migrationBuilder.DropTable(
            name: "project_mappings");

        migrationBuilder.DropTable(
            name: "project_members");

        migrationBuilder.DropTable(
            name: "project_pins");

        migrationBuilder.DropTable(
            name: "project_required_reviewers");

        migrationBuilder.DropTable(
            name: "project_roles");

        migrationBuilder.DropTable(
            name: "project_tags");

        migrationBuilder.DropTable(
            name: "project_template_members");

        migrationBuilder.DropTable(
            name: "project_template_parts");

        migrationBuilder.DropTable(
            name: "project_template_portfolios");

        migrationBuilder.DropTable(
            name: "project_template_required_reviewers");

        migrationBuilder.DropTable(
            name: "project_template_sections");

        migrationBuilder.DropTable(
            name: "project_template_tags");

        migrationBuilder.DropTable(
            name: "provider_token_trades");

        migrationBuilder.DropTable(
            name: "pull_requests");

        migrationBuilder.DropTable(
            name: "push_devices");

        migrationBuilder.DropTable(
            name: "push_key_pairs");

        migrationBuilder.DropTable(
            name: "raw_items");

        migrationBuilder.DropTable(
            name: "recorded_decision_changes");

        migrationBuilder.DropTable(
            name: "recorded_decision_deciders");

        migrationBuilder.DropTable(
            name: "recorded_decision_tasks");

        migrationBuilder.DropTable(
            name: "related_tasks");

        migrationBuilder.DropTable(
            name: "review_reviewers");

        migrationBuilder.DropTable(
            name: "review_types");

        migrationBuilder.DropTable(
            name: "round_asks");

        migrationBuilder.DropTable(
            name: "rule_actions");

        migrationBuilder.DropTable(
            name: "rule_date_causes");

        migrationBuilder.DropTable(
            name: "rule_date_runs");

        migrationBuilder.DropTable(
            name: "rule_field_namings");

        migrationBuilder.DropTable(
            name: "rule_gone_names");

        migrationBuilder.DropTable(
            name: "rule_gone_projects");

        migrationBuilder.DropTable(
            name: "rule_intake_causes");

        migrationBuilder.DropTable(
            name: "rule_namings");

        migrationBuilder.DropTable(
            name: "rule_progress");

        migrationBuilder.DropTable(
            name: "rule_run_actions");

        migrationBuilder.DropTable(
            name: "rule_seats");

        migrationBuilder.DropTable(
            name: "saved_searches");

        migrationBuilder.DropTable(
            name: "saved_views");

        migrationBuilder.DropTable(
            name: "section_folds");

        migrationBuilder.DropTable(
            name: "seen_groups");

        migrationBuilder.DropTable(
            name: "sign_in_providers");

        migrationBuilder.DropTable(
            name: "slack_connections");

        migrationBuilder.DropTable(
            name: "slack_links");

        migrationBuilder.DropTable(
            name: "status_changes");

        migrationBuilder.DropTable(
            name: "status_update_likes");

        migrationBuilder.DropTable(
            name: "stopped_followers");

        migrationBuilder.DropTable(
            name: "superseded_decisions");

        migrationBuilder.DropTable(
            name: "taken_saves");

        migrationBuilder.DropTable(
            name: "task_ancestors");

        migrationBuilder.DropTable(
            name: "task_field_values");

        migrationBuilder.DropTable(
            name: "task_followers");

        migrationBuilder.DropTable(
            name: "task_homes");

        migrationBuilder.DropTable(
            name: "task_likes");

        migrationBuilder.DropTable(
            name: "task_tags");

        migrationBuilder.DropTable(
            name: "team_departures");

        migrationBuilder.DropTable(
            name: "team_memberships");

        migrationBuilder.DropTable(
            name: "team_policy_changes");

        migrationBuilder.DropTable(
            name: "template_dependencies");

        migrationBuilder.DropTable(
            name: "template_task_fields");

        migrationBuilder.DropTable(
            name: "template_task_followers");

        migrationBuilder.DropTable(
            name: "template_task_own_fields");

        migrationBuilder.DropTable(
            name: "template_task_projects");

        migrationBuilder.DropTable(
            name: "template_task_tags");

        migrationBuilder.DropTable(
            name: "turnstile_keys");

        migrationBuilder.DropTable(
            name: "used_sums");

        migrationBuilder.DropTable(
            name: "weekly_capacity_defaults");

        migrationBuilder.DropTable(
            name: "weekly_capacity_overrides");

        migrationBuilder.DropTable(
            name: "wizard_answers");

        migrationBuilder.DropTable(
            name: "wizard_answers_files");

        migrationBuilder.DropTable(
            name: "wizard_asks");

        migrationBuilder.DropTable(
            name: "wrong_password_counts");

        migrationBuilder.DropTable(
            name: "task_activities");

        migrationBuilder.DropTable(
            name: "form_options");

        migrationBuilder.DropTable(
            name: "goal_activities");

        migrationBuilder.DropTable(
            name: "asana_goals");

        migrationBuilder.DropTable(
            name: "asana_portfolios");

        migrationBuilder.DropTable(
            name: "my_task_sections");

        migrationBuilder.DropTable(
            name: "inbox_items");

        migrationBuilder.DropTable(
            name: "brand_logos");

        migrationBuilder.DropTable(
            name: "home_pages");

        migrationBuilder.DropTable(
            name: "portfolio_field_options");

        migrationBuilder.DropTable(
            name: "portfolio_items");

        migrationBuilder.DropTable(
            name: "project_activities");

        migrationBuilder.DropTable(
            name: "rule_runs");

        migrationBuilder.DropTable(
            name: "project_template_field_options");

        migrationBuilder.DropTable(
            name: "wizard_answer_sets");

        migrationBuilder.DropTable(
            name: "custom_field_options");

        migrationBuilder.DropTable(
            name: "form_questions");

        migrationBuilder.DropTable(
            name: "tags");

        migrationBuilder.DropTable(
            name: "asana_goal_teams");

        migrationBuilder.DropTable(
            name: "access_requests");

        migrationBuilder.DropTable(
            name: "agent_connections");

        migrationBuilder.DropTable(
            name: "asana_projects");

        migrationBuilder.DropTable(
            name: "review_verdicts");

        migrationBuilder.DropTable(
            name: "status_update_comments");

        migrationBuilder.DropTable(
            name: "task_wizard_rounds");

        migrationBuilder.DropTable(
            name: "portfolio_fields");

        migrationBuilder.DropTable(
            name: "project_template_fields");

        migrationBuilder.DropTable(
            name: "custom_fields");

        migrationBuilder.DropTable(
            name: "agent_clients");

        migrationBuilder.DropTable(
            name: "attachments");

        migrationBuilder.DropTable(
            name: "portfolios");

        migrationBuilder.DropTable(
            name: "comments");

        migrationBuilder.DropTable(
            name: "decision_rounds");

        migrationBuilder.DropTable(
            name: "drafts");

        migrationBuilder.DropTable(
            name: "private_notes");

        migrationBuilder.DropTable(
            name: "recorded_decisions");

        migrationBuilder.DropTable(
            name: "review_rounds");

        migrationBuilder.DropTable(
            name: "task_template_tasks");

        migrationBuilder.DropTable(
            name: "rules");

        migrationBuilder.DropTable(
            name: "decision_requests");

        migrationBuilder.DropTable(
            name: "forms");

        migrationBuilder.DropTable(
            name: "status_updates");

        migrationBuilder.DropTable(
            name: "deliverables");

        migrationBuilder.DropTable(
            name: "project_template_roles");

        migrationBuilder.DropTable(
            name: "task_templates");

        migrationBuilder.DropTable(
            name: "gone_teams");

        migrationBuilder.DropTable(
            name: "sections");

        migrationBuilder.DropTable(
            name: "deliverable_kinds");

        migrationBuilder.DropTable(
            name: "work_reviews");

        migrationBuilder.DropTable(
            name: "project_templates");

        migrationBuilder.DropTable(
            name: "goals");

        migrationBuilder.DropTable(
            name: "goal_status_updates");

        migrationBuilder.DropTable(
            name: "people");

        migrationBuilder.DropTable(
            name: "projects");

        migrationBuilder.DropTable(
            name: "tasks");

        migrationBuilder.DropTable(
            name: "import_loads");

        migrationBuilder.DropTable(
            name: "subtask_sections");

        migrationBuilder.DropTable(
            name: "teams");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");
    }

    /// <summary>Adds the functions, text search configuration and indexes on expressions, which EF Core's model has no words for.</summary>
    private static void AddWhatTheModelCannotHold(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE UNIQUE INDEX ix_custom_fields_project_id_lower_name ON custom_fields (project_id, lower(name))");
        migrationBuilder.Sql("CREATE UNIQUE INDEX ix_tags_lower_name ON tags (lower(name))");
        migrationBuilder.Sql("""
            CREATE FUNCTION hasana_unaccent(text) RETURNS text
            AS $$ SELECT unaccent('unaccent', $1) $$
            LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
            """);
        migrationBuilder.Sql("CREATE TEXT SEARCH DICTIONARY hasana_english_stem (TEMPLATE = snowball, Language = english)");
        migrationBuilder.Sql("CREATE TEXT SEARCH CONFIGURATION hasana_english (COPY = pg_catalog.english)");
        migrationBuilder.Sql("ALTER TEXT SEARCH CONFIGURATION hasana_english ALTER MAPPING REPLACE english_stem WITH hasana_english_stem");
        migrationBuilder.Sql("""
            CREATE FUNCTION hasana_prefix_query(text) RETURNS tsquery
            AS $$
                SELECT to_tsquery('hasana_english'::regconfig, string_agg('''' || replace(replace(hasana_unaccent(word), '\', '\\'), '''', '''''') || ''':*', ' | '))
                FROM unnest(string_to_array($1, ' ')) AS word
            $$
            LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
            """);
        migrationBuilder.Sql("""
            CREATE FUNCTION hasana_working_days(timestamptz, timestamptz) RETURNS integer
            AS $$
                SELECT count(*)::integer
                FROM organisations AS workspace
                CROSS JOIN LATERAL generate_series(
                    ($1 AT TIME ZONE workspace.time_zone)::date + interval '1 day',
                    ($2 AT TIME ZONE workspace.time_zone)::date::timestamp,
                    interval '1 day') AS day
                WHERE extract(dow FROM day)::integer = ANY (workspace.work_week)
            $$
            LANGUAGE sql STABLE PARALLEL SAFE STRICT
            """);
        foreach (string table in SEARCHED_TABLES)
        {
            migrationBuilder.Sql($"CREATE INDEX ix_{table}_search_text_words ON {table} USING gin (to_tsvector('hasana_english'::regconfig, hasana_unaccent(search_text)))");
            migrationBuilder.Sql($"CREATE INDEX ix_{table}_search_text_parts ON {table} USING gin (hasana_unaccent(search_text) gin_trgm_ops)");
        }
    }
}
