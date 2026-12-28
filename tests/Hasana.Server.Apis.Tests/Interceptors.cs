using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Shows each statement the server sends, and each commit, to the interceptors of the test it is sent for.</summary>
internal sealed class Interceptors : DbCommandInterceptor, IDbTransactionInterceptor
{
    private static IEnumerable<DbCommandInterceptor> Current => CallingTest.Current?.Interceptors ?? Enumerable.Empty<DbCommandInterceptor>();

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        foreach (DbCommandInterceptor interceptor in Current)
            result = await interceptor.ReaderExecutingAsync(command, eventData, result, cancellationToken);

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        foreach (DbCommandInterceptor interceptor in Current)
            result = await interceptor.NonQueryExecutingAsync(command, eventData, result, cancellationToken);

        return result;
    }

    public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        foreach (IDbTransactionInterceptor interceptor in Current.OfType<IDbTransactionInterceptor>())
            result = await interceptor.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);

        return result;
    }

    public async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        foreach (IDbTransactionInterceptor interceptor in Current.OfType<IDbTransactionInterceptor>())
            await interceptor.TransactionCommittedAsync(transaction, eventData, cancellationToken);
    }

    public override async Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        foreach (DbCommandInterceptor interceptor in Current)
            await interceptor.CommandFailedAsync(command, eventData, cancellationToken);
    }

    public override async Task CommandCanceledAsync(DbCommand command, CommandEndEventData eventData, CancellationToken cancellationToken = default)
    {
        foreach (DbCommandInterceptor interceptor in Current)
            await interceptor.CommandCanceledAsync(command, eventData, cancellationToken);
    }
}
