using Hasana.Application.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Tests that each start on a <see cref="WorkloadCast" /> of their own.</summary>
public abstract class WorkloadTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected WorkloadCast Cast { get; private set; } = null!;

    public virtual async ValueTask InitializeAsync() => Cast = await WorkloadCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Has the maker of <paramref name="work" />, Lina unless it names another, add it and assign it to <paramref name="assignee" />, and returns its id.</summary>
    private protected async Task<long> TaskOfAsync(TestWorkspace.Member assignee, Work work)
    {
        TestWorkspace.Member maker = work.By ?? Cast.Lead;
        long task = await maker.QuickAddAsync(work.Project ?? Cast.SpringId, work.Name);
        await maker.AssignAsync(task, assignee.Id);
        await maker.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = task, Due = new DateUpdate(work.Due), Start = work.Start is { } start ? new DateUpdate(start) : null }, Ct);
        return task;
    }

    /// <summary>
    ///     Has the maker of <paramref name="work" />, Lina unless it names another, add it and send it to the Intake of <paramref name="teamId" />, then has
    ///     Lina give it its Due date, and returns its id.
    /// </summary>
    private protected async Task<long> IntakeTaskOfAsync(long teamId, Work work)
    {
        TestWorkspace.Member maker = work.By ?? Cast.Lead;
        long task = await maker.QuickAddAsync(work.Project ?? Cast.SpringId, work.Name);
        await maker.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = teamId }, Ct);
        await Cast.Lead.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, work.Due), Ct);
        return task;
    }

    /// <summary>A task to add: its name and dates, in the Spring release project unless it names another.</summary>
    private protected sealed record Work(string Name, DateOnly Due, DateOnly? Start = null, long? Project = null, TestWorkspace.Member? By = null);
}
