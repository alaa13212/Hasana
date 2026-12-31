using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What My Tasks and the Overview of a project ask of the database, and what My Tasks answers from the tasks it found.</summary>
public sealed class MyTasksQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    /// <summary>What a query says that looks for the tasks closed lately among all.</summary>
    private const string CLOSED_LATELY = "closed_at >= ";

    /// <summary>A column of a task that only a query of whole tasks reads.</summary>
    private const string DESCRIPTION = ".description,";

    /// <summary>What a query says that asks which tasks a person may read, whom following a task lets read it.</summary>
    private const string MAY_READ = "FROM task_followers AS ";

    /// <summary>The query of the person's tasks and that of the places they keep them in.</summary>
    private const int SEARCHES = 2;

    [Fact]
    public async Task Opening_My_Tasks_looks_for_the_persons_tasks_once_with_and_without_a_filter()
    {
        (TestWorkspace.Member mona, _, long project) = await StartProjectAsync();
        await mona.QuickAddOwnAsync(project, "Sketch");

        await Queries.OfAsync(() => OpenAsync(mona, null));
        int searches = Queries.OfText(CLOSED_LATELY);
        await Queries.OfAsync(() => OpenAsync(mona, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));

        Assert.Equal((SEARCHES, SEARCHES), (searches, Queries.OfText(CLOSED_LATELY)));
    }

    [Fact]
    public async Task Whether_the_person_may_read_a_task_is_asked_only_of_those_they_owe_an_answer_on_that_are_not_theirs()
    {
        (TestWorkspace.Member mona, TestWorkspace.Member omar, long project) = await StartProjectAsync();
        long own = await omar.QuickAddOwnAsync(project, "Sketch");

        await Queries.OfAsync(() => OpenAsync(omar, null));
        int ofOwn = Queries.OfText(MAY_READ);
        long owed = await mona.QuickAddOwnAsync(project, "Colours");
        await mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = owed, Question = "Which?", DeciderId = omar.Id }, Ct);
        MyTasks mine = null!;
        await Queries.OfAsync(async () => mine = await OpenAsync(omar, null));

        Assert.Equal((0, 1), (ofOwn, Queries.OfText(MAY_READ)));
        Assert.Equal([own, owed], Ids(mine).Order());
    }

    [Fact]
    public async Task A_longer_list_of_tasks_with_something_expected_takes_no_more_queries()
    {
        (TestWorkspace.Member mona, _, long project) = await StartProjectAsync();
        await AddExpectingAsync();
        (int OfProject, int OfMyTasks) one = await CountAsync();
        for (int added = 0; added < 4; added++)
            await AddExpectingAsync();

        Assert.Equal(one, await CountAsync());

        async Task AddExpectingAsync()
        {
            long task = await mona.QuickAddOwnAsync(project, "Sketch");
            await Workspace.Server.Api<IExpectedDeliverableService>(mona.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = task, Name = "Hero" }, Ct);
        }

        async Task<(int OfProject, int OfMyTasks)> CountAsync() =>
            (await Queries.OfAsync(() => mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)), await Queries.OfAsync(() => OpenAsync(mona, null)));
    }

    [Fact]
    public async Task The_Overview_of_a_project_does_not_ask_again_which_of_its_tasks_the_reader_may_read()
    {
        (TestWorkspace.Member mona, TestWorkspace.Member omar, long project) = await StartProjectAsync();
        await mona.QuickAddOwnAsync(project, "Sketch");

        await Queries.OfAsync(() => Workspace.Server.Api<IProjectOverviewService>(omar.Browser).GetOverviewAsync(project, Ct));

        Assert.Equal(0, Queries.OfText(MAY_READ));
    }

    [Fact]
    public async Task Dragging_a_task_reads_no_whole_task()
    {
        (TestWorkspace.Member mona, _, long project) = await StartProjectAsync();
        long first = await mona.QuickAddOwnAsync(project, "First");
        long second = await mona.QuickAddOwnAsync(project, "Second");
        Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await Queries.OfAsync(() => Work(mona).MoveAsync(new MoveMyTaskForm { TaskId = first, BeforeTaskId = second }, Ct));

        Assert.Equal(0, Queries.OfText(DESCRIPTION));
        Assert.Equal([first, second], Ids(await OpenAsync(mona, null)));
    }

    [Fact]
    public async Task A_page_runs_on_from_ones_move_through_what_waits_to_the_completed_last_closed_first()
    {
        (TestWorkspace.Member mona, TestWorkspace.Member omar, long project) = await StartProjectAsync();
        long open = await AddAsync("Open");
        long waiting = await AddAsync("Waiting");
        long closedFirst = await AddAsync("Closed first");
        long closedLast = await AddAsync("Closed last");
        await mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = waiting, Question = "Which?", DeciderId = omar.Id }, Ct);
        foreach (long task in new[] { closedFirst, closedLast })
        {
            Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
            await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        }

        Assert.Equal([open, waiting, closedLast, closedFirst], Ids(await OpenAsync(mona, null)));
        Assert.Equal([waiting, closedLast], Ids(await Work(mona).GetMyTasksAsync(new MyTasksQuery { Offset = 1, Count = 2 }, Ct)));

        Task<long> AddAsync(string name) => mona.QuickAddOwnAsync(project, name);
    }

    private static long[] Ids(MyTasks mine) => mine.YourMove.Concat(mine.WaitingOnOthers).Concat(mine.CompletedThisWeek).Select(row => row.Task.Id).ToArray();

    /// <summary>A project of the team of Mona and Omar.</summary>
    private async Task<(TestWorkspace.Member Mona, TestWorkspace.Member Omar, long ProjectId)> StartProjectAsync()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member omar = await Workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        return (mona, omar, await mona.CreateProjectAsync("Spring release", art));
    }

    private IMyWorkService Work(TestWorkspace.Member member) => Workspace.Server.Api<IMyWorkService>(member.Browser);

    private Task<MyTasks> OpenAsync(TestWorkspace.Member member, FilterGroup? where) => Work(member).GetMyTasksAsync(new MyTasksQuery { Where = where }, Ct);
}
