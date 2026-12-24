using System.Data.Common;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Counts the queries a server sends its database, leaving out its writes.</summary>
internal sealed class QueryCount : DbCommandInterceptor
{
    private int _count;

    /// <summary>Starts a workspace whose server has its queries counted, without background jobs that would add their own.</summary>
    public Task<TestWorkspace> StartWorkspaceAsync(PostgresContainer postgres) => TestWorkspace.StartAsync(postgres, builder =>
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(this)));
    });

    /// <summary>How many queries <paramref name="call" /> sends.</summary>
    public async Task<int> OfAsync(Func<Task> call)
    {
        Interlocked.Exchange(ref _count, 0);
        await call();
        return Volatile.Read(ref _count);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (eventData.CommandSource != CommandSource.SaveChanges)
            Interlocked.Increment(ref _count);

        return ValueTask.FromResult(result);
    }
}
