using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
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

    /// <summary>The tables that hold rows no context adds, which are therefore never noted.</summary>
    private static readonly HashSet<string> UNNOTED_TABLES = ["agent_authorization_codes", "data_protection_keys", "dependencies", "goal_values", "invites", "my_task_sections", "opened_reports", "seen_groups", "used_sums", "wrong_password_counts"];

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<long, bool>> _ids = new();

    private long[] IdsIn(string table) => _ids.TryGetValue(table, out ConcurrentDictionary<long, bool>? ids) ? [.. ids.Keys] : [];

    /// <summary>Counts the row of <paramref name="table" /> with this id among the test's own.</summary>
    public void Add(string table, long id) => _ids.GetOrAdd(table, _ => new ConcurrentDictionary<long, bool>()).TryAdd(id, true);

    /// <summary>Has what runs from now on in this flow read only the test's own rows in <paramref name="tables" />, or in every table when there are none.</summary>
    public static void ReadAlone(params string[] tables) => READ_ALONE.Value = tables.ToHashSet();

    /// <summary>Notes the rows that contexts add for <paramref name="test" />, or for the calling test when it is null.</summary>
    internal sealed class Noting(CallingTest? test) : SaveChangesInterceptor
    {
        private readonly ConcurrentDictionary<DbContext, List<EntityEntry>> _adding = new();

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Remember(eventData.Context!);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Remember(eventData.Context!);
            return ValueTask.FromResult(result);
        }

        public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
        {
            Note(eventData.Context!);
            return result;
        }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Note(eventData.Context!);
            return ValueTask.FromResult(result);
        }

        public override void SaveChangesFailed(DbContextErrorEventData eventData) => _adding.TryRemove(eventData.Context!, out _);

        public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            _adding.TryRemove(eventData.Context!, out _);
            return Task.CompletedTask;
        }

        private void Remember(DbContext db)
        {
            if ((test ?? CallingTest.Current) is not null)
                _adding[db] = [.. db.ChangeTracker.Entries().Where(entry => entry.State == EntityState.Added)];
        }

        private void Note(DbContext db)
        {
            if (!_adding.TryRemove(db, out List<EntityEntry>? added) || (test ?? CallingTest.Current) is not { } owner)
                return;

            foreach (EntityEntry entry in added)
            {
                if (entry.Metadata.GetTableName() is { } table && IdOf(entry.Metadata) is { } id)
                    owner.Rows.Add(table, (long)entry.Property(id).CurrentValue!);
            }
        }

        private static string? IdOf(IReadOnlyEntityType type) =>
            type.FindPrimaryKey() is { Properties: [{ Name: "Id" } id] } && id.ClrType == typeof(long) ? id.Name : null;
    }

    /// <summary>Narrows the statements of a flow that reads alone to the calling test's rows, and every statement on <paramref name="always" /> to those of <paramref name="only" />.</summary>
    internal sealed partial class Narrowing(CallingTest? only = null, params string[] always) : DbCommandInterceptor
    {
        private static readonly ConcurrentDictionary<IModel, HashSet<string>> TABLES = new();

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
            if ((only is null ? READ_ALONE.Value : always.ToHashSet()) is not { } alone || (only ?? CallingTest.Current) is not { } test || eventData.Context is not { } db)
                return;

            HashSet<string> withIds = TABLES.GetOrAdd(db.Model, TablesWithIds);
            HashSet<string> read = [];
            string text = command.CommandText;
            if (ChangedTable().Match(text) is { Success: true } changed && IsNarrowed(changed) && ConditionStart(text) is { } start)
                text = $"{text[..start]}{changed.Groups["alias"].Value}.id = ANY(@own_{changed.Groups["table"].Value}) AND {text[start..]}";

            command.CommandText = ReadTables().Replace(text, match => IsNarrowed(match) ? OwnOf(match) : match.Value);
            foreach (string table in read)
                command.Parameters.Add(new NpgsqlParameter<long[]>($"own_{table}", test.Rows.IdsIn(table)));

            bool IsNarrowed(Match match)
            {
                string table = match.Groups["table"].Value;
                if (!withIds.Contains(table) || alone.Count > 0 && !alone.Contains(table))
                    return false;

                read.Add(table);
                return true;
            }
        }

        /// <summary>The test's own rows of the table that <paramref name="match" /> reads, under the name the statement gives it.</summary>
        private static string OwnOf(Match match)
        {
            string table = match.Groups["table"].Value;
            string alias = match.Groups["alias"].Success ? match.Groups["alias"].Value : table;
            return $"{match.Groups["start"].Value}(SELECT * FROM {table} WHERE id = ANY(@own_{table})) AS {alias}";
        }

        /// <summary>Where the condition of the statement itself starts, past those of the queries inside it; null without one.</summary>
        private static int? ConditionStart(string statement)
        {
            const string WHERE = "WHERE ";
            int depth = 0;
            for (int at = 0; at < statement.Length; at++)
            {
                if (statement[at] == '(')
                    depth++;
                else if (statement[at] == ')')
                    depth--;
                else if (depth == 0 && string.CompareOrdinal(statement, at, WHERE, 0, WHERE.Length) == 0)
                    return at + WHERE.Length;
            }

            return null;
        }

        private static HashSet<string> TablesWithIds(IModel model) => model.GetEntityTypes()
            .Where(type => type.FindPrimaryKey() is { Properties: [{ Name: "Id" } id] } && id.ClrType == typeof(long))
            .Select(type => type.GetTableName()!).Where(table => !UNNOTED_TABLES.Contains(table)).ToHashSet();

        [GeneratedRegex(@"(?<start>(?<!DELETE )\bFROM\s+|\bJOIN\s+)(?<table>[a-z_]+)\b(?!\s*\()(?:\s+(?:AS\s+)?(?<alias>[a-z]\w*))?")]
        private static partial Regex ReadTables();

        [GeneratedRegex(@"^(?:DELETE FROM|UPDATE) (?<table>[a-z_]+) AS (?<alias>\w+)\s")]
        private static partial Regex ChangedTable();
    }
}
