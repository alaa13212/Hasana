using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Fails the commit of each transaction that ran a query holding <paramref name="words" />.</summary>
internal sealed class FailingCommits(string words) : DbCommandInterceptor, IDbTransactionInterceptor
{
    private DbTransaction? _doomed;

    /// <summary>Whether the commits it fails are made all the same.</summary>
    public bool IsMade { get; init; }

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
        if (!IsMade)
            FailDoomed(transaction);

        return ValueTask.FromResult(result);
    }

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        FailDoomed(transaction);
        return Task.CompletedTask;
    }

    /// <summary>Fails <paramref name="transaction" /> when it is doomed, once: the driver may use the same object for a later transaction.</summary>
    private void FailDoomed(DbTransaction transaction)
    {
        if (transaction != _doomed)
            return;

        _doomed = null;
        Count++;
        throw new NpgsqlException("The test fails this commit");
    }
}
