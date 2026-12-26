using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has what an install names once, such as the project of an Asana id, be named once for each test, so tests on one database may use the same names.</summary>
/// <param name="test">The test whose rows are added; the calling test when it is null.</param>
internal sealed class OwnNames(CallingTest? test) : DbCommandInterceptor
{
    private const string ADDED = "INSERT INTO ";

    private static readonly string[] TABLES = ["asana_goal_teams", "asana_goals", "asana_portfolios", "asana_projects", "asana_users", "people", "raw_items"];

    /// <summary>Adds the test that made a row to it and to the unique indexes of its table.</summary>
    public static string Schema { get; } =
        $"""
         DO $$
         DECLARE
             named record;
         BEGIN
             FOR named IN SELECT unnest(ARRAY['{string.Join("', '", TABLES)}']) AS name LOOP
                 EXECUTE format('ALTER TABLE %I ADD COLUMN test text NOT NULL DEFAULT coalesce(current_setting(''hasana.test'', true), '''')', named.name);
             END LOOP;
             FOR named IN SELECT indexrelid::regclass AS name, pg_get_indexdef(indexrelid) AS definition FROM pg_index
                          WHERE indrelid::regclass::text IN ('{string.Join("', '", TABLES)}') AND indisunique AND NOT indisprimary LOOP
                 EXECUTE format('DROP INDEX %s', named.name);
                 EXECUTE regexp_replace(named.definition, '\)( NULLS NOT DISTINCT)?$', ', test)\1');
             END LOOP;
         END $$;
         """;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await NameAsync(command, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await NameAsync(command, cancellationToken);
        return result;
    }

    /// <summary>Tells the connection of <paramref name="command" /> the test, when it adds a row that is named once.</summary>
    private async Task NameAsync(DbCommand command, CancellationToken cancellationToken)
    {
        if (!TABLES.Any(table => command.CommandText.Contains($"{ADDED}{table} ", StringComparison.Ordinal)))
            return;

        await using NpgsqlCommand name = new("SELECT set_config('hasana.test', $1, false)", (NpgsqlConnection)command.Connection!, (NpgsqlTransaction?)command.Transaction);
        name.Parameters.AddWithValue((test ?? CallingTest.Current)?.Key ?? string.Empty);
        await name.ExecuteNonQueryAsync(cancellationToken);
    }
}
