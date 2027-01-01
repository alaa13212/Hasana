using System.Collections;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Jobs;
using Hasana.Domain.People;
using Hasana.Infrastructure.Jobs;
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

    private const string PEOPLE = "people";

    /// <summary>The columns that tell whose the rows are of the tables whose own key does not.</summary>
    private static readonly Dictionary<string, OwnColumn> OWNER_COLUMNS = new()
    {
        ["admin_sign_in_links"] = new OwnColumn("person_id", PEOPLE, false),
        ["agent_authorization_codes"] = new OwnColumn("person_id", PEOPLE, false),
        ["goal_values"] = new OwnColumn("goal_id", "goals", false),
        ["my_task_sections"] = new OwnColumn("person_id", PEOPLE, false),
        ["opened_reports"] = new OwnColumn("person_id", PEOPLE, false),
    };

    /// <summary>The highest id any test noted in each table.</summary>
    private static readonly ConcurrentDictionary<string, long> NEWEST = new();

    private static readonly long[] EMPTY_LONGS = [];
    private static readonly Guid[] EMPTY_GUIDS = [];

    private static long _count;

    private readonly ConcurrentDictionary<string, IdSet> _ids = new();
    private readonly ConcurrentDictionary<string, byte> _jobTypes = new();
    private readonly ConcurrentDictionary<NoticeChannel, byte> _noticeChannels = new();
    private string? _key;

    /// <summary>The numeric key of this test.</summary>
    public long KeyNumber { get; } = Interlocked.Increment(ref _count);

    /// <summary>What names the test in the rows of its <see cref="OwnInstall" />.</summary>
    public string Key => _key ??= KeyNumber.ToInvariantString();

    /// <summary>Whether the test starts on the install that is set up for all, rather than on one nobody has set up.</summary>
    public bool IsSetUp { get; init; } = true;

    /// <summary>Whether the workspace admin of all is the test's too.</summary>
    public bool HasSharedAdmin { get; init; }

    /// <summary>Whether the test reads the rows of others too, so that PostgreSQL finds them as it does in an install.</summary>
    public bool IsReadingAll { get; set; }

    /// <summary>Whether this test has written or locked its own organisation row.</summary>
    public bool HasOwnOrganisation { get; set; }

    /// <summary>The answers the test got from the database already.</summary>
    public RepeatedReads Reads { get; } = new();

    /// <summary>Whether this test has added any row to <paramref name="table" />.</summary>
    public bool HasAny(string table) => _ids.ContainsKey(table);

    /// <summary>Whether this test has added any job that <paramref name="lane" /> may claim.</summary>
    public bool HasJobFor(JobLane lane)
    {
        if (!_ids.ContainsKey("jobs"))
            return false;

        if (!lane.IsExcluding)
        {
            foreach (string type in lane.Types)
            {
                if (_jobTypes.ContainsKey(type))
                    return true;
            }

            return false;
        }

        foreach (string type in _jobTypes.Keys)
        {
            if (Array.IndexOf(lane.Types, type) < 0)
                return true;
        }

        return false;
    }

    /// <summary>Whether this test has added any notice delivery for <paramref name="channel" />.</summary>
    public bool HasNoticeDeliveryFor(NoticeChannel channel) => _noticeChannels.ContainsKey(channel);

    /// <summary>Records that this test added a job of <paramref name="type" />.</summary>
    public void AddJobType(string type) => _jobTypes[type] = 0;

    /// <summary>Records that this test added a notice delivery for <paramref name="channel" />.</summary>
    public void AddNoticeChannel(NoticeChannel channel) => _noticeChannels[channel] = 0;

    /// <summary>Shows a program that does not know tests this test's install alone; the address of <paramref name="database" /> it finds it at.</summary>
    public async Task<string> ShowInstallAsync(string database, CancellationToken cancellationToken)
    {
        Reads.IsOff = true;
        string schema = $"install_{Key}";
        await using NpgsqlConnection connection = new(database);
        await connection.OpenAsync(cancellationToken);
        await using NpgsqlCommand show = new($"CREATE SCHEMA IF NOT EXISTS {schema}; {OwnInstall.ViewsIn(schema, this)}", connection);
        await show.ExecuteNonQueryAsync(cancellationToken);
        return new NpgsqlConnectionStringBuilder(database) { SearchPath = $"{schema},public", Pooling = false }.ConnectionString;
    }

    /// <summary>Counts the row of <paramref name="table" /> with this id, a number or a <see cref="Guid" />, among the test's own.</summary>
    public void Add(string table, object id)
    {
        _ids.GetOrAdd(table, _ => new IdSet()).Add(id);
        Reads.Forget(table);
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

    /// <summary>A reader backed by a cached result set from the immutable shared organisation row.</summary>
    private sealed class CachedDataReader(CachedResult data) : StubDataReaderBase
    {
        private int _row = -1;

        public override int FieldCount => data.Names.Length;

        public override bool HasRows => data.Rows.Length > 0;

        public override bool IsClosed => _row >= data.Rows.Length;

        public override bool Read() => ++_row < data.Rows.Length;

        public override string GetDataTypeName(int ordinal) => data.DataTypeNames[ordinal];

        public override Type GetFieldType(int ordinal) => data.Types[ordinal];

        public override string GetName(int ordinal) => data.Names[ordinal];

        public override int GetOrdinal(string name) => Array.IndexOf(data.Names, name);

        public override object GetValue(int ordinal) => data.Rows[_row][ordinal] ?? DBNull.Value;

        public override bool IsDBNull(int ordinal) => data.Rows[_row][ordinal] is null;
    }

    private sealed record CachedResult(string[] Names, Type[] Types, string[] DataTypeNames, object?[][] Rows)
    {
        public static CachedResult Read(DbDataReader reader)
        {
            (string[] names, Type[] types, string[] dataTypeNames) = ReadSchema(reader);
            List<object?[]> rows = [];
            while (reader.Read())
                rows.Add(ReadRow(reader, names.Length));

            return new CachedResult(names, types, dataTypeNames, [.. rows]);
        }

        public static async Task<CachedResult> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
        {
            (string[] names, Type[] types, string[] dataTypeNames) = ReadSchema(reader);
            List<object?[]> rows = [];
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(ReadRow(reader, names.Length));

            return new CachedResult(names, types, dataTypeNames, [.. rows]);
        }

        private static (string[] Names, Type[] Types, string[] DataTypeNames) ReadSchema(DbDataReader reader)
        {
            int fields = reader.FieldCount;
            string[] names = new string[fields];
            Type[] types = new Type[fields];
            string[] dataTypeNames = new string[fields];
            for (int index = 0; index < fields; index++)
            {
                names[index] = reader.GetName(index);
                types[index] = reader.GetFieldType(index);
                dataTypeNames[index] = reader.GetDataTypeName(index);
            }

            return (names, types, dataTypeNames);
        }

        private static object?[] ReadRow(DbDataReader reader, int fields)
        {
            object?[] row = new object?[fields];
            for (int index = 0; index < fields; index++)
                row[index] = reader.IsDBNull(index) ? null : reader.GetValue(index);

            return row;
        }
    }

    /// <summary>An empty reader returned for queries whose required test tables hold no rows.</summary>
    private sealed class EmptyDataReader(string[] names) : StubDataReaderBase
    {
        public override int FieldCount => names.Length;

        public override bool HasRows => false;

        public override bool IsClosed => false;

        public override int RecordsAffected => 0;

        public override bool Read() => false;

        public override string GetDataTypeName(int ordinal) => "text";

        public override Type GetFieldType(int ordinal) => typeof(object);

        public override string GetName(int ordinal) => names[ordinal];

        public override int GetOrdinal(string name) => Array.IndexOf(names, name);

        public override object GetValue(int ordinal) => throw new InvalidOperationException();

        public override int GetValues(object[] values) => 0;

        public override bool IsDBNull(int ordinal) => true;
    }

    private enum EmptyKind : byte
    {
        None,
        EmptyRows,
        FalseExists,
        ZeroCountInt,
        ZeroCountLong,
        NullValue,
        ZeroNonQuery,
    }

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
        private const string UNION_ALL = "UNION ALL";
        private const string ORGANISATIONS = "organisations";
        private const byte FLAG_IS_SET_UP = 1;
        private const byte FLAG_HAS_SHARED_ADMIN = 2;
        private const byte FLAG_IS_READING_ALL = 4;
        private const int MAX_CACHED_REWRITES = 32768;

        /// <summary>What ends the tables a query reads, or keeps the rows of the first of them that its WHERE would not.</summary>
        private static readonly string[] FROM_ENDS = [WHERE, "RIGHT ", "FULL ", .. EmptyQueries.QUERY_ENDS];

        /// <summary>What ends the ON of a join.</summary>
        private static readonly string[] JOIN_ENDS = [WHERE, "INNER ", "LEFT ", "RIGHT ", "FULL ", "CROSS ", "JOIN ", .. EmptyQueries.QUERY_ENDS];

        private static readonly ConcurrentDictionary<IModel, Dictionary<string, OwnColumn>> COLUMNS = new();
        private static readonly ConcurrentDictionary<(IModel Model, string Sql, byte Flags), RewrittenSql> REWRITES = new();
        private static readonly ConcurrentDictionary<string, CachedResult> SHARED_ORG_RESULTS = new();
        private static readonly ConditionalWeakTable<DbCommand, string> PENDING_ORG_CACHE = new();

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            TryShortCircuitReader(command, eventData) ?? result;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(TryShortCircuitReader(command, eventData) ?? result);

        public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
        {
            if (!PENDING_ORG_CACHE.TryGetValue(command, out string? cacheKey))
                return result;

            PENDING_ORG_CACHE.Remove(command);
            CachedResult cached = CachedResult.Read(result);
            result.Dispose();
            SHARED_ORG_RESULTS.TryAdd(cacheKey, cached);
            return new CachedDataReader(cached);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (!PENDING_ORG_CACHE.TryGetValue(command, out string? cacheKey))
                return result;

            PENDING_ORG_CACHE.Remove(command);
            CachedResult cached = await CachedResult.ReadAsync(result, cancellationToken);
            await result.DisposeAsync();
            SHARED_ORG_RESULTS.TryAdd(cacheKey, cached);
            return new CachedDataReader(cached);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Prepare((command, eventData), false) is { Empty: EmptyKind.ZeroNonQuery })
                return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));

            return ValueTask.FromResult(result);
        }

        private InterceptionResult<DbDataReader>? TryShortCircuitReader(DbCommand command, CommandEventData eventData)
        {
            PENDING_ORG_CACHE.Remove(command);
            if (Prepare((command, eventData), true) is not { } matched)
                return null;

            if (matched.Cached is { } cached)
                return InterceptionResult<DbDataReader>.SuppressWithResult(new CachedDataReader(cached));

            return matched.Empty switch
            {
                EmptyKind.EmptyRows => InterceptionResult<DbDataReader>.SuppressWithResult(matched.EmptyReader!),
                EmptyKind.FalseExists => InterceptionResult<DbDataReader>.SuppressWithResult(new ScalarDataReader<bool>(false)),
                EmptyKind.ZeroCountInt => InterceptionResult<DbDataReader>.SuppressWithResult(new ScalarDataReader<int>(0)),
                EmptyKind.NullValue => InterceptionResult<DbDataReader>.SuppressWithResult(new ScalarDataReader<string?>(null)),
                EmptyKind.ZeroCountLong => InterceptionResult<DbDataReader>.SuppressWithResult(new ScalarDataReader<long>(0L)),
                _ => null,
            };
        }

        private ShortCircuitMatch? Prepare((DbCommand Command, CommandEventData Event) sent, bool isReader)
        {
            DbCommand command = sent.Command;
            if ((only ?? CallingTest.Current) is not { } test || sent.Event.Context is not { } db)
                return null;

            OwnRows rows = test.Rows;
            string sql = command.CommandText;
            if (!rows.HasOwnOrganisation && sql.Contains(ORGANISATIONS, StringComparison.Ordinal) && IsOrganisationMutationOrLock(sql))
                rows.HasOwnOrganisation = true;

            if (sql.StartsWith("INSERT INTO ", StringComparison.Ordinal)
                && !sql.Contains("SELECT ", StringComparison.Ordinal)
                && !sql.Contains("UPDATE ", StringComparison.Ordinal)
                && !sql.Contains("DELETE ", StringComparison.Ordinal))
                return null;

            byte flags = (byte)((rows.IsSetUp ? FLAG_IS_SET_UP : 0) | (rows.HasSharedAdmin ? FLAG_HAS_SHARED_ADMIN : 0) | (rows.IsReadingAll ? FLAG_IS_READING_ALL : 0));
            (IModel Model, string Sql, byte Flags) key = (db.Model, sql, flags);
            RewrittenSql rewritten = REWRITES.TryGetValue(key, out RewrittenSql? cached)
                ? cached
                : CacheOrRewrite(key);

            if (isReader && rewritten.IsCacheableSharedOrg && rows is { IsSetUp: true, HasOwnOrganisation: false, IsReadingAll: false } && command.Parameters.Count == 0)
            {
                if (SHARED_ORG_RESULTS.TryGetValue(sql, out CachedResult? sharedResult))
                    return new ShortCircuitMatch(EmptyKind.None, null, sharedResult);

                PENDING_ORG_CACHE.AddOrUpdate(command, sql);
            }

            if (rewritten.IsEmpty?.Invoke(rows) == true)
                return new ShortCircuitMatch(rewritten.Empty, rewritten.EmptyReader, null);

            if (isReader && rewritten.UnionBranches is { } branches)
            {
                PrepareUnionAll(command, (rows, branches));
                return null;
            }

            command.CommandText = rewritten.Text;
            if (rewritten.HasOwnInstall)
                command.Parameters.Add(OwnInstall.Parameter(rows));

            foreach (OwnColumn own in rewritten.Columns)
            {
                command.Parameters.Add(rows.IdsFor(own));
                if (own.IsNewRead)
                    command.Parameters.Add(new NpgsqlParameter<long>(own.NewestParameter, NEWEST.GetValueOrDefault(own.Owner)));
            }

            return null;
        }

        /// <summary>Sends only the branches of a union that may have rows for the test.</summary>
        private static void PrepareUnionAll(DbCommand command, (OwnRows Rows, UnionBranch[] Branches) union)
        {
            UnionBranch[] kept = Array.FindAll(union.Branches, branch => branch.IsEmpty?.Invoke(union.Rows) != true);
            command.CommandText = string.Join("\nUNION ALL\n", kept.Select(branch => branch.RewrittenText));
            foreach (OwnColumn own in kept.SelectMany(branch => branch.Columns).DistinctBy(own => own.Parameter))
                command.Parameters.Add(union.Rows.IdsFor(own));
        }

        private static bool IsOrganisationMutationOrLock(string sql) =>
            sql.Contains("UPDATE organisations", StringComparison.Ordinal)
            || sql.Contains("INSERT INTO organisations", StringComparison.Ordinal)
            || sql.Contains("DELETE FROM organisations", StringComparison.Ordinal)
            || sql.Contains("FROM organisations FOR ", StringComparison.Ordinal)
            || sql.Contains("organisations AS", StringComparison.Ordinal) && sql.Contains("FOR ", StringComparison.Ordinal);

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
            bool isBatch = text.Contains(";\n", StringComparison.Ordinal);
            foreach (Match changed in ChangedTable().Matches(text).Reverse())
            {
                if (ConditionOf(changed) is { } condition)
                    text = WithCondition(text, (changed.Index, condition));
            }

            string rewritten = Narrowed(text, ConditionOf);
            bool hasOwnInstall = OwnInstall.IsNamedIn(text);
            OwnColumn[] ownColumns = read.DistinctBy(own => own.Parameter).ToArray();
            bool isCacheableSharedOrg = isSetUp && !isReadingAll && !isBatch && IsCacheableSharedOrgQuery(key.Sql);
            (EmptyKind empty, Func<OwnRows, bool>? isEmpty) = isReadingAll || isBatch || key.Sql.Contains(';') ? default : EmptyAnswerOf(key.Sql, columns);
            EmptyDataReader? emptyReader = null;
            if (empty == EmptyKind.EmptyRows)
            {
                if (EmptyQueries.ColumnsOf(key.Sql) is { } names)
                    emptyReader = new EmptyDataReader(names);
                else
                    isEmpty = null;
            }

            UnionBranch[]? unionBranches = isReadingAll || isBatch || hasOwnInstall ? null : UnionBranchesOf(key.Sql, columns);
            return new RewrittenSql(rewritten, ownColumns, hasOwnInstall, empty, isEmpty, emptyReader, isCacheableSharedOrg, unionBranches);

            string? ConditionOf(Match match)
            {
                string table = match.Groups["table"].Value;
                bool isChange = match.Groups["change"].Success;
                string alias = AliasOf(match);
                if (OwnInstall.Holds(table))
                    return OwnInstall.Condition(shape, (table, alias));

                if ((isChange ? !match.Groups["alias"].Success : isReadingAll) || !columns.TryGetValue(table, out OwnColumn? own))
                    return null;

                own = own with { IsNewRead = isBatch && !own.IsGuid };
                read.Add(own);
                return own.Condition(alias);
            }
        }

        /// <summary>The statements with what <paramref name="conditionOf" /> says of each table they read, where it says anything.</summary>
        private static string Narrowed(string statements, Func<Match, string?> conditionOf)
        {
            string columns = statements.Contains("xmin", StringComparison.Ordinal) ? "xmin, *" : "*";
            foreach (Match read in ReadTables().Matches(statements).Reverse())
            {
                if (conditionOf(read) is not { } condition)
                    continue;

                int end = read.Index + read.Length;
                statements = ConditionPlace(statements, read) switch
                {
                    { Start: var start, End: var close } when start == close => $"{statements[..start]} WHERE {condition} {statements[start..]}",
                    { Start: var start, End: var close } => $"{statements[..start]} {condition} AND ({statements[start..close]}) {statements[close..]}",
                    null => $"{statements[..read.Index]}{read.Groups["start"].Value}(SELECT {columns} FROM {read.Groups["table"].Value} AS {AliasOf(read)} WHERE {condition}) AS {AliasOf(read)}{statements[end..]}",
                };
            }

            return statements;
        }

        private static string AliasOf(Match read) => read.Groups["alias"].Success ? read.Groups["alias"].Value : read.Groups["table"].Value;

        /// <summary>
        ///     Where the condition stands that a row of the table <paramref name="read" /> names must meet: what follows its ON or the WHERE of its query, or the empty place for a
        ///     WHERE that is not there. Null where only a query of its own can hold the condition.
        /// </summary>
        private static (int Start, int End)? ConditionPlace(string statements, Match read)
        {
            SqlPlace after = new(statements, read.Index + read.Length);
            if (read.Groups["start"].Value.StartsWith("JOIN", StringComparison.Ordinal))
            {
                string before = statements[..read.Index].TrimEnd();
                SqlPlace on = after.PastSpace();
                return (before.EndsWith("INNER", StringComparison.Ordinal) || before.EndsWith("LEFT", StringComparison.Ordinal)) && on.Is("ON ")
                    ? (on.At + 2, on.Past(2).ClauseEnd(JOIN_ENDS))
                    : null;
            }

            SqlPlace next = after with { At = after.ClauseEnd(FROM_ENDS) };
            if (next.Is("RIGHT ") || next.Is("FULL "))
                return null;

            return next.Is(WHERE) ? (next.At + WHERE.Length, next.Past(WHERE.Length).ClauseEnd(EmptyQueries.QUERY_ENDS)) : (next.At, next.At);
        }

        private static bool IsCacheableSharedOrgQuery(string sql)
        {
            if (!sql.StartsWith("SELECT ", StringComparison.Ordinal) || sql.Contains(';'))
                return false;

            if (!sql.Contains(ORGANISATIONS, StringComparison.Ordinal)
                || sql.Contains("FOR ", StringComparison.Ordinal)
                || sql.Contains("JOIN ", StringComparison.Ordinal)
                || sql.Contains("UNION", StringComparison.Ordinal)
                || sql.Contains("WITH ", StringComparison.Ordinal))
                return false;

            MatchCollection tables = ReadTables().Matches(sql);
            if (tables.Count == 0)
                return false;

            foreach (Match match in tables)
            {
                if (match.Groups["table"].Value != ORGANISATIONS)
                    return false;
            }

            return true;
        }

        /// <summary>The queries that <paramref name="sql" /> is a union of, each narrowed; null for anything else.</summary>
        private static UnionBranch[]? UnionBranchesOf(string sql, Dictionary<string, OwnColumn> columns)
        {
            if (!sql.StartsWith("SELECT ", StringComparison.Ordinal) || sql.Contains(';') || new SqlPlace(sql, 0).ClauseEnd("ORDER BY", "LIMIT ", "FOR ", "EXCEPT", "INTERSECT") < sql.Length)
                return null;

            EmptyQueries emptyQueries = new(table => EmptinessOf(table, columns));
            List<UnionBranch> branches = [];
            for (int start = 0; start < sql.Length;)
            {
                int end = new SqlPlace(sql, start).ClauseEnd("UNION");
                if (end < sql.Length && !new SqlPlace(sql, end).Is(UNION_ALL))
                    return null;

                string branch = sql[start..end].Trim();
                (string text, OwnColumn[] read) = NarrowedBranch(branch, columns);
                branches.Add(new UnionBranch(text, read, emptyQueries.OfQuery(branch)));
                start = end + UNION_ALL.Length;
            }

            return branches.Count > 1 && branches.Exists(branch => branch.IsEmpty is not null) ? [.. branches] : null;
        }

        private static (string Text, OwnColumn[] Columns) NarrowedBranch(string branch, Dictionary<string, OwnColumn> columns)
        {
            HashSet<OwnColumn> read = [];
            string text = Narrowed(branch, match =>
            {
                if (!columns.TryGetValue(match.Groups["table"].Value, out OwnColumn? own))
                    return null;

                read.Add(own);
                return own.Condition(AliasOf(match));
            });
            return (text, read.DistinctBy(own => own.Parameter).ToArray());
        }

        /// <summary>What a test without rows gets from <paramref name="sql" />, and which test that is.</summary>
        private static (EmptyKind Empty, Func<OwnRows, bool>? IsEmpty) EmptyAnswerOf(string sql, Dictionary<string, OwnColumn> columns)
        {
            if (sql.StartsWith("DELETE FROM ", StringComparison.Ordinal) || sql.StartsWith("UPDATE ", StringComparison.Ordinal))
            {
                Match changed = ChangedTable().Match(sql);
                return changed.Groups["alias"].Success && !sql.Contains("RETURNING", StringComparison.Ordinal)
                    ? (EmptyKind.ZeroNonQuery, EmptinessOf(changed.Groups["table"].Value, columns))
                    : default;
            }

            if (!sql.StartsWith("SELECT ", StringComparison.Ordinal) || sql.Contains("pg_", StringComparison.Ordinal))
                return default;

            EmptyQueries emptyQueries = new(table => EmptinessOf(table, columns));
            if (EmptyQueries.AskedToExist(sql) is { } asked)
                return (EmptyKind.FalseExists, emptyQueries.OfQuery(asked));

            if (OneValue().Match(sql) is { Success: true } value && new SqlPlace(sql, value.Length).ClauseEnd("GROUP BY", "HAVING ", "UNION", "EXCEPT", "INTERSECT") == sql.Length)
            {
                EmptyKind kind = value.Groups["highest"].Success ? EmptyKind.NullValue : value.Groups["int"].Success ? EmptyKind.ZeroCountInt : EmptyKind.ZeroCountLong;
                return (kind, emptyQueries.OfSources(sql));
            }

            return (EmptyKind.EmptyRows, emptyQueries.OfQuery(sql));
        }

        /// <summary>
        ///     Whether a test has no rows in <paramref name="table" />: it added none of the rows its rows go by, or never wrote it. Others write the rows of the workspace admin they share.
        /// </summary>
        private static Func<OwnRows, bool>? EmptinessOf(string table, Dictionary<string, OwnColumn> columns)
        {
            if (OwnInstall.Holds(table) || !columns.TryGetValue(table, out OwnColumn? own))
                return null;

            string owner = own.Owner;
            return owner == table || owner == PEOPLE ? rows => !rows.HasAny(owner) : rows => !rows.HasAny(owner) || !rows.Reads.HasAdded(table);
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

        [GeneratedRegex(@"^SELECT (?:count\(\*\)(?<int>::int)?|(?<highest>(?:max|min)\([\w.]+\)))\s+(?=FROM )")]
        private static partial Regex OneValue();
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
            {
                owner.Rows.Add(table, change.Entry.Property(id.Name).CurrentValue!);
                if (change.Entry.Entity is Job job)
                    owner.Rows.AddJobType(job.Type);
                else if (change.Entry.Entity is NoticeDelivery delivery)
                    owner.Rows.AddNoticeChannel(delivery.Channel);
            }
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
    private sealed record RewrittenSql(
        string Text,
        OwnColumn[] Columns,
        bool HasOwnInstall,
        EmptyKind Empty,
        Func<OwnRows, bool>? IsEmpty,
        EmptyDataReader? EmptyReader,
        bool IsCacheableSharedOrg,
        UnionBranch[]? UnionBranches);

    /// <summary>A single-row, single-column reader returning a constant scalar value.</summary>
    private sealed class ScalarDataReader<T>(T value) : StubDataReaderBase
    {
        private int _state;

        public override int FieldCount => 1;

        public override bool HasRows => true;

        public override bool IsClosed => _state > 1;

        public override bool Read() => ++_state == 1;

        public override string GetDataTypeName(int ordinal) => typeof(T).Name;

        public override Type GetFieldType(int ordinal) => typeof(T);

        public override string GetName(int ordinal) => "Value";

        public override int GetOrdinal(string name) => 0;

        public override object GetValue(int ordinal) => value!;

        public override bool IsDBNull(int ordinal) => value is null;
    }

    private readonly record struct ShortCircuitMatch(EmptyKind Empty, EmptyDataReader? EmptyReader, CachedResult? Cached);

    /// <summary>Base reader for short-circuited and cached query results.</summary>
    internal abstract class StubDataReaderBase : DbDataReader
    {
        public override int RecordsAffected => -1;

        public override int Depth => 0;

        public override object this[int ordinal] => GetValue(ordinal);

        public override object this[string name] => GetValue(GetOrdinal(name));

        public override Task<bool> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read());

        public override bool NextResult() => false;

        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => Task.FromResult(false);

        public override bool GetBoolean(int ordinal) => (bool)GetValue(ordinal);

        public override byte GetByte(int ordinal) => Convert.ToByte(GetValue(ordinal));

        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw new InvalidOperationException();

        public override char GetChar(int ordinal) => Convert.ToChar(GetValue(ordinal));

        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw new InvalidOperationException();

        public override DateTime GetDateTime(int ordinal) => (DateTime)GetValue(ordinal);

        public override decimal GetDecimal(int ordinal) => (decimal)GetValue(ordinal);

        public override double GetDouble(int ordinal) => (double)GetValue(ordinal);

        public override float GetFloat(int ordinal) => (float)GetValue(ordinal);

        public override Guid GetGuid(int ordinal) => (Guid)GetValue(ordinal);

        public override short GetInt16(int ordinal) => (short)GetValue(ordinal);

        public override int GetInt32(int ordinal) => (int)GetValue(ordinal);

        public override long GetInt64(int ordinal) => (long)GetValue(ordinal);

        public override string GetString(int ordinal) => (string)GetValue(ordinal);

        public override int GetValues(object[] values)
        {
            int count = Math.Min(values.Length, FieldCount);
            for (int index = 0; index < count; index++)
                values[index] = GetValue(index);

            return count;
        }

        public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken) => Task.FromResult(IsDBNull(ordinal));

        public override TValue GetFieldValue<TValue>(int ordinal)
        {
            object value = GetValue(ordinal);
            if (typeof(TValue) == typeof(DateTimeOffset) && value is DateTime utc)
                return (TValue)(object)new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));

            return (TValue)value;
        }

        public override Task<TValue> GetFieldValueAsync<TValue>(int ordinal, CancellationToken cancellationToken) => Task.FromResult(GetFieldValue<TValue>(ordinal));

        public override IEnumerator GetEnumerator() => Array.Empty<object>().GetEnumerator();
    }

    private sealed record UnionBranch(string RewrittenText, OwnColumn[] Columns, Func<OwnRows, bool>? IsEmpty);
}
