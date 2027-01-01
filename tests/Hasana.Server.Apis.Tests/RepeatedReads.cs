using System.Collections;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The answers PostgreSQL gave one test, each given again while no table it came from has been written since: a fifth of all queries of the tests ask again what nothing changed, such
///     as the team tree, which every request reads.
/// </summary>
internal sealed partial class RepeatedReads
{
    /// <summary>Stands among the tables of every statement for all of them, as a deleted row takes rows of other tables with it.</summary>
    private const string EVERY_TABLE = "*";

    /// <summary>What the names of parameters start with that only change when a row is added, which is a write of its own.</summary>
    private const string OWN_PARAMETER = "own_";

    private const int MAX_CACHED_STATEMENTS = 32768;

    private static readonly ConcurrentDictionary<string, Statement> STATEMENTS = new();

    private static readonly Lazy<HashSet<string>> TABLES = new(() =>
    {
        using HasanaDbContext db = TestDatabase.Open(string.Empty);
        return db.Model.GetEntityTypes().Select(type => type.GetTableName()).OfType<string>().ToHashSet();
    });

    /// <summary>The tables that code wrote which works for no test.</summary>
    private static readonly ConcurrentDictionary<string, byte> WRITTEN_FOR_NO_TEST = new();

    /// <summary>How often code that works for no test has written.</summary>
    private static long _writesForNoTest;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, long> _writes = new();
    private readonly Dictionary<DbTransaction, HashSet<string>> _unfinished = new();
    private readonly Dictionary<(Statement Statement, string Text, string Asked), Answer> _answers = new();

    /// <summary>Whether another program may write the rows of the test, so that every read asks PostgreSQL.</summary>
    public bool IsOff { get; set; }

    /// <summary>Whether the test, or code that works for none, may have put rows in <paramref name="table" />.</summary>
    public bool HasAdded(string table)
    {
        if (IsOff || WRITTEN_FOR_NO_TEST.ContainsKey(table))
            return true;

        lock (_gate)
            return _writes.ContainsKey(table);
    }

    /// <summary>Forgets every answer that came from <paramref name="table" />.</summary>
    public void Forget(string table)
    {
        lock (_gate)
            Count(table);
    }

    private void Write(Statement statement, DbTransaction? transaction)
    {
        lock (_gate)
        {
            foreach (string table in statement.Written)
                Count(table);

            if (transaction is null)
                return;

            if (!_unfinished.TryGetValue(transaction, out HashSet<string>? tables))
                _unfinished[transaction] = tables = [];

            tables.UnionWith(statement.Written);
        }
    }

    private void Finish(DbTransaction transaction)
    {
        lock (_gate)
        {
            if (!_unfinished.Remove(transaction, out HashSet<string>? tables))
                return;

            foreach (string table in tables)
                Count(table);
        }
    }

    /// <summary>The answer to <paramref name="question" /> if it still holds, and otherwise what its tables stand at; neither while a transaction that wrote one of them goes on.</summary>
    private (RowsRead? Rows, long? Version) Find((Statement Statement, string Text, string Asked) question)
    {
        lock (_gate)
        {
            if (VersionOf(question.Statement) is not { } version)
                return (null, null);

            return _answers.TryGetValue(question, out Answer? known) && known.Version == version ? (known.Rows, version) : (null, version);
        }
    }

    private void Keep(Question question, RowsRead rows)
    {
        lock (_gate)
        {
            if (VersionOf(question.Statement) == question.Version)
                _answers[(question.Statement, question.Text, question.Asked)] = new Answer(question.Version, rows);
        }
    }

    /// <summary>How often the tables of <paramref name="statement" /> have been written, a number that only grows; null while a transaction that wrote one of them goes on.</summary>
    private long? VersionOf(Statement statement)
    {
        foreach (HashSet<string> tables in _unfinished.Values)
        {
            if (tables.Contains(EVERY_TABLE) || tables.Overlaps(statement.Read))
                return null;
        }

        long version = Interlocked.Read(ref _writesForNoTest) + _writes.GetValueOrDefault(EVERY_TABLE);
        foreach (string table in statement.Read)
            version += _writes.GetValueOrDefault(table);

        return version;
    }

    private void Count(string table) => _writes[table] = _writes.GetValueOrDefault(table) + 1;

    private sealed record Answer(long Version, RowsRead Rows);

    /// <summary>Answers the repeated reads of <paramref name="only" />, or of the calling test when it is null, and notes its writes.</summary>
    internal sealed class Answering(CallingTest? only) : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private static readonly ConditionalWeakTable<DbCommand, Question> ASKED = new();

