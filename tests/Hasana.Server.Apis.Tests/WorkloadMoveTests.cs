using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class WorkloadMoveTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private long _art;
    private long _characters;
    private long _design;
    private TestWorkspace.Member _lead = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _dina = null!;
    private long _spring;
    private DateOnly _week;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _characters = await _workspace.CreateTeamAsync("Characters", _art);
        _design = await _workspace.CreateTeamAsync("Design");
        _lead = await _workspace.AddPersonToAsync("Lina Al-Harbi", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Al-Noor", (_characters, TeamRole.Member));
        _dina = await _workspace.AddPersonToAsync("Dina Al-Otaibi", (_design, TeamRole.Lead));
        _spring = await _lead.CreateProjectAsync("Spring release", _art);
        _week = (await _workspace.Server.Api<IWorkloadService>(_lead.Browser).GetTeamAsync(new TeamWorkloadQuery { TeamId = _art }, Ct)).CurrentWeek;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Dragging_a_bar_to_another_day_moves_both_dates_at_once_and_Undo_puts_them_back()
    {
        long task = await TaskOfAsync(_mona, new Work("Sketches", _week.AddDays(3), _week.AddDays(1)));

        WorkloadMoveResult moved = await Moves(_lead).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = 2 }, Ct);
        TaskDetail after = await _lead.Tasks.GetTaskAsync(task, Ct);
        await _lead.Dates.UndoDateChangeAsync(moved.Dates.UndoToken!.Value, Ct);
        TaskDetail undone = await _lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((_week.AddDays(3), _week.AddDays(5), _mona.Id, false), (after.StartDate, after.DueDate, after.Assignee!.Id, moved.IsSuggested));
        Assert.Equal((_week.AddDays(3), _week.AddDays(5)), (moved.Dates.Start.To, moved.Dates.Due.To));
        Assert.Equal((_week.AddDays(1), _week.AddDays(3)), (undone.StartDate, undone.DueDate));
    }

    [Fact]
    public async Task Dropping_on_another_members_row_on_another_day_reassigns_and_moves_the_dates_as_one_change_and_Undo_puts_back_only_the_dates()
    {
        long task = await TaskOfAsync(_mona, new Work("Rig", _week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(_lead).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = 7, Seat = new WorkloadSeat(_characters, _sara.Id) }, Ct);
        TaskDetail after = await _lead.Tasks.GetTaskAsync(task, Ct);
        await _lead.Dates.UndoDateChangeAsync(moved.Dates.UndoToken!.Value, Ct);
        TaskDetail undone = await _lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((_sara.Id, "Characters", _week.AddDays(9), false), (after.Assignee!.Id, after.AssigneeTeam!.Name, after.DueDate, moved.IsSuggested));
        Assert.Equal((_sara.Id, "Characters", _week.AddDays(2)), (undone.Assignee!.Id, undone.AssigneeTeam!.Name, undone.DueDate));
    }

    [Fact]
    public async Task Dropping_on_another_person_on_the_same_day_only_reassigns()
    {
        long task = await TaskOfAsync(_mona, new Work("Rig", _week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(_lead).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Seat = new WorkloadSeat(_art, _lead.Id) }, Ct);
        TaskDetail after = await _lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((_lead.Id, _week.AddDays(2)), (after.Assignee!.Id, after.DueDate));
        Assert.Null(moved.Dates.UndoToken);
    }

    [Fact]
    public async Task A_drop_whose_date_move_is_refused_leaves_the_assignee_as_it_was()
    {
        long task = await TaskOfAsync(_lead, new Work("Lead's own", _week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed,
            () => Moves(_mona).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = 1, Seat = new WorkloadSeat(_art, _mona.Id) }, Ct));
        TaskDetail after = await _lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((_lead.Id, _week.AddDays(2)), (after.Assignee!.Id, after.DueDate));
    }

    [Fact]
    public async Task A_drop_whose_reassignment_is_refused_leaves_the_dates_as_they_were()
    {
        await _lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _art, IsLeadOnly = true, TriageTargetWorkingDays = 4 }, Ct);
        long task = await TaskOfAsync(_mona, new Work("Mona's own", _week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed,
            () => Moves(_mona).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = 1, Seat = new WorkloadSeat(_art, _lead.Id) }, Ct));
        TaskDetail after = await _lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((_mona.Id, _week.AddDays(2)), (after.Assignee!.Id, after.DueDate));
    }

    [Fact]
    public async Task Dropping_on_a_member_of_a_team_the_dropper_may_not_assign_sends_the_task_to_its_Intake_with_them_suggested()
    {
        long task = await TaskOfAsync(_mona, new Work("Mona's own", _week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(_mona).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = 7, Seat = new WorkloadSeat(_characters, _sara.Id) }, Ct);
        TaskDetail after = await _lead.Tasks.GetTaskAsync(task, Ct);

        Assert.True(moved.IsSuggested);
        Assert.Equal((null, "Characters", _sara.Id), (after.Assignee?.Id, after.AssigneeTeam!.Name, after.SuggestedAssignee!.Id));
    }

    [Fact]
    public async Task Other_work_and_private_tasks_never_move_from_the_Workload()
    {
        long campaign = await _dina.CreateProjectAsync("Campaign", _design);
        long secret = await _dina.CreateProjectAsync("Secret", (_design, ProjectVisibility.Private));
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        long other = await TaskOfAsync(_mona, new Work("Theirs", _week.AddDays(2), Project: campaign, By: _dina));
        long hidden = await TaskOfAsync(_mona, new Work("Hidden", _week.AddDays(2), Project: secret, By: _dina));

        await TestWorkspace.AssertRefusedAsync(Refusal.OtherWorkNotMoved, () => Moves(_lead).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = other, Days = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.OtherWorkNotMoved, () => Moves(_lead).GetChoicesAsync(new WorkloadTaskQuery { TeamId = _art, TaskId = other }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Moves(_lead).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = hidden, Days = 1 }, Ct));
        Assert.Equal(_week.AddDays(2), (await _dina.Tasks.GetTaskAsync(other, Ct)).DueDate);
    }

    [Fact]
    public async Task Outsiders_and_moves_past_the_limit_are_refused()
    {
        long task = await TaskOfAsync(_mona, new Work("Sketches", _week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkloadNotAllowed, () => Moves(_dina).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WorkloadMoveTooFar,
            () => Moves(_lead).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Days = -WorkloadMoveForm.MAX_DAYS - 1 }, Ct));
    }

    [Fact]
    public async Task The_choices_say_who_takes_the_task_at_once_who_through_their_Intake_and_why_the_dates_may_not_move()
    {
        long leads = await TaskOfAsync(_lead, new Work("Lead's own", _week.AddDays(2)));

        WorkloadMoveChoices byLead = await Moves(_lead).GetChoicesAsync(new WorkloadTaskQuery { TeamId = _art, TaskId = leads }, Ct);
        WorkloadMoveChoices byMona = await Moves(_mona).GetChoicesAsync(new WorkloadTaskQuery { TeamId = _art, TaskId = leads }, Ct);
        await _lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _art, IsLeadOnly = true, TriageTargetWorkingDays = 4 }, Ct);
        WorkloadMoveChoices leadOnly = await Moves(_mona).GetChoicesAsync(new WorkloadTaskQuery { TeamId = _art, TaskId = leads }, Ct);

        Assert.Null(byLead.DatesRefusal);
        Assert.All(byLead.Seats, choice => Assert.Equal((false, null, true), (choice.IsSuggested, choice.Refusal, choice.IsPickable)));
        Assert.Equal(3, byLead.Seats.Count);
        Assert.Equal(Refusal.DueDateNotAllowed, byMona.DatesRefusal);
        Assert.Equal(new WorkloadReassignChoice(new WorkloadSeat(_characters, _sara.Id), true), byMona.Seats.Single(choice => choice.Seat.PersonId == _sara.Id));
        Assert.Equal(new WorkloadReassignChoice(new WorkloadSeat(_art, _mona.Id), false), byMona.Seats.Single(choice => choice.Seat.PersonId == _mona.Id));
        Assert.Equal(new[] { _lead.Id, _mona.Id }.Order(), byMona.Seats.Where(choice => choice.IsPickable).Select(choice => choice.Seat.PersonId).Order());
        Assert.Empty(leadOnly.Seats);
    }

    [Fact]
    public async Task The_choices_say_what_the_assignment_does_for_a_task_waiting_in_an_Intake_its_mover_may_not_triage()
    {
        long task = await _lead.QuickAddAsync(_spring, "Waiting");
        await _lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = _art }, Ct);

        WorkloadMoveChoices choices = await Moves(_mona).GetChoicesAsync(new WorkloadTaskQuery { TeamId = _art, TaskId = task }, Ct);

        WorkloadReassignChoice toLead = choices.Seats.Single(choice => choice.Seat == new WorkloadSeat(_art, _lead.Id));
        Assert.Equal((Refusal.TriageNotAllowed, false), (toLead.Refusal, toLead.IsPickable));
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => Moves(_mona).MoveAsync(new WorkloadMoveForm { TeamId = _art, TaskId = task, Seat = new WorkloadSeat(_art, _lead.Id) }, Ct));
    }

    private IWorkloadMoveService Moves(TestWorkspace.Member member) => _workspace.Server.Api<IWorkloadMoveService>(member.Browser);

    private async Task<long> TaskOfAsync(TestWorkspace.Member assignee, Work work)
    {
        TestWorkspace.Member maker = work.By ?? _lead;
        long task = await maker.QuickAddAsync(work.Project ?? _spring, work.Name);
        await maker.AssignAsync(task, assignee.Id);
        await maker.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = task, Due = new DateUpdate(work.Due), Start = work.Start is { } start ? new DateUpdate(start) : null }, Ct);
        return task;
    }

    private sealed record Work(string Name, DateOnly Due, DateOnly? Start = null, long? Project = null, TestWorkspace.Member? By = null);
}
