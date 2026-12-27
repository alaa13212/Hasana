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

    [Fact]
    public async Task A_subtask_and_a_created_task_take_a_person_and_a_day_by_the_same_rules()
    {
        long parentId = await Cast.Lina.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = "Poster" });
        NewSubtaskForm wanted = new() { ParentId = parentId, Name = "Ink", AssigneeId = Cast.Huda.Id, DueDate = DUE };

        TaskDetail subtask = await Cast.Lina.Tasks.GetTaskAsync(await Cast.Lina.Tasks.AddSubtaskAsync(wanted, Ct), Ct);
        TaskDetail created = await CreateAsync(Cast.Lina, new NewTaskForm { AssigneeId = Cast.Huda.Id, DueDate = DUE, IsOwnWhereAllowed = true });
        TaskDetail own = await CreateAsync(Cast.Mona, new NewTaskForm { DueDate = DUE, IsOwnWhereAllowed = true });

        Assert.All([subtask, created], task => Assert.Equal((Cast.Huda.Id, DUE), (task.Assignee?.Id, task.DueDate)));
        Assert.Equal((Cast.Mona.Id, DUE), (own.Assignee?.Id, own.DueDate));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => Cast.Mona.Tasks.AddSubtaskAsync(wanted, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => CreateAsync(Cast.Mona, new NewTaskForm { AssigneeId = Cast.Huda.Id, DueDate = DUE }));
    }

    [Fact]
    public async Task The_reach_of_a_subtask_is_that_of_its_project_for_whoever_may_change_its_parent()
    {
        long parentId = await Cast.Lina.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = "Poster" });

        NewTaskReach reach = await Cast.Mona.Tasks.GetNewSubtaskReachAsync(parentId, Ct);

        Assert.Equal(((await ReachOfAsync(Cast.Mona)).People.Count, false), (reach.People.Count, reach.CanDateAny));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Cast.Mona.Tasks.GetNewSubtaskReachAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    private async Task<TaskDetail> CreateAsync(TestWorkspace.Member maker, NewTaskForm form)
    {
        (form.ProjectId, form.Name) = (Cast.ProjectId, "Ink");
        return await maker.Tasks.GetTaskAsync(await maker.Tasks.CreateTaskAsync(form, Ct), Ct);
    }

    private Task<NewTaskReach> ReachOfAsync(TestWorkspace.Member member) => member.Tasks.GetNewTaskReachAsync(Cast.ProjectId, Ct);

    /// <summary>Has <paramref name="maker" /> add a task named "Ink" to the project with the assignee and Due date of <paramref name="form" />.</summary>
    private async Task<TaskDetail> AddAsync(TestWorkspace.Member maker, QuickAddForm form)
    {
        (form.ProjectId, form.Name) = (Cast.ProjectId, "Ink");
        return await maker.Tasks.GetTaskAsync(await maker.QuickAddAsync(form), Ct);
    }
}
