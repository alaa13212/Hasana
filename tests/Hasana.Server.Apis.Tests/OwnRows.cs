using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>The rows one test added, which are all it reads unless it asks for more.</summary>
internal sealed partial class OwnRows
{
    /// <summary>The table read whole by every test: a server keeps its keys there.</summary>
    private const string WHOLE_TABLE = "data_protection_keys";

    /// <summary>The columns that tell whose the rows are of the tables whose own key does not.</summary>
    private static readonly Dictionary<string, OwnColumn> OWNER_COLUMNS = new()
    {
        ["admin_sign_in_links"] = new OwnColumn("person_id", "people", false),
        ["agent_authorization_codes"] = new OwnColumn("person_id", "people", false),
        ["goal_values"] = new OwnColumn("goal_id", "goals", false),
        ["my_task_sections"] = new OwnColumn("person_id", "people", false),
        ["opened_reports"] = new OwnColumn("person_id", "people", false),
    };

    /// <summary>The highest id any test noted in each table.</summary>
    private static readonly ConcurrentDictionary<string, long> NEWEST = new();

    private static long _count;

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<object, bool>> _ids = new();

    /// <summary>What names the test in the rows of its <see cref="OwnInstall" />.</summary>
    public string Key { get; } = Interlocked.Increment(ref _count).ToInvariantString();

    /// <summary>Whether the test starts on the install that is set up for all, rather than on one nobody has set up.</summary>
    public bool IsSetUp { get; init; } = true;

    /// <summary>Whether the workspace admin of all is the test's too.</summary>
    public bool HasSharedAdmin { get; init; }

    /// <summary>Whether the test reads the rows of others too, so that PostgreSQL finds them as it does in an install.</summary>
    public bool IsReadingAll { get; set; }

    /// <summary>Shows a program that does not know tests this test's people alone; the address of <paramref name="database" /> it finds them at.</summary>
    public async Task<string> ShowInstallAsync(string database, CancellationToken cancellationToken)
    {
        string schema = $"install_{Key}";
        string shared = HasSharedAdmin ? "''" : $"'{Key}'";
        await using NpgsqlConnection connection = new(database);
        await connection.OpenAsync(cancellationToken);
        await using NpgsqlCommand show = new($"CREATE SCHEMA IF NOT EXISTS {schema}; CREATE OR REPLACE VIEW {schema}.people AS SELECT * FROM public.people WHERE test IN ({shared}, '{Key}')", connection);
        await show.ExecuteNonQueryAsync(cancellationToken);
        return new NpgsqlConnectionStringBuilder(database) { SearchPath = $"{schema},public", Pooling = false }.ConnectionString;
    }

    /// <summary>Counts the row of <paramref name="table" /> with this id, a number or a <see cref="Guid" />, among the test's own.</summary>
    public void Add(string table, object id)
    {
        _ids.GetOrAdd(table, _ => new ConcurrentDictionary<object, bool>()).TryAdd(id, true);
        if (id is long number)
            NEWEST.AddOrUpdate(table, number, (_, newest) => Math.Max(newest, number));
    }

    /// <summary>The ids of the test's own rows of the table that <paramref name="own" /> goes by, as the parameter its condition names.</summary>
    private NpgsqlParameter IdsFor(OwnColumn own)
    {
        IEnumerable<object> ids = _ids.TryGetValue(own.Owner, out ConcurrentDictionary<object, bool>? noted) ? noted.Keys : [];
        return own.IsGuid ? new NpgsqlParameter<Guid[]>(own.Parameter, ids.Cast<Guid>().ToArray()) : new NpgsqlParameter<long[]>(own.Parameter, ids.Cast<long>().ToArray());
    }

