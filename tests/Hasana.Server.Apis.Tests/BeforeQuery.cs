using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs a change once, just before the first query that names <paramref name="words" /> after the change was set.</summary>
internal sealed class BeforeQuery(string words) : DbCommandInterceptor
{
    private Func<Task>? _change;

    /// <summary>Sets the change to run.</summary>
    public void Run(Func<Task> change) => _change = change;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains(words, StringComparison.Ordinal) && Interlocked.Exchange(ref _change, null) is { } change)
            await change();

        return result;
    }
}
