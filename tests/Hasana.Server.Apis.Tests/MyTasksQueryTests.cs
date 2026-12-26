using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What My Tasks asks of the database, and what it answers from the tasks it found.</summary>
public sealed class MyTasksQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    /// <summary>What a query says that looks for the tasks closed lately among all.</summary>
    private const string CLOSED_LATELY = "closed_at >= ";

    /// <summary>A column of a task that only a query of whole tasks reads.</summary>
    private const string DESCRIPTION = ".description,";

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