    /// <summary>The one property that tells the rows of <paramref name="type" /> apart, a number or a <see cref="Guid" /> of their own; null without one.</summary>
    private static IReadOnlyProperty? IdOf(IReadOnlyEntityType type) =>
        type.FindPrimaryKey() is { Properties: [var id] } && !id.IsForeignKey() && (id.ClrType == typeof(long) || id.ClrType == typeof(Guid)) ? id : null;

    /// <summary>Narrows every statement to the rows of <paramref name="only" />, or to those of the calling test when it is null.</summary>
    internal sealed partial class Narrowing(CallingTest? only = null) : DbCommandInterceptor
    {
        private const string WHERE = "WHERE ";
        private const string RETURNING = "RETURNING ";

        private static readonly ConcurrentDictionary<IModel, Dictionary<string, OwnColumn>> COLUMNS = new();

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Narrow(command, eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Narrow(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Narrow(command, eventData);
            return ValueTask.FromResult(result);
        }

        private void Narrow(DbCommand command, CommandEventData eventData)
        {
            string text = command.CommandText;
            if ((only ?? CallingTest.Current) is not { } test || eventData.Context is not { } db)
                return;

            Dictionary<string, OwnColumn> columns = COLUMNS.GetOrAdd(db.Model, OwnColumns);
            HashSet<OwnColumn> read = [];
            bool isVersioned = text.Contains("xmin", StringComparison.Ordinal);
            bool isBatch = text.Contains(";\n", StringComparison.Ordinal);
            foreach (Match changed in ChangedTable().Matches(text).Reverse())
            {
                if (ConditionOf(changed) is { } condition)
                    text = WithCondition(text, (changed.Index, condition));
            }

            command.CommandText = ReadTables().Replace(text, match => ConditionOf(match) is { } condition ? OwnOf(match, condition) : match.Value);
            if (OwnInstall.IsNamedIn(text))
                command.Parameters.Add(OwnInstall.Parameter(test.Rows));

            foreach (OwnColumn own in read.DistinctBy(own => own.Parameter))
            {
                command.Parameters.Add(test.Rows.IdsFor(own));
                if (own.IsNewRead)
                    command.Parameters.Add(new NpgsqlParameter<long>(own.NewestParameter, NEWEST.GetValueOrDefault(own.Owner)));
            }

            string? ConditionOf(Match match)
            {
                string table = match.Groups["table"].Value;
                bool isChange = match.Groups["change"].Success;
                string alias = isChange && match.Groups["alias"].Success ? match.Groups["alias"].Value : table;
                if (OwnInstall.Holds(table))
                    return OwnInstall.Condition(test.Rows, (table, alias));

                if ((isChange ? !match.Groups["alias"].Success : test.Rows.IsReadingAll) || !columns.TryGetValue(table, out OwnColumn? own))
                    return null;

                own = own with { IsNewRead = isBatch && !own.IsGuid };
                read.Add(own);
                return own.Condition(alias);
            }

            string OwnOf(Match match, string condition)
            {
                string table = match.Groups["table"].Value;
                string alias = match.Groups["alias"].Success ? match.Groups["alias"].Value : table;
                return $"{match.Groups["start"].Value}(SELECT {(isVersioned ? "xmin, *" : "*")} FROM {table} WHERE {condition}) AS {alias}";
            }
        }

        /// <summary>The statements with the condition of <paramref name="added" /> in the one that starts at its start, past the conditions of the queries inside it.</summary>
        private static string WithCondition(string statements, (int Start, string Condition) added)
        {
            int depth = 0;
            int? asked = null;
            int end = added.Start;
            for (; end < statements.Length && (depth > 0 || statements[end] != ';' && string.CompareOrdinal(statements, end, RETURNING, 0, RETURNING.Length) != 0); end++)
            {
                if (statements[end] == '(')
                    depth++;
                else if (statements[end] == ')')
                    depth--;
                else if (depth == 0 && asked is null && string.CompareOrdinal(statements, end, WHERE, 0, WHERE.Length) == 0)
                    asked = end + WHERE.Length;
            }

            return asked is { } at
                ? $"{statements[..at]}{added.Condition} AND ({statements[at..end]}) {statements[end..]}"
                : $"{statements[..end]} WHERE {added.Condition} {statements[end..]}";
        }

        private static Dictionary<string, OwnColumn> OwnColumns(IModel model)
        {
            Dictionary<string, OwnColumn> columns = new(OWNER_COLUMNS);
            foreach (IEntityType type in model.GetEntityTypes().Where(type => !type.IsOwned()))
            {
                if (type.GetTableName() is { } table && table != WHOLE_TABLE && !OWNER_COLUMNS.ContainsKey(table) && OwnColumnOf(type) is { } own)
                    columns[table] = own;
            }

            return columns;
        }

        /// <summary>The id of <paramref name="type" />, or the part of its key that names a row of a table with ids, one of a person last; null without either.</summary>
        private static OwnColumn? OwnColumnOf(IEntityType type)
        {
            if (IdOf(type) is { } id)
                return new OwnColumn(id.GetColumnName(), type.GetTableName()!, id.ClrType == typeof(Guid));

            IEnumerable<IForeignKey> parts = (type.FindPrimaryKey()?.Properties ?? []).SelectMany(property => property.GetContainingForeignKeys())
                .Where(key => key.Properties.Count == 1 && IdOf(key.PrincipalEntityType) is not null);
            return parts.OrderBy(key => key.PrincipalEntityType.ClrType == typeof(Person)).FirstOrDefault() is { } part
                ? new OwnColumn(part.Properties[0].GetColumnName(), part.PrincipalEntityType.GetTableName()!, false)
                : null;
        }

        [GeneratedRegex(@"(?<start>(?<!DELETE )\bFROM\s+|\bJOIN\s+)(?<table>[a-z_]+)\b(?!\s*\()(?:\s+(?:AS\s+)?(?<alias>[a-z]\w*))?")]
        private static partial Regex ReadTables();

        [GeneratedRegex(@"^(?<change>DELETE FROM|UPDATE) (?<table>[a-z_]+)(?: AS (?<alias>\w+))?\b", RegexOptions.Multiline)]
        private static partial Regex ChangedTable();
    }

