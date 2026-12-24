using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Waiting on others Widget lists: a person's waiting tasks, on whom they wait and since when.</summary>
public sealed class WaitingTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lead = null!;
    private long _art;
    private long _project;

    private DateTimeOffset Now => _workspace.Server.Clock.GetUtcNow();

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Waiting_tasks_are_listed_longest_waiting_first_with_whom_they_wait_on_and_since_when()
    {
        long decided = await _mona.QuickAddOwnAsync(_project, "Palette");
        long reviewed = await _mona.QuickAddOwnAsync(_project, "Sketch");
        long asked = await _sara.QuickAddAsync(_project, "Poster");
        await _sara.AssignTeamAsync(asked, _art);
        await _mona.QuickAddOwnAsync(_project, "My move");
        long done = await _mona.QuickAddOwnAsync(_project, "Finished");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        DateTimeOffset reviewAt = Step();
        await _mona.RequestApprovalAsync(reviewed, _sara);
        DateTimeOffset questionAt = Step();
        await _workspace.Server.Api<IIntakeService>(_lead.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = asked, Question = "Which size?" }, Ct);
        Step();
        await _lead.AssignAsync(asked, _mona.Id);
        DateTimeOffset decisionAt = Step();
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which?", DeciderId = _lead.Id }, Ct);
        Step();

        WaitingTasks waiting = await ReadAsync(_mona, 10);

        Assert.Equal(3, waiting.TotalCount);
        Assert.Equal([(reviewed, reviewAt, "Sara Nasser"), (asked, questionAt, "Sara Nasser"), (decided, decisionAt, "Tariq Mansour")],
            waiting.Tasks.Select(task => (task.Row.Task.Id, task.Since, Assert.Single(task.Row.WaitsOn).Name)));
        Assert.All(waiting.Tasks, task => Assert.Equal((true, "Spring release"), (task.Row.IsAssigned, task.Row.ProjectName)));
        Assert.Empty((await ReadAsync(_sara, 10)).Tasks);
        SearchResults rest = await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Where = ReadyFilters.WaitingOnOthers() }, Ct);
        Assert.Equal(new[] { decided, reviewed, asked }.Order(), rest.Tasks.Items.Select(task => task.Id).Order());
    }

    [Fact]
    public async Task Only_as_many_as_asked_for_are_listed_and_all_are_counted()
    {
        long first = await _mona.QuickAddOwnAsync(_project, "Sketch");
        long second = await _mona.QuickAddOwnAsync(_project, "Palette");
        Step();
        await _mona.RequestApprovalAsync(second, _sara);
        Step();
        await _mona.RequestApprovalAsync(first, _sara);

        WaitingTasks waiting = await ReadAsync(_mona, 1);

        Assert.Equal((2, second), (waiting.TotalCount, Assert.Single(waiting.Tasks).Row.Task.Id));
    }

    [Fact]
    public async Task A_blocked_task_waits_since_it_was_linked_or_its_blocking_task_was_last_reopened()
    {
        long blocked = await _mona.QuickAddOwnAsync(_project, "Print");
        long blocking = await _sara.QuickAddOwnAsync(_project, "Proof");
        DateTimeOffset linkedAt = Step();
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking }, Ct);
        WaitingTask linked = Assert.Single((await ReadAsync(_mona, 10)).Tasks);

        Step();
        await SetStatusAsync(blocking, WorkStatus.Done);
        Assert.Empty((await ReadAsync(_mona, 10)).Tasks);
        DateTimeOffset reopenedAt = Step();
        await SetStatusAsync(blocking, WorkStatus.ToDo);
        Step();
        await SetStatusAsync(blocking, WorkStatus.InProgress);
        WaitingTask reopened = Assert.Single((await ReadAsync(_mona, 10)).Tasks);

        Assert.Equal((linkedAt, "Proof"), (linked.Since, Assert.Single(linked.Row.WaitsOn).Name));
        Assert.Equal(reopenedAt, reopened.Since);
    }

    [Fact]
    public async Task A_blocked_task_completed_anyway_and_reopened_waits_since_it_was_reopened()
    {
        long blocked = await _mona.QuickAddOwnAsync(_project, "Print");
        long blocking = await _sara.QuickAddOwnAsync(_project, "Proof");
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking }, Ct);
        Step();
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocked, Status = WorkStatus.Done }, Ct);
        DateTimeOffset reopenedAt = Step();
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocked, Status = WorkStatus.ToDo }, Ct);
        Step();

        Assert.Equal(reopenedAt, Assert.Single((await ReadAsync(_mona, 10)).Tasks).Since);
    }

    /// <summary>Moves the clock on by an hour and returns the time it then shows.</summary>
    private DateTimeOffset Step()
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        return Now;
    }

    private Task SetStatusAsync(long taskId, WorkStatus status) => _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private Task<WaitingTasks> ReadAsync(TestWorkspace.Member member, int count) =>
        _workspace.Server.Api<IMyWorkService>(member.Browser).GetWaitingTasksAsync(new WaitingTasksQuery { Count = count }, Ct);
}
