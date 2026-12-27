using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Fails the commit of each transaction that ran a query holding <paramref name="words" />.</summary>
internal sealed class FailingCommits(string words) : DbCommandInterceptor, IDbTransactionInterceptor
{
    private DbTransaction? _doomed;

    /// <summary>How many commits it failed.</summary>
    public int Count { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains(words, StringComparison.Ordinal))
            _doomed = command.Transaction;

        return ValueTask.FromResult(result);
    }

    public ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (transaction != _doomed)
            return ValueTask.FromResult(result);

        Count++;
        throw new NpgsqlException("The test fails this commit");
    }
}
