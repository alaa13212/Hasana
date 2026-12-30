using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of Rules with the cast; no Rule runs until the test lets it.</summary>
public abstract class RuleTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected RuleCast Rules { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Cast = await StartAsync(postgres);
        Rules = new RuleCast(Cast);
    }

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Lets the time to undo a removal pass and runs the jobs of <typeparamref name="TExpiry" />, which end it.</summary>
    private protected async Task ExpireAsync<TExpiry>() where TExpiry : notnull
    {
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        using DueJobs due = new(Cast.Workspace.Server, JobRunner<TExpiry>.Type);
        await due.RunUntilAsync(async () => !await db.Jobs.AnyAsync(job => job.Type == typeof(TExpiry).FullName, Ct), "The time to undo the removal did not end");
    }

    /// <summary>Starts the cast on a server.</summary>
    private protected virtual Task<ArtTeamCast> StartAsync(PostgresContainer container) => ArtTeamCast.StartAsync(container);
}
