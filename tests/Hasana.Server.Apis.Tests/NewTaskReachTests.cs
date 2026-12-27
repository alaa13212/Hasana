using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Adding a task with its assignee and Due date in one step.</summary>
public sealed class NewTaskReachTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly DUE = new(2031, 3, 4);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StudioCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await StudioCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_lead_adds_a_dated_task_for_anyone_or_nobody_of_the_team_in_one_step()
    {
        TaskDetail given = await AddAsync(_cast.Lina, new QuickAddForm { AssigneeId = _cast.Huda.Id, DueDate = DUE });
        TaskDetail free = await AddAsync(_cast.Lina, new QuickAddForm { DueDate = DUE });

        Assert.Equal((_cast.Huda.Id, DUE, DUE), (given.Assignee?.Id, given.DueDate, given.OriginalDueDate));
        Assert.Contains(given.Followers, follower => follower.Id == _cast.Huda.Id);
        Assert.Null(free.Assignee);
        Assert.Equal(DUE, free.DueDate);
    }

    [Fact]
    public async Task A_member_dates_only_a_task_of_their_own()
    {
        TaskDetail own = await AddAsync(_cast.Mona, new QuickAddForm { AssigneeId = _cast.Mona.Id, DueDate = DUE });
        TaskDetail given = await AddAsync(_cast.Mona, new QuickAddForm { AssigneeId = _cast.Huda.Id });

        Assert.Equal((_cast.Mona.Id, DUE), (own.Assignee?.Id, own.DueDate));
        Assert.Equal((_cast.Huda.Id, null), (given.Assignee?.Id, given.DueDate));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => AddAsync(_cast.Mona, new QuickAddForm { AssigneeId = _cast.Huda.Id, DueDate = DUE }));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => AddAsync(_cast.Mona, new QuickAddForm { DueDate = DUE }));
    }

    [Fact]
    public async Task Someone_outside_the_team_is_no_assignee_and_adds_nothing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotInTeam, () => AddAsync(_cast.Lina, new QuickAddForm { AssigneeId = _cast.Omar.Id }));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AddAsync(_cast.Omar, new QuickAddForm { AssigneeId = _cast.Omar.Id }));
    }

    [Fact]
    public async Task The_reach_is_what_adding_accepts()
    {
        NewTaskReach lead = await ReachOfAsync(_cast.Lina);
        NewTaskReach member = await ReachOfAsync(_cast.Mona);

        Assert.Equal(["Huda Karim", "Lina Haddad", "Mona Al-Saud"], lead.People.Select(person => person.Name));
        Assert.True(lead.CanDateAny);
        Assert.Equal(lead.People, member.People);
        Assert.False(member.CanDateAny);
        Assert.Empty((await ReachOfAsync(_cast.Omar)).People);
        Assert.Empty((await _cast.Lina.Tasks.GetNewTaskReachAsync(TestWorkspace.UNKNOWN_ID, Ct)).People);
    }

    private Task<NewTaskReach> ReachOfAsync(TestWorkspace.Member member) => member.Tasks.GetNewTaskReachAsync(_cast.ProjectId, Ct);

    /// <summary>Has <paramref name="maker" /> add a task named "Ink" to the project with the assignee and Due date of <paramref name="form" />.</summary>
    private async Task<TaskDetail> AddAsync(TestWorkspace.Member maker, QuickAddForm form)
    {
        (form.ProjectId, form.Name) = (_cast.ProjectId, "Ink");
        return await maker.Tasks.GetTaskAsync(await maker.QuickAddAsync(form), Ct);
    }
}
