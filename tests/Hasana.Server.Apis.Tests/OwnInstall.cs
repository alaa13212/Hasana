using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using Hasana.Infrastructure.Filtering;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Gives each test an install of its own in the database that all share: its settings, which an install has one row of, its locks, and the names it has once, such as the project of an
///     Asana id. A column of these tables names the test that made the row.
/// </summary>
/// <param name="test">The test whose rows are added; the calling test when it is null.</param>
internal sealed partial class OwnInstall(CallingTest? test) : DbCommandInterceptor, IDbTransactionInterceptor
{
    private const string ORGANISATIONS = "organisations";
    private const string PEOPLE = "people";

    /// <summary>The parameter that names the test in a condition.</summary>
    private const string TEST = "own_test";

    /// <summary>The parameter that shifts advisory lock keys into this test's range.</summary>
    private const string LOCK_PREFIX = "own_lock";

    /// <summary>The tables of which every test finds only its own rows.</summary>
    private static readonly HashSet<string> SETTINGS = ["daily_checks", "git_hub_connections", "group_mappings", ORGANISATIONS, PEOPLE, "seen_groups", "sign_in_providers", "slack_connections", "slack_ties", "tags", "turnstile_keys", "used_sums", "weekly_capacity_defaults", "wrong_password_counts"];

    /// <summary>The tables of which each test may use the names another uses.</summary>
    private static readonly string[] NAMED = [.. SETTINGS, "asana_goal_teams", "asana_goals", "asana_portfolios", "asana_projects", "asana_users", "raw_items", "slack_links"];

    private static readonly ConcurrentDictionary<int, string> CONNECTION_KEYS = new();

    /// <summary>The transaction of each connection that names its test already, until it ends or a statement in it fails, which may undo the naming.</summary>
    private static readonly ConcurrentDictionary<int, (Guid Transaction, string Key)> TRANSACTION_KEYS = new();

    /// <summary>Adds the test that made a row to it and to what is unique in its table, but for generated ids.</summary>
    public static string Schema { get; } =
        $"""
         DO $$
         DECLARE
             named record;
         BEGIN
             FOR named IN SELECT unnest(ARRAY['{string.Join("', '", NAMED)}']) AS name LOOP
                 EXECUTE format('ALTER TABLE %I ADD COLUMN test text NOT NULL DEFAULT coalesce(current_setting(''hasana.test'', true), '''')', named.name);
                 EXECUTE format('CREATE INDEX ON %I (test)', named.name);
             END LOOP;
             FOR named IN SELECT indrelid::regclass AS table_name, indexrelid::regclass AS name, indisprimary AS is_key, pg_get_indexdef(indexrelid) AS definition FROM pg_index
                          WHERE indrelid::regclass::text IN ('{string.Join("', '", NAMED)}') AND indisunique
                            AND NOT EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid = indrelid AND attnum = ANY(indkey) AND attidentity <> '') LOOP
                 EXECUTE format(CASE WHEN named.is_key THEN 'ALTER TABLE %s DROP CONSTRAINT %s' ELSE 'DROP INDEX %2$s' END, named.table_name, named.name);
                 EXECUTE regexp_replace(named.definition, '\)( NULLS NOT DISTINCT)?$', ', test)\1');
             END LOOP;
             EXECUTE replace(pg_get_functiondef('{CalendarFunctions.WORKING_DAYS_NAME}'::regproc), 'FROM {ORGANISATIONS} AS', 'FROM (SELECT * FROM {ORGANISATIONS} WHERE test = (SELECT max(test) FROM {ORGANISATIONS} WHERE test IN ('''', current_setting(''hasana.test'', true)))) AS');
         END $$;
         """;

    /// <summary>Whether <paramref name="statement" /> may name a table of which every test finds only its own rows.</summary>
    public static bool IsNamedIn(string statement) => SETTINGS.Any(table => statement.Contains(table, StringComparison.Ordinal));

    /// <summary>Whether every test finds only its own rows of <paramref name="table" />.</summary>
    public static bool Holds(string table) => SETTINGS.Contains(table);

    /// <summary>That the row <paramref name="read" /> names is of the test whose rows are <paramref name="rows" />, which has the organisation of all until it changes it.</summary>
    public static string Condition(OwnRows rows, (string Table, string Alias) read) => read.Table switch
    {
        ORGANISATIONS when rows.IsSetUp => $"{read.Alias}.test = (SELECT max(test) FROM {ORGANISATIONS} WHERE test IN ('', @{TEST}))",
        PEOPLE when rows.HasSharedAdmin => $"{read.Alias}.test IN ('', @{TEST})",
        _ => $"{read.Alias}.test = @{TEST}",
    };

    /// <summary>The statements that make views in <paramref name="schema" /> of the tables of which every test finds only its own rows, showing those of the test whose rows are <paramref name="rows" />.</summary>
    public static string ViewsIn(string schema, OwnRows rows) => string.Join(' ', SETTINGS.Select(table =>
        $"CREATE OR REPLACE VIEW {schema}.{table} AS SELECT * FROM public.{table} WHERE {Condition(rows, (table, table)).Replace($"@{TEST}", $"'{rows.Key}'", StringComparison.Ordinal)};"));

