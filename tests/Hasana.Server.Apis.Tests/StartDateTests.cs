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
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class StartDateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly REQUESTED = new(2026, 12, 20);
    private static readonly DateOnly START = new(2026, 12, 21);
    private static readonly DateOnly DUE = new(2026, 12, 28);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace.Member _huda = null!;
    private long _task;

    private ArtAndEngineeringCast _cast = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres));
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.EngineeringId, TeamRole.Member));
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_assignee_and_a_lead_set_change_and_clear_a_start_date_under_the_due_date_right_and_others_are_refused()
    {
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => _huda.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct));
        Assert.False((await _huda.Tasks.GetTaskAsync(_task, Ct)).CanEditStartDate);

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct);
        TaskDetail set = await _cast.Omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((START, true), (set.StartDate, set.CanEditStartDate));

        await _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, DUE), Ct);
        Assert.Equal(DUE, (await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, null), Ct);
        Assert.Null((await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        await _cast.Omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskDatesNotChanged, () => _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct));
    }

    [Fact]
    public async Task A_start_date_needs_a_due_date_and_cannot_fall_after_it()
    {
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, null), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNeedsDueDate, () => _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct));
        Assert.False((await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).CanEditStartDate);

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateAfterDueDate, () => _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, DUE.AddDays(1)), Ct));

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, DUE), Ct);
        Assert.Equal(DUE, (await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);
    }

    [Fact]
    public async Task A_task_waiting_in_Intake_has_no_start_date_until_the_team_commits_a_due_date()
    {
        long asked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.AssignTeamAsync(asked, _cast.EngineeringId);

        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNotInIntake, () => _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(asked, START), Ct));
        await _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(asked, DUE), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNotInIntake, () => _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(asked, START), Ct));
        TaskDetail inIntake = await _cast.Lina.Tasks.GetTaskAsync(asked, Ct);
        Assert.Equal((null, false), (inIntake.StartDate, inIntake.CanEditStartDate));

        await _cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = asked, PersonId = _cast.Omar.Id, DueDate = DUE }, Ct);
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(asked, START), Ct);
        Assert.Equal(START, (await _cast.Omar.Tasks.GetTaskAsync(asked, Ct)).StartDate);
    }

    [Fact]
    public async Task Clearing_the_due_date_clears_the_start_date_and_a_due_date_moved_before_it_moves_it_back_both_in_the_history()
    {
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct);

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, START.AddDays(-2)), Ct);
        TaskDetail moved = await _cast.Omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((START.AddDays(-9), START.AddDays(-2), 0), (moved.StartDate, moved.DueDate, moved.PushCount));

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, null), Ct);
        Assert.Null((await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        IReadOnlyList<ActivityView> starts = (await Activity()).Where(entry => entry.Kind == ActivityKind.StartDateChanged).ToList();
        Assert.Equal([("2026-12-12", null), ("2026-12-21", "2026-12-12"), (null, "2026-12-21")], starts.Select(entry => (entry.From, entry.To)));
    }

    [Fact]
    public async Task Returning_a_task_to_Intake_drops_its_start_date_and_says_so_in_the_history()
    {
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct);

        await _cast.Omar.ReturnAsync(_task, "Not mine");

        Assert.Null((await _cast.Lina.Tasks.GetTaskAsync(_task, Ct)).StartDate);
        IReadOnlyList<ActivityView> starts = (await Activity()).Where(entry => entry.Kind == ActivityKind.StartDateChanged).ToList();
        Assert.Equal([("2026-12-21", null), (null, "2026-12-21")], starts.Select(entry => (entry.From, entry.To)));
    }

    [Fact]
    public async Task A_start_date_change_is_not_a_push_and_tells_nobody()
    {
        TestWorkspace.Member requester = _cast.Mona;
        long asked = await requester.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await requester.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = asked, Date = REQUESTED }, Ct);
        await requester.AssignTeamAsync(asked, _cast.EngineeringId);
        await _cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = asked, PersonId = _cast.Omar.Id, DueDate = DUE }, Ct);
        int told = (await Inbox(requester).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count;
        int leadTold = (await Inbox(_cast.Lina).GetItemsAsync(InboxQueue.Activity, Ct)).Count;

        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(asked, START), Ct);
        await _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(asked, START.AddDays(1)), Ct);

        Assert.Equal(0, (await _cast.Omar.Tasks.GetTaskAsync(asked, Ct)).PushCount);
        Assert.Equal(told, (await Inbox(requester).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count);
        Assert.Equal(leadTold, (await Inbox(_cast.Lina).GetItemsAsync(InboxQueue.Activity, Ct)).Count);
    }

    [Fact]
    public async Task The_start_date_is_a_filter_condition_with_typed_comparisons()
    {
        long early = await DatedAsync("Early", (START, DUE));
        long late = await DatedAsync("Late", (DUE, DUE));
        long none = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Undated");

        Assert.Equal([early], await FindAsync(Start(FilterOperator.Before, START.AddDays(1))));
        Assert.Equal([late], await FindAsync(Start(FilterOperator.After, START)));
        Assert.Equal([none], await FindAsync(new FilterCondition { Field = FilterField.StartDate, Operator = FilterOperator.IsEmpty }));
    }

    private async Task<long> DatedAsync(string name, (DateOnly Start, DateOnly Due) span)
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, name);
        await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(task, _cast.Omar.Id);
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, span.Due), Ct);
        await _cast.Omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(task, span.Start), Ct);
        return task;
    }

    private static FilterCondition Start(FilterOperator filterOperator, DateOnly on) =>
        new() { Field = FilterField.StartDate, Operator = filterOperator, Date = new FilterDate { Kind = RelativeDay.On, On = on } };

    private async Task<long[]> FindAsync(FilterCondition condition) =>
        (await _cast.Workspace.Server.Api<ISearchService>(_cast.Mona.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct))
        .Tasks.Items.Where(task => task.Name != "Sketch the hero").Select(task => task.Id).Order().ToArray();

    private async Task<IReadOnlyList<ActivityView>> Activity() => await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Workspace.Admin.Browser).GetActivityAsync(_task, Ct);

    private IInboxService Inbox(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IInboxService>(member.Browser);
}
