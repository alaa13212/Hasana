using Hasana.Application.Activity;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class StartDateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly REQUESTED = new(2026, 12, 20);
    private static readonly DateOnly START = new(2026, 12, 21);
    private static readonly DateOnly DUE = new(2026, 12, 28);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignTeamAsync(_task, _engineering);
        await _lina.AssignAsync(_task, _omar.Id);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_assignee_and_a_lead_set_change_and_clear_a_start_date_under_the_due_date_right_and_others_are_refused()
    {
        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _task, DueDate = DUE }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => _huda.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = START }, Ct));
        Assert.False((await _huda.Tasks.GetTaskAsync(_task, Ct)).CanEditStartDate);

        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = START }, Ct);
        TaskDetail set = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((START, true), (set.StartDate, set.CanEditStartDate));

        await _lina.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = DUE }, Ct);
        Assert.Equal(DUE, (await _omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = null }, Ct);
        Assert.Null((await _omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskDatesNotChanged, () => _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = START }, Ct));
    }

    [Fact]
    public async Task A_start_date_needs_a_due_date_and_cannot_fall_after_it()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNeedsDueDate, () => _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = START }, Ct));
        Assert.False((await _omar.Tasks.GetTaskAsync(_task, Ct)).CanEditStartDate);

        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _task, DueDate = DUE }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateAfterDueDate, () => _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = DUE.AddDays(1) }, Ct));

        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = DUE }, Ct);
        Assert.Equal(DUE, (await _omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);
    }

    [Fact]
    public async Task A_task_waiting_in_Intake_has_no_start_date_until_the_team_commits_a_due_date()
    {
        long asked = await _mona.QuickAddAsync(_project, "Rig the cape");
        await _mona.AssignTeamAsync(asked, _engineering);

        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNotInIntake, () => _lina.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = asked, Date = START }, Ct));
        await _lina.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = asked, DueDate = DUE }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNotInIntake, () => _lina.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = asked, Date = START }, Ct));
        TaskDetail inIntake = await _lina.Tasks.GetTaskAsync(asked, Ct);
        Assert.Equal((null, false), (inIntake.StartDate, inIntake.CanEditStartDate));

        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = asked, PersonId = _omar.Id, DueDate = DUE }, Ct);
        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = asked, Date = START }, Ct);
        Assert.Equal(START, (await _omar.Tasks.GetTaskAsync(asked, Ct)).StartDate);
    }

    [Fact]
    public async Task Clearing_the_due_date_clears_the_start_date_and_a_due_date_moved_before_it_moves_it_back_both_in_the_history()
    {
        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _task, DueDate = DUE }, Ct);
        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = START }, Ct);

        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _task, DueDate = START.AddDays(-2) }, Ct);
        TaskDetail moved = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((START.AddDays(-9), START.AddDays(-2), 0), (moved.StartDate, moved.DueDate, moved.ManualPushCount));

        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _task, DueDate = null }, Ct);
        Assert.Null((await _omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        IReadOnlyList<ActivityView> starts = (await Activity()).Where(entry => entry.Kind == ActivityKind.StartDateChanged).ToList();
        Assert.Equal([("2026-12-12", null), ("2026-12-21", "2026-12-12"), (null, "2026-12-21")], starts.Select(entry => (entry.From, entry.To)));
    }

    [Fact]
    public async Task Returning_a_task_to_Intake_drops_its_start_date_and_says_so_in_the_history()
    {
        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _task, DueDate = DUE }, Ct);
        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = _task, Date = START }, Ct);

        await _omar.ReturnAsync(_task, "Not mine");

        Assert.Null((await _lina.Tasks.GetTaskAsync(_task, Ct)).StartDate);
        IReadOnlyList<ActivityView> starts = (await Activity()).Where(entry => entry.Kind == ActivityKind.StartDateChanged).ToList();
        Assert.Equal([("2026-12-21", null), (null, "2026-12-21")], starts.Select(entry => (entry.From, entry.To)));
    }

    [Fact]
    public async Task A_start_date_change_is_not_a_push_and_tells_nobody()
    {
        TestWorkspace.Member requester = _mona;
        long asked = await requester.QuickAddAsync(_project, "Rig the cape");
        await requester.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = asked, Date = REQUESTED }, Ct);
        await requester.AssignTeamAsync(asked, _engineering);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = asked, PersonId = _omar.Id, DueDate = DUE }, Ct);
        int told = (await Inbox(requester).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count;
        int leadTold = (await Inbox(_lina).GetItemsAsync(InboxQueue.Activity, Ct)).Count;

        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = asked, Date = START }, Ct);
        await _lina.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = asked, Date = START.AddDays(1) }, Ct);

        Assert.Equal(0, (await _omar.Tasks.GetTaskAsync(asked, Ct)).ManualPushCount);
        Assert.Equal(told, (await Inbox(requester).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count);
        Assert.Equal(leadTold, (await Inbox(_lina).GetItemsAsync(InboxQueue.Activity, Ct)).Count);
    }

    [Fact]
    public async Task The_start_date_is_a_filter_condition_with_typed_comparisons()
    {
        long early = await DatedAsync("Early", (START, DUE));
        long late = await DatedAsync("Late", (DUE, DUE));
        long none = await _mona.QuickAddAsync(_project, "Undated");

        Assert.Equal([early], await FindAsync(Start(FilterOperator.Before, START.AddDays(1))));
        Assert.Equal([late], await FindAsync(Start(FilterOperator.After, START)));
        Assert.Equal([none], await FindAsync(new FilterCondition { Field = FilterField.StartDate, Operator = FilterOperator.IsEmpty }));
    }

    private async Task<long> DatedAsync(string name, (DateOnly Start, DateOnly Due) span)
    {
        long task = await _mona.QuickAddAsync(_project, name);
        await _mona.AssignTeamAsync(task, _engineering);
        await _lina.AssignAsync(task, _omar.Id);
        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = span.Due }, Ct);
        await _omar.Tasks.ChangeStartDateAsync(new TaskDateForm { TaskId = task, Date = span.Start }, Ct);
        return task;
    }

    private static FilterCondition Start(FilterOperator filterOperator, DateOnly on) =>
        new() { Field = FilterField.StartDate, Operator = filterOperator, Date = new FilterDate { Kind = RelativeDay.On, On = on } };

    private async Task<long[]> FindAsync(FilterCondition condition) =>
        (await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct))
        .Tasks.Items.Where(task => task.Name != "Sketch the hero").Select(task => task.Id).Order().ToArray();

    private async Task<IReadOnlyList<ActivityView>> Activity() => await _workspace.Server.Api<ITaskActivityService>(_workspace.Admin.Browser).GetActivityAsync(_task, Ct);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