    /// <summary>The parameter of <see cref="Condition" />.</summary>
    public static NpgsqlParameter Parameter(OwnRows rows) => new NpgsqlParameter<string>(TEST, rows.Key);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await PrepareAsync(command, eventData, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await PrepareAsync(command, eventData, cancellationToken);
        return result;
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) => ForgetTransactionOn(command.Connection);

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ForgetTransactionOn(command.Connection);
        return Task.CompletedTask;
    }

    public void RolledBackToSavepoint(DbTransaction transaction, TransactionEventData eventData) => ForgetTransactionOn(transaction.Connection);

    public Task RolledBackToSavepointAsync(DbTransaction transaction, TransactionEventData eventData, CancellationToken cancellationToken = default)
    {
        ForgetTransactionOn(transaction.Connection);
        return Task.CompletedTask;
    }

    private async Task PrepareAsync(DbCommand command, CommandEventData eventData, CancellationToken cancellationToken)
    {
        string text = command.CommandText;
        OwnRows? rows = (test ?? CallingTest.Current)?.Rows;
        if (rows is not null && text.Contains("pg_advisory_xact_lock", StringComparison.Ordinal))
        {
            string replaced = InstallLock().Replace(text, $"$1(@{LOCK_PREFIX} + $2)");
            if (!ReferenceEquals(replaced, text))
            {
                text = replaced;
                command.CommandText = text;
                command.Parameters.Add(new NpgsqlParameter<long>(LOCK_PREFIX, rows.KeyNumber << 40));
            }
        }

        bool isAdding = text.Contains("INSERT INTO ", StringComparison.Ordinal)
                        && NAMED.Any(table => text.Contains($"INSERT INTO {table} ", StringComparison.Ordinal));
        if (isAdding || text.Contains(CalendarFunctions.WORKING_DAYS_NAME, StringComparison.Ordinal))
        {
            if (isAdding && text.Contains("ON CONFLICT (", StringComparison.Ordinal))
                command.CommandText = NamedConflict().Replace(text, "ON CONFLICT ($1, test)");

            string key = rows?.Key ?? string.Empty;
            Guid transaction = eventData.Context?.Database.CurrentTransaction?.TransactionId ?? Guid.NewGuid();
            int processId = ((NpgsqlConnection)command.Connection!).ProcessID;
            if (!CONNECTION_KEYS.TryGetValue(processId, out string? current) || current != key)
            {
                if (command.Transaction is null)
                {
                    await RunAsync(command, ("SELECT set_config('hasana.test', $1, false)", key), cancellationToken);
                    CONNECTION_KEYS[processId] = key;
                }
                else if (!TRANSACTION_KEYS.TryGetValue(processId, out (Guid Transaction, string Key) named) || named != (transaction, key))
                {
                    await RunAsync(command, ("SELECT set_config('hasana.test', $1, true)", key), cancellationToken);
                    TRANSACTION_KEYS[processId] = (transaction, key);
                }
            }
        }

        if (rows is { IsSetUp: true } && text.Contains(ORGANISATIONS, StringComparison.Ordinal) && OrganisationHeld().IsMatch(text))
            await RunAsync(command, ($"INSERT INTO {ORGANISATIONS} SELECT (jsonb_populate_record(shared, jsonb_build_object('test', $1))).* FROM {ORGANISATIONS} AS shared WHERE test = '' ON CONFLICT DO NOTHING", rows.Key), cancellationToken);
    }

    private static void ForgetTransactionOn(DbConnection? connection)
    {
        if (connection is NpgsqlConnection { State: ConnectionState.Open } open)
            TRANSACTION_KEYS.TryRemove(open.ProcessID, out _);
    }

    /// <summary>Runs the statement of <paramref name="setup" /> with its key just before <paramref name="command" />.</summary>
    private static async Task RunAsync(DbCommand command, (string Statement, string Key) setup, CancellationToken cancellationToken)
    {
        await using NpgsqlCommand first = new(setup.Statement, (NpgsqlConnection)command.Connection!, (NpgsqlTransaction?)command.Transaction);
        first.Parameters.Add(new NpgsqlParameter<string> { TypedValue = setup.Key });
        await first.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>What an added row does where another has its name.</summary>
    [GeneratedRegex(@"\bON CONFLICT \((name|email_hash)\)")]
    private static partial Regex NamedConflict();

    /// <summary>The taking of a lock on the whole install.</summary>
    [GeneratedRegex(@"\b(pg_advisory_xact_lock(?:_shared)?)\((@\w+)\)")]
    private static partial Regex InstallLock();

    /// <summary>A statement that changes the organisation or keeps others from changing it.</summary>
    [GeneratedRegex(@"\bUPDATE organisations\b|\bFROM organisations FOR ")]
    private static partial Regex OrganisationHeld();
}
