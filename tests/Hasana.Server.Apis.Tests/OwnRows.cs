using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>The rows one test added, and which of its background work reads no others.</summary>
internal sealed partial class OwnRows
{
    private static readonly AsyncLocal<IReadOnlySet<string>?> READ_ALONE = new();

    /// <summary>The tables read whole by every test: those with rows no context adds, and tags, which have one name across the install.</summary>
    private static readonly HashSet<string> WHOLE_TABLES = ["agent_authorization_codes", "data_protection_keys", "dependencies", "goal_values", "invites", "my_task_sections", "opened_reports", "seen_groups", "tags", "used_sums", "wrong_password_counts"];

    /// <summary>The highest id any test noted in each table.</summary>
    private static readonly ConcurrentDictionary<string, long> NEWEST = new();

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<object, bool>> _ids = new();

    /// <summary>The ids of the test's own rows of the table that <paramref name="own" /> goes by, as the parameter its condition names.</summary>
    private NpgsqlParameter IdsFor(OwnColumn own)
    {
        IEnumerable<object> ids = _ids.TryGetValue(own.Owner, out ConcurrentDictionary<object, bool>? noted) ? noted.Keys : [];
        return own.IsGuid ? new NpgsqlParameter<Guid[]>(own.Parameter, ids.Cast<Guid>().ToArray()) : new NpgsqlParameter<long[]>(own.Parameter, ids.Cast<long>().ToArray());
    }

    /// <summary>Counts the row of <paramref name="table" /> with this id, a number or a <see cref="Guid" />, among the test's own.</summary>
    public void Add(string table, object id)
    {
        _ids.GetOrAdd(table, _ => new ConcurrentDictionary<object, bool>()).TryAdd(id, true);
        if (id is long number)
            NEWEST.AddOrUpdate(table, number, (_, newest) => Math.Max(newest, number));
    }

    /// <summary>The one property that tells the rows of <paramref name="type" /> apart, a number or a <see cref="Guid" /> of their own; null without one.</summary>
    private static IReadOnlyProperty? IdOf(IReadOnlyEntityType type) =>
        type.FindPrimaryKey() is { Properties: [var id] } && !id.IsForeignKey() && (id.ClrType == typeof(long) || id.ClrType == typeof(Guid)) ? id : null;

    /// <summary>Has what runs from now on in this flow read only the test's own rows in <paramref name="tables" />, or in every table when there are none.</summary>
    public static void ReadAlone(params string[] tables) => READ_ALONE.Value = tables.ToHashSet();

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

    /// <summary>Narrows the statements of a flow that reads alone to the calling test's rows, and every statement on <paramref name="always" /> to those of <paramref name="only" />.</summary>
    internal sealed partial class Narrowing(CallingTest? only = null, params string[] always) : DbCommandInterceptor
    {
        private static readonly ConcurrentDictionary<IModel, Dictionary<string, OwnColumn>> COLUMNS = new();

        /// <summary>The start of a statement that removes the clients of agents that nobody connected, which goes by how many the install has.</summary>
        private const string CLIENT_REMOVAL = "DELETE FROM agent_clients ";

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
            IReadOnlySet<string>? alone = only is null ? READ_ALONE.Value : always.ToHashSet();
            if (alone is null && text.StartsWith(CLIENT_REMOVAL, StringComparison.Ordinal))
                alone = new HashSet<string> { "agent_clients" };
            if (alone is null || (only ?? CallingTest.Current) is not { Reading: not Reading.Everything } test || eventData.Context is not { } db)
                return;

            Dictionary<string, OwnColumn> columns = COLUMNS.GetOrAdd(db.Model, OwnColumns);
            HashSet<OwnColumn> read = [];
            bool isBatch = text.Contains(";\n", StringComparison.Ordinal);
            foreach (Match changed in ChangedTable().Matches(text).Reverse())
            {
                if (Find(changed) is { } column)
                    text = WithCondition(text, changed.Index, column.Condition(changed.Groups["alias"].Value));
            }

            command.CommandText = ReadTables().Replace(text, match => Find(match) is { } own ? OwnOf(match, own) : match.Value);
            foreach (OwnColumn own in read.DistinctBy(own => own.Parameter))
            {
                command.Parameters.Add(test.Rows.IdsFor(own));
                if (own.IsNewRead)
                    command.Parameters.Add(new NpgsqlParameter<long>(own.NewestParameter, NEWEST.GetValueOrDefault(own.Owner)));
            }

            OwnColumn? Find(Match match)
            {
                string table = match.Groups["table"].Value;
                if (alone.Count > 0 && !alone.Contains(table) || !columns.TryGetValue(table, out OwnColumn? own))
                    return null;

                own = own with { IsNewRead = isBatch && !own.IsGuid };
                read.Add(own);
                return own;
            }
        }

        /// <summary>The test's own rows of the table that <paramref name="match" /> reads, under the name the statement gives it.</summary>
        private static string OwnOf(Match match, OwnColumn own)
        {
            string table = match.Groups["table"].Value;
            string alias = match.Groups["alias"].Success ? match.Groups["alias"].Value : table;
            return $"{match.Groups["start"].Value}(SELECT * FROM {table} WHERE {own.Condition(table)}) AS {alias}";
        }

        /// <summary>The statements with <paramref name="condition" /> added to the one that starts at <paramref name="start" />, past the conditions of the queries inside it.</summary>
        private static string WithCondition(string statements, int start, string condition)
        {
            const string WHERE = "WHERE ";
            int depth = 0;
            int? asked = null;
            int end = start;
            for (; end < statements.Length && (depth > 0 || statements[end] != ';'); end++)
            {
                if (statements[end] == '(')
                    depth++;
                else if (statements[end] == ')')
                    depth--;
                else if (depth == 0 && asked is null && string.CompareOrdinal(statements, end, WHERE, 0, WHERE.Length) == 0)
                    asked = end + WHERE.Length;
            }

            return asked is { } at
                ? $"{statements[..at]}{condition} AND ({statements[at..end]}){statements[end..]}"
                : $"{statements[..end]} WHERE {condition}{statements[end..]}";
        }

        private static Dictionary<string, OwnColumn> OwnColumns(IModel model)
        {
            Dictionary<string, OwnColumn> columns = new();
            foreach (IEntityType type in model.GetEntityTypes().Where(type => !type.IsOwned()))
            {
                if (type.GetTableName() is { } table && !WHOLE_TABLES.Contains(table) && OwnColumnOf(type) is { } own)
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
                .Where(key => key.Properties.Count == 1 && IdOf(key.PrincipalEntityType) is not null && !WHOLE_TABLES.Contains(key.PrincipalEntityType.GetTableName()!));
            return parts.OrderBy(key => key.PrincipalEntityType.ClrType == typeof(Person)).FirstOrDefault() is { } part
                ? new OwnColumn(part.Properties[0].GetColumnName(), part.PrincipalEntityType.GetTableName()!, false)
                : null;
        }

        [GeneratedRegex(@"(?<start>(?<!DELETE )\bFROM\s+|\bJOIN\s+)(?<table>[a-z_]+)\b(?!\s*\()(?:\s+(?:AS\s+)?(?<alias>[a-z]\w*))?")]
        private static partial Regex ReadTables();

        [GeneratedRegex(@"^(?:DELETE FROM|UPDATE) (?<table>[a-z_]+) AS (?<alias>\w+)\b", RegexOptions.Multiline)]
        private static partial Regex ChangedTable();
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
