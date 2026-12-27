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

    private static readonly long[] EMPTY_LONGS = [];
    private static readonly Guid[] EMPTY_GUIDS = [];

    private static long _count;

    private readonly ConcurrentDictionary<string, IdSet> _ids = new();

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
        _ids.GetOrAdd(table, _ => new IdSet()).Add(id);
        if (id is long number)
            NEWEST.AddOrUpdate(table, number, (_, newest) => Math.Max(newest, number));
    }

    /// <summary>The ids of the test's own rows of the table that <paramref name="own" /> goes by, as the parameter its condition names.</summary>
    private NpgsqlParameter IdsFor(OwnColumn own)
    {
        if (!_ids.TryGetValue(own.Owner, out IdSet? noted))
            return own.IsGuid ? new NpgsqlParameter<Guid[]>(own.Parameter, EMPTY_GUIDS) : new NpgsqlParameter<long[]>(own.Parameter, EMPTY_LONGS);

        return own.IsGuid ? new NpgsqlParameter<Guid[]>(own.Parameter, noted.GuidIds()) : new NpgsqlParameter<long[]>(own.Parameter, noted.LongIds());
    }

    /// <summary>The one property that tells the rows of <paramref name="type" /> apart, a number or a <see cref="Guid" /> of their own; null without one.</summary>
    private static IReadOnlyProperty? IdOf(IReadOnlyEntityType type) =>
        type.FindPrimaryKey() is { Properties: [var id] } && !id.IsForeignKey() && (id.ClrType == typeof(long) || id.ClrType == typeof(Guid)) ? id : null;

    /// <summary>The ids one test noted for a table, with a cached typed array rebuilt on addition.</summary>
    private sealed class IdSet
    {
        private readonly Lock _gate = new();
        private readonly HashSet<object> _values = new();
        private long[]? _longs;
        private Guid[]? _guids;

        public void Add(object id)
        {
            lock (_gate)
            {
                if (!_values.Add(id))
                    return;

                _longs = null;
                _guids = null;
            }
        }

        public long[] LongIds()
        {
            lock (_gate)
                return _longs ??= _values.Cast<long>().ToArray();
        }

        public Guid[] GuidIds()
        {
            lock (_gate)
                return _guids ??= _values.Cast<Guid>().ToArray();
        }
    }

    /// <summary>Narrows every statement to the rows of <paramref name="only" />, or to those of the calling test when it is null.</summary>
    internal sealed partial class Narrowing(CallingTest? only = null) : DbCommandInterceptor
    {
        private const string WHERE = "WHERE ";
        private const string RETURNING = "RETURNING ";
        private const byte FLAG_IS_SET_UP = 1;
        private const byte FLAG_HAS_SHARED_ADMIN = 2;
        private const byte FLAG_IS_READING_ALL = 4;
        private const int MAX_CACHED_REWRITES = 8192;

        private static readonly ConcurrentDictionary<IModel, Dictionary<string, OwnColumn>> COLUMNS = new();
        private static readonly ConcurrentDictionary<(IModel Model, string Sql, byte Flags), RewrittenSql> REWRITES = new();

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
            if ((only ?? CallingTest.Current) is not { } test || eventData.Context is not { } db)
                return;

            string sql = command.CommandText;
            if (sql.StartsWith("INSERT INTO ", StringComparison.Ordinal)
                && !sql.Contains("SELECT ", StringComparison.Ordinal)
                && !sql.Contains("UPDATE ", StringComparison.Ordinal)
                && !sql.Contains("DELETE ", StringComparison.Ordinal))
                return;

            OwnRows rows = test.Rows;
            byte flags = (byte)((rows.IsSetUp ? FLAG_IS_SET_UP : 0) | (rows.HasSharedAdmin ? FLAG_HAS_SHARED_ADMIN : 0) | (rows.IsReadingAll ? FLAG_IS_READING_ALL : 0));
            (IModel Model, string Sql, byte Flags) key = (db.Model, sql, flags);
            RewrittenSql rewritten = REWRITES.TryGetValue(key, out RewrittenSql? cached)
                ? cached
                : CacheOrRewrite(key);
            command.CommandText = rewritten.Text;
            if (rewritten.HasOwnInstall)
                command.Parameters.Add(OwnInstall.Parameter(rows));

            foreach (OwnColumn own in rewritten.Columns)
            {
                command.Parameters.Add(rows.IdsFor(own));
                if (own.IsNewRead)
                    command.Parameters.Add(new NpgsqlParameter<long>(own.NewestParameter, NEWEST.GetValueOrDefault(own.Owner)));
            }
        }

        private static RewrittenSql CacheOrRewrite((IModel Model, string Sql, byte Flags) key)
        {
            RewrittenSql rewritten = Rewrite(key);
            if (REWRITES.Count < MAX_CACHED_REWRITES)
                REWRITES.TryAdd(key, rewritten);

            return rewritten;
        }

        private static RewrittenSql Rewrite((IModel Model, string Sql, byte Flags) key)
        {
            string text = key.Sql;
            Dictionary<string, OwnColumn> columns = COLUMNS.GetOrAdd(key.Model, OwnColumns);
            bool isSetUp = (key.Flags & FLAG_IS_SET_UP) != 0;
            bool hasSharedAdmin = (key.Flags & FLAG_HAS_SHARED_ADMIN) != 0;
            bool isReadingAll = (key.Flags & FLAG_IS_READING_ALL) != 0;
            OwnRows shape = new() { IsSetUp = isSetUp, HasSharedAdmin = hasSharedAdmin, IsReadingAll = isReadingAll };
            HashSet<OwnColumn> read = [];
            bool isVersioned = text.Contains("xmin", StringComparison.Ordinal);
            bool isBatch = text.Contains(";\n", StringComparison.Ordinal);
            foreach (Match changed in ChangedTable().Matches(text).Reverse())
            {
                if (ConditionOf(changed) is { } condition)
                    text = WithCondition(text, (changed.Index, condition));
            }

            string rewritten = ReadTables().Replace(text, match => ConditionOf(match) is { } condition ? OwnOf(match, condition) : match.Value);
            return new RewrittenSql(rewritten, read.DistinctBy(own => own.Parameter).ToArray(), OwnInstall.IsNamedIn(text));

            string? ConditionOf(Match match)
            {
                string table = match.Groups["table"].Value;
                bool isChange = match.Groups["change"].Success;
                string alias = isChange && match.Groups["alias"].Success ? match.Groups["alias"].Value : table;
                if (OwnInstall.Holds(table))
                    return OwnInstall.Condition(shape, (table, alias));

                if ((isChange ? !match.Groups["alias"].Success : isReadingAll) || !columns.TryGetValue(table, out OwnColumn? own))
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

    /// <summary>A narrowed SQL statement and the parameters each execution binds onto it.</summary>
    private sealed record RewrittenSql(string Text, OwnColumn[] Columns, bool HasOwnInstall);
}
