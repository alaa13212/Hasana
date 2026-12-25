namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of what an action of a Rule does with the cast on a server that runs every background worker.</summary>
public abstract class RuleActionTestsBase(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    /// <summary>Has Mona add a task to the project and lets the Rules run.</summary>
    private protected async Task<long> AddAsync(string name)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);
        await Rules.RunAsync();
        return task;
    }

    /// <inheritdoc />
    private protected override Task<ArtTeamCast> StartAsync(PostgresContainer container) => ArtTeamCast.StartWithWorkersAsync(container);
}
