using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Adding a task with its assignee and Due date in one step.</summary>
public sealed class NewTaskReachTests(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    private static readonly DateOnly DUE = new(2031, 3, 4);

    [Fact]
    public async Task A_lead_adds_a_dated_task_for_anyone_or_nobody_of_the_team_in_one_step()
    {
        TaskDetail given = await AddAsync(Cast.Lina, new QuickAddForm { AssigneeId = Cast.Huda.Id, DueDate = DUE });
        TaskDetail free = await AddAsync(Cast.Lina, new QuickAddForm { DueDate = DUE });

        Assert.Equal((Cast.Huda.Id, DUE, DUE), (given.Assignee?.Id, given.DueDate, given.OriginalDueDate));
        Assert.Contains(given.Followers, follower => follower.Id == Cast.Huda.Id);
        Assert.Null(free.Assignee);
        Assert.Equal(DUE, free.DueDate);
    }

    [Fact]
    public async Task A_member_dates_only_a_task_of_their_own()
    {
        TaskDetail own = await AddAsync(Cast.Mona, new QuickAddForm { AssigneeId = Cast.Mona.Id, DueDate = DUE });
        TaskDetail given = await AddAsync(Cast.Mona, new QuickAddForm { AssigneeId = Cast.Huda.Id });

        Assert.Equal((Cast.Mona.Id, DUE), (own.Assignee?.Id, own.DueDate));
        Assert.Equal((Cast.Huda.Id, null), (given.Assignee?.Id, given.DueDate));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => AddAsync(Cast.Mona, new QuickAddForm { AssigneeId = Cast.Huda.Id, DueDate = DUE }));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => AddAsync(Cast.Mona, new QuickAddForm { DueDate = DUE }));
    }

    [Fact]
    public async Task Someone_outside_the_team_is_no_assignee_and_adds_nothing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotInTeam, () => AddAsync(Cast.Lina, new QuickAddForm { AssigneeId = Cast.Omar.Id }));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AddAsync(Cast.Omar, new QuickAddForm { AssigneeId = Cast.Omar.Id }));
    }

    [Fact]
    public async Task The_reach_is_what_adding_accepts()
    {
        NewTaskReach lead = await ReachOfAsync(Cast.Lina);
        NewTaskReach member = await ReachOfAsync(Cast.Mona);

        Assert.Equal(["Huda Karim", "Lina Haddad", "Mona Al-Saud"], lead.People.Select(person => person.Name));
        Assert.True(lead.CanDateAny);
        Assert.Equal(lead.People, member.People);
        Assert.False(member.CanDateAny);
        Assert.Empty((await ReachOfAsync(Cast.Omar)).People);
        Assert.Empty((await Cast.Lina.Tasks.GetNewTaskReachAsync(TestWorkspace.UNKNOWN_ID, Ct)).People);
    }

    private Task<NewTaskReach> ReachOfAsync(TestWorkspace.Member member) => member.Tasks.GetNewTaskReachAsync(Cast.ProjectId, Ct);

    /// <summary>Has <paramref name="maker" /> add a task named "Ink" to the project with the assignee and Due date of <paramref name="form" />.</summary>
    private async Task<TaskDetail> AddAsync(TestWorkspace.Member maker, QuickAddForm form)
    {
        (form.ProjectId, form.Name) = (Cast.ProjectId, "Ink");
        return await maker.Tasks.GetTaskAsync(await maker.QuickAddAsync(form), Ct);
    }
}