        private CallingTest? Test => only ?? CallingTest.Current;

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) => Answer(command, result);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Answer(command, result));

        public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
        {
            NoteWrite(command);
            if (TakeQuestion(command, result) is not { } question)
                return result;

            RowsRead rows = RowsRead.Of(result);
            while (result.Read())
                rows.Add(result);

            result.Dispose();
            question.Reads.Keep(question, rows);
            return new RowsReader(rows);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            NoteWrite(command);
            return TakeQuestion(command, result) is { } question ? KeepAsync(question, result, cancellationToken) : ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            NoteWrite(command);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            NoteWrite(command);
            return ValueTask.FromResult(result);
        }

        public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
        {
            NoteWrite(command);
            return result;
        }

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            NoteWrite(command);
            return ValueTask.FromResult(result);
        }

        public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Finish(transaction);

        public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Finish(transaction);
            return Task.CompletedTask;
        }

        public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Finish(transaction);

        public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Finish(transaction);
            return Task.CompletedTask;
        }

        /// <remarks>Npgsql uses a command again for another statement, so what one that failed or was cancelled asked is forgotten first.</remarks>
        private InterceptionResult<DbDataReader> Answer(DbCommand command, InterceptionResult<DbDataReader> result)
        {
            ASKED.Remove(command);
            if (result.HasResult)
                return result;

            Statement statement = Statement.Of(command.CommandText);
            NoteWrite(command);
            if (!statement.IsRepeatable || Test is not { Rows: { IsReadingAll: false, Reads: { IsOff: false } reads }, Interceptors.IsEmpty: true }
                                        || command.Transaction is { IsolationLevel: not IsolationLevel.ReadCommitted } || AskedOf(command) is not { } asked)
                return result;

            (RowsRead? rows, long? version) = reads.Find((statement, command.CommandText, asked));
            if (rows is not null)
                return InterceptionResult<DbDataReader>.SuppressWithResult(new RowsReader(rows));

            if (version is { } current)
                ASKED.AddOrUpdate(command, new Question(reads, statement, command.CommandText, asked, current));

            return result;
        }

        /// <summary>Counts what <paramref name="command" /> writes, both before and after it runs, as another request may read between the two.</summary>
        private void NoteWrite(DbCommand command)
        {
            Statement statement = Statement.Of(command.CommandText);
            if (statement.Written.Length == 0)
                return;

            if (Test is { } test)
                test.Rows.Reads.Write(statement, command.Transaction);
            else
            {
                foreach (string table in statement.Written)
                    WRITTEN_FOR_NO_TEST.TryAdd(table, 0);

                Interlocked.Increment(ref _writesForNoTest);
            }
        }

        private void Finish(DbTransaction transaction)
        {
            if (Test is { } test)
                test.Rows.Reads.Finish(transaction);
            else
                Interlocked.Increment(ref _writesForNoTest);
        }

        private static async ValueTask<DbDataReader> KeepAsync(Question question, DbDataReader result, CancellationToken cancellationToken)
        {
            RowsRead rows = RowsRead.Of(result);
            while (await result.ReadAsync(cancellationToken))
                rows.Add(result);

            await result.DisposeAsync();
            question.Reads.Keep(question, rows);
            return new RowsReader(rows);
        }

        private static Question? TakeQuestion(DbCommand command, DbDataReader result)
        {
            if (!ASKED.TryGetValue(command, out Question? question))
                return null;

            ASKED.Remove(command);
            if (RowsRead.CanHold(result))
                return question;

            question.Statement.IsRepeatable = false;
            return null;
        }

        /// <summary>The values <paramref name="command" /> asks with; null when they cannot be compared.</summary>
        private static string? AskedOf(DbCommand command)
        {
            StringBuilder asked = new();
            foreach (DbParameter parameter in command.Parameters)
            {
                if (parameter.ParameterName.StartsWith(OWN_PARAMETER, StringComparison.Ordinal))
                    continue;

                asked.Append('\u001f');
                switch (parameter.Value)
                {
                    case null or DBNull:
                        asked.Append('\0');
                        break;
                    case byte[]:
                        return null;
                    case string text:
                        asked.Append(text);
                        break;
                    case IEnumerable values:
                        foreach (object? value in values)
                            asked.Append(TextOf(value)).Append('\u001e');

                        break;
                    default:
                        asked.Append(TextOf(parameter.Value));
                        break;
                }
            }

            return asked.ToString();
        }

        private static string TextOf(object? value) => value switch
        {
            null => "\0",
            DateTime or DateTimeOffset or DateOnly or TimeOnly => ((IFormattable)value).ToString("O", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        };
    }

    private sealed record Question(RepeatedReads Reads, Statement Statement, string Text, string Asked, long Version);

    /// <summary>The rows of one answer, each value boxed once for every time it is read.</summary>
    private sealed class RowsRead
    {
        /// <summary>The types read from a held value as from PostgreSQL itself.</summary>
        private static readonly HashSet<Type> HELD = [typeof(bool), typeof(short), typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal), typeof(string), typeof(Guid), typeof(DateTime), typeof(DateOnly), typeof(TimeOnly)];

        /// <summary>The types of lists that are held too, each handed out as a copy of its own.</summary>
        private static readonly HashSet<string> HELD_LISTS = ["integer[]", "bigint[]", "text[]", "date[]"];

        public string[] Names { get; }

        public Type[] Types { get; }

        public string[] DataTypeNames { get; }

        public List<object[]> Rows { get; } = [];

        private RowsRead(DbDataReader reader)
        {
            int fields = reader.FieldCount;
            (Names, Types, DataTypeNames) = (new string[fields], new Type[fields], new string[fields]);
            for (int field = 0; field < fields; field++)
                (Names[field], Types[field], DataTypeNames[field]) = (reader.GetName(field), reader.GetFieldType(field), reader.GetDataTypeName(field));
        }

        public static RowsRead Of(DbDataReader reader) => new(reader);

        public static bool CanHold(DbDataReader reader)
        {
            for (int field = 0; field < reader.FieldCount; field++)
            {
                if (!HELD.Contains(reader.GetFieldType(field)) && !HELD_LISTS.Contains(reader.GetDataTypeName(field)))
                    return false;
            }

            return true;
        }

        public void Add(DbDataReader reader)
        {
            object[] row = new object[Names.Length];
            reader.GetValues(row);
            Rows.Add(row);
        }
    }

    private sealed class RowsReader(RowsRead answer) : OwnRows.StubDataReaderBase
    {
        private int _row = -1;

        public override int FieldCount => answer.Names.Length;

        public override bool HasRows => answer.Rows.Count > 0;

        public override bool IsClosed => false;

        public override bool Read() => ++_row < answer.Rows.Count;

        public override string GetDataTypeName(int ordinal) => answer.DataTypeNames[ordinal];

        public override Type GetFieldType(int ordinal) => answer.Types[ordinal];

        public override string GetName(int ordinal) => answer.Names[ordinal];

        public override int GetOrdinal(string name) => Array.IndexOf(answer.Names, name);

        public override object GetValue(int ordinal) => answer.Rows[_row][ordinal] is Array list ? list.Clone() : answer.Rows[_row][ordinal];

        /// <summary>A list as a <see cref="List{T}" /> and JSON as its bytes, where EF Core asks for these.</summary>
        public override TValue GetFieldValue<TValue>(int ordinal) => answer.Rows[_row][ordinal] switch
        {
            Array list when list is not TValue => (TValue)Activator.CreateInstance(typeof(TValue), list)!,
            string json when typeof(TValue) == typeof(MemoryStream) => (TValue)(object)new MemoryStream(Encoding.UTF8.GetBytes(json)),
            _ => base.GetFieldValue<TValue>(ordinal),
        };

        /// <summary>A number as a wider one, as Npgsql reads it.</summary>
        public override long GetInt64(int ordinal) => Convert.ToInt64(GetValue(ordinal), CultureInfo.InvariantCulture);

        public override int GetInt32(int ordinal) => Convert.ToInt32(GetValue(ordinal), CultureInfo.InvariantCulture);

        public override double GetDouble(int ordinal) => Convert.ToDouble(GetValue(ordinal), CultureInfo.InvariantCulture);

        public override bool IsDBNull(int ordinal) => answer.Rows[_row][ordinal] is DBNull;
    }

    /// <summary>What a statement does with which tables.</summary>
    private sealed partial class Statement
    {
        public string[] Read { get; }

        /// <summary>The tables it writes, and <see cref="EVERY_TABLE" /> when it deletes or locks.</summary>
        public string[] Written { get; }

        /// <summary>Whether its answer is the same while its tables are, and can be held.</summary>
        public bool IsRepeatable { get; set; }

        private Statement(string text)
        {
            Written = Writes().Matches(text).Select(write => write.Groups["table"].Success ? write.Groups["table"].Value : EVERY_TABLE).Distinct().ToArray();
            Read = Names().Matches(text).Select(name => name.Groups["name"].Value).Where(TABLES.Value.Contains).Distinct().ToArray();
            IsRepeatable = Written.Length == 0 && (text.StartsWith("SELECT ", StringComparison.Ordinal) || text.StartsWith("WITH ", StringComparison.Ordinal)) && !Unrepeatable().IsMatch(text);
        }

        public static Statement Of(string text)
        {
            if (STATEMENTS.TryGetValue(text, out Statement? known))
                return known;

            Statement statement = new(text);
            if (STATEMENTS.Count < MAX_CACHED_STATEMENTS)
                STATEMENTS.TryAdd(text, statement);

            return statement;
        }

        [GeneratedRegex(@"\b(?:INSERT INTO|UPDATE|MERGE INTO) ""?(?<table>[a-z_]+)\b|\b(?:DELETE FROM|TRUNCATE|LOCK TABLE|ALTER|DROP|CREATE)\b")]
        private static partial Regex Writes();

        /// <summary>Every name in a statement, as those of the tables are among them, also where a parameter holds the test's own rows of one.</summary>
        [GeneratedRegex(@"(?:@own_|\b)(?<name>[a-z][a-z_]+)\b")]
        private static partial Regex Names();

        /// <summary>What locks, and what PostgreSQL answers from something else than its tables.</summary>
        [GeneratedRegex(@"\bFOR (?:UPDATE|NO KEY|SHARE|KEY SHARE)\b|\bpg_|\bset_config\b|\bcurrent_setting\b|\bnextval\b|\bnow\(|\brandom\(|\b\w*timestamp\(|\bCURRENT_|\bhasana_working_days\b|;\s*\S")]
        private static partial Regex Unrepeatable();
    }
}