    /// <summary>Notes the rows that contexts add for <paramref name="test" />, or for the calling test when it is null.</summary>
    internal sealed class Noting(CallingTest? test) : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Watch(eventData.Context!);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Watch(eventData.Context!);
            return ValueTask.FromResult(result);
        }

        private void Watch(DbContext db)
        {
            db.ChangeTracker.StateChanged -= Note;
            db.ChangeTracker.StateChanged += Note;
        }

        private void Note(object? sender, EntityStateChangedEventArgs change)
        {
            if (change is { OldState: EntityState.Added, NewState: EntityState.Unchanged } && (test ?? CallingTest.Current) is { } owner
                                                                                           && change.Entry.Metadata.GetTableName() is { } table && IdOf(change.Entry.Metadata) is { } id)
                owner.Rows.Add(table, change.Entry.Property(id.Name).CurrentValue!);
        }
    }

    /// <summary>
    ///     The column that says whose row a row is: it holds an id of a row of <paramref name="Owner" />. Where <see cref="IsNewRead" />, rows added since the statement was sent count
    ///     as the test's own too, as a batch may have waited for them.
    /// </summary>
    private sealed record OwnColumn(string Name, string Owner, bool IsGuid)
    {
        public bool IsNewRead { get; init; }

        public string Parameter => $"own_{Owner}";

        public string NewestParameter => $"newest_{Owner}";

        /// <summary>That the row <paramref name="alias" /> names is the test's own.</summary>
        public string Condition(string alias) => IsNewRead ? $"({alias}.{Name} = ANY(@{Parameter}) OR {alias}.{Name} > @{NewestParameter})" : $"{alias}.{Name} = ANY(@{Parameter})";
    }
}
