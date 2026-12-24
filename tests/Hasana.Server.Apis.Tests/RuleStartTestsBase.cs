using Hasana.Application.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of what sets off a project's Rules on the cast with one task, Sketch, and no Rule yet.</summary>
public abstract class RuleStartTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected RuleCast Rules { get; private set; } = null!;

    /// <summary>The id of the task Sketch.</summary>
    private protected long SketchId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Cast = await ArtTeamCast.StartAsync(postgres);
        Rules = new RuleCast(Cast);
        SketchId = await AddSketchAsync();
    }

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Has Mona add the task Sketch and answers its id.</summary>
    private protected abstract Task<long> AddSketchAsync();

    /// <summary>Has Mona make a Rule that sets the task's status.</summary>
    private protected Task<long> MakeAsync(string name, RuleTriggerForm trigger) => Rules.MakeAsync((name, trigger), RuleCast.Set(WorkStatus.InProgress));
}
