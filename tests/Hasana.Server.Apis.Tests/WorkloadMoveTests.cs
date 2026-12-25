using Hasana.Application.Forms;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Forms;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class WorkloadMoveTests(PostgresContainer postgres) : WorkloadTestsBase(postgres)
{
    [Fact]
    public async Task Dragging_a_bar_to_another_day_moves_both_dates_at_once_and_Undo_puts_them_back()
    {
        long task = await TaskOfAsync(Cast.Mona, new Work("Sketches", Cast.Week.AddDays(3), Cast.Week.AddDays(1)));

        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 2 }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);
        await Cast.Lead.Dates.UndoDateChangeAsync(moved.Dates.UndoToken!.Value, Ct);
        TaskDetail undone = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Week.AddDays(3), Cast.Week.AddDays(5), Cast.Mona.Id, false), (after.StartDate, after.DueDate, after.Assignee!.Id, moved.IsSuggested));
        Assert.Equal((Cast.Week.AddDays(3), Cast.Week.AddDays(5)), (moved.Dates.Start.To, moved.Dates.Due.To));
        Assert.Equal((Cast.Week.AddDays(1), Cast.Week.AddDays(3)), (undone.StartDate, undone.DueDate));
    }

    [Fact]
    public async Task Dropping_on_another_members_row_on_another_day_reassigns_and_moves_the_dates_as_one_change_and_Undo_puts_back_both()
    {
        long task = await TaskOfAsync(Cast.Mona, new Work("Rig", Cast.Week.AddDays(2), Cast.Week.AddDays(1)));

        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 7, Seat = new WorkloadSeat(Cast.CharactersId, Cast.Sara.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(moved.Dates.UndoToken, moved.Assignment!.UndoToken);
        await Cast.Lead.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        TaskDetail undone = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Sara.Id, "Characters", Cast.Week.AddDays(8), Cast.Week.AddDays(9), false), (after.Assignee!.Id, after.AssigneeTeam!.Name, after.StartDate, after.DueDate, moved.IsSuggested));
        Assert.Equal((Cast.Mona.Id, "Art", Cast.Week.AddDays(1), Cast.Week.AddDays(2)), (undone.Assignee!.Id, undone.AssigneeTeam!.Name, undone.StartDate, undone.DueDate));
    }

    [Fact]
    public async Task Dropping_on_another_person_on_the_same_day_only_reassigns_and_offers_Undo()
    {
        long task = await TaskOfAsync(Cast.Mona, new Work("Rig", Cast.Week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.ArtId, Cast.Lead.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Lead.Id, Cast.Week.AddDays(2)), (after.Assignee!.Id, after.DueDate));
        Assert.Null(moved.Dates.UndoToken);
        Assert.NotNull(moved.UndoToken);

        await Cast.Lead.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        Assert.Equal(Cast.Mona.Id, (await Cast.Lead.Tasks.GetTaskAsync(task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task A_drop_whose_date_move_is_refused_leaves_the_assignee_as_it_was()
    {
        long task = await TaskOfAsync(Cast.Lead, new Work("Lead's own", Cast.Week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed,
            () => Moves(Cast.Mona).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 1, Seat = new WorkloadSeat(Cast.ArtId, Cast.Mona.Id) }, Ct));
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Lead.Id, Cast.Week.AddDays(2)), (after.Assignee!.Id, after.DueDate));
    }

    [Fact]
    public async Task A_drop_whose_reassignment_is_refused_leaves_the_dates_as_they_were()
    {
        await Cast.Lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsLeadOnly = true, TriageTargetWorkingDays = 4 }, Ct);
        long task = await TaskOfAsync(Cast.Mona, new Work("Mona's own", Cast.Week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed,
            () => Moves(Cast.Mona).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 1, Seat = new WorkloadSeat(Cast.ArtId, Cast.Lead.Id) }, Ct));
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Mona.Id, Cast.Week.AddDays(2)), (after.Assignee!.Id, after.DueDate));
    }

    [Fact]
    public async Task Dropping_on_a_member_of_a_team_the_dropper_may_not_assign_sends_the_task_to_its_Intake_with_them_suggested_and_Undo_puts_back_both()
    {
        long task = await TaskOfAsync(Cast.Mona, new Work("Mona's own", Cast.Week.AddDays(2), Cast.Week.AddDays(1)));

        WorkloadMoveResult moved = await Moves(Cast.Mona).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 7, Seat = new WorkloadSeat(Cast.CharactersId, Cast.Sara.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.True(moved.IsSuggested);
        Assert.Equal((null, "Characters", Cast.Sara.Id, null, Cast.Week.AddDays(9)), (after.Assignee?.Id, after.AssigneeTeam!.Name, after.SuggestedAssignee!.Id, after.StartDate, after.DueDate));

        await Cast.Mona.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        TaskDetail undone = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((Cast.Mona.Id, "Art", null, Cast.Week.AddDays(1), Cast.Week.AddDays(2)), (undone.Assignee!.Id, undone.AssigneeTeam!.Name, undone.SuggestedAssignee?.Id, undone.StartDate, undone.DueDate));
    }

    [Fact]
    public async Task Other_work_and_private_tasks_never_move_from_the_Workload()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Mona.Id, Role = TeamRole.Member }, Ct);
        long other = await TaskOfAsync(Cast.Mona, new Work("Theirs", Cast.Week.AddDays(2), Project: campaign, By: Cast.Dina));
        long hidden = await TaskOfAsync(Cast.Mona, new Work("Hidden", Cast.Week.AddDays(2), Project: secret, By: Cast.Dina));

        await TestWorkspace.AssertRefusedAsync(Refusal.OtherWorkNotMoved, () => Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = other, Days = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.OtherWorkNotMoved, () => Moves(Cast.Lead).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = other }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = hidden, Days = 1 }, Ct));
        Assert.Equal(Cast.Week.AddDays(2), (await Cast.Dina.Tasks.GetTaskAsync(other, Ct)).DueDate);
    }

    [Fact]
    public async Task Outsiders_and_moves_past_the_limit_are_refused()
    {
        long task = await TaskOfAsync(Cast.Mona, new Work("Sketches", Cast.Week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkloadNotAllowed, () => Moves(Cast.Dina).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WorkloadMoveTooFar,
            () => Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = -WorkloadMoveForm.MAX_DAYS - 1 }, Ct));
    }

    [Fact]
    public async Task The_choices_say_who_takes_the_task_at_once_who_through_their_Intake_and_why_the_dates_may_not_move()
    {
        long leads = await TaskOfAsync(Cast.Lead, new Work("Lead's own", Cast.Week.AddDays(2)));

        WorkloadMoveChoices byLead = await Moves(Cast.Lead).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = leads }, Ct);
        WorkloadMoveChoices byMona = await Moves(Cast.Mona).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = leads }, Ct);
        await Cast.Lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsLeadOnly = true, TriageTargetWorkingDays = 4 }, Ct);
        WorkloadMoveChoices leadOnly = await Moves(Cast.Mona).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = leads }, Ct);

        Assert.Null(byLead.DatesRefusal);
        Assert.All(byLead.Seats, choice => Assert.Equal((false, null, true), (choice.IsSuggested, choice.Refusal, choice.IsPickable)));
        Assert.Equal(3, byLead.Seats.Count);
        Assert.Equal(Refusal.DueDateNotAllowed, byMona.DatesRefusal);
        Assert.Equal((new WorkloadSeat(Cast.CharactersId, Cast.Sara.Id), true, (Refusal?)null), SeatOf(byMona, Cast.Sara));
        Assert.Equal((new WorkloadSeat(Cast.ArtId, Cast.Mona.Id), false, (Refusal?)null), SeatOf(byMona, Cast.Mona));
        Assert.Equal(new[] { Cast.Lead.Id, Cast.Mona.Id }.Order(), byMona.Seats.Where(choice => choice.IsPickable).Select(choice => choice.Seat.PersonId).Order());
        Assert.Empty(leadOnly.Seats);
    }

    [Fact]
    public async Task A_seat_in_a_team_that_asks_for_a_form_is_refused_in_the_choices_and_by_the_move()
    {
        long task = await TaskOfAsync(Cast.Lead, new Work("Sketches", Cast.Week.AddDays(2)));
        long project = await Cast.Lead.CreateProjectAsync("Requests", Cast.CharactersId);
        IFormService forms = Cast.Workspace.Server.Api<IFormService>(Cast.Lead.Browser);
        long form = await forms.CreateFormAsync(new NewFormForm { ProjectId = project, Name = "Character request" }, Ct);
        await forms.SetAudienceAsync(new FormAudienceForm { FormId = form, Audience = FormAudience.Organisation }, Ct);
        await forms.SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);
        await Cast.Lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.CharactersId, IsFormRequired = true }, Ct);

        WorkloadMoveChoices byMona = await Moves(Cast.Mona).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task }, Ct);
        WorkloadMoveForm move = new() { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.CharactersId, Cast.Sara.Id) };

        Assert.Equal((move.Seat, false, (Refusal?)Refusal.FormRequired), SeatOf(byMona, Cast.Sara));
        await Assert.ThrowsAsync<FormRequiredException>(() => Moves(Cast.Mona).MoveAsync(move, Ct));
        await Moves(Cast.Lead).MoveAsync(move, Ct);
        Assert.Equal(Cast.Sara.Id, (await Cast.Lead.Tasks.GetTaskAsync(task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task The_choices_say_what_the_assignment_does_for_a_task_waiting_in_an_Intake_its_mover_may_not_triage()
    {
        long task = await Cast.Lead.QuickAddAsync(Cast.SpringId, "Waiting");
        await Cast.Lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.ArtId }, Ct);

        WorkloadMoveChoices choices = await Moves(Cast.Mona).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task }, Ct);

        WorkloadReassignChoice toLead = choices.Seats.Single(choice => choice.Seat == new WorkloadSeat(Cast.ArtId, Cast.Lead.Id));
        Assert.Equal((Refusal.TriageNotAllowed, false), (toLead.Refusal, toLead.IsPickable));
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => Moves(Cast.Mona).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.ArtId, Cast.Lead.Id) }, Ct));
    }

    [Fact]
    public async Task A_lead_drags_an_Intake_task_onto_a_member_to_assign_it_even_one_listed_only_outside_the_view()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long task = await IntakeTaskOfAsync(Cast.ArtId, new Work("Banner", Cast.Week.AddDays(2), Project: campaign, By: Cast.Dina));

        WorkloadMoveChoices choices = await Moves(Cast.Lead).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task }, Ct);
        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.ArtId, Cast.Mona.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.All(choices.Seats, choice => Assert.True(choice.IsPickable));
        Assert.Equal((Cast.Mona.Id, Cast.Week.AddDays(2), false), (after.Assignee!.Id, after.DueDate, moved.IsSuggested));
    }

    [Fact]
    public async Task Dropping_an_Intake_task_on_a_member_on_another_day_assigns_it_and_moves_its_dates_as_one_change()
    {
        long task = await IntakeTaskOfAsync(Cast.ArtId, new Work("Poster", Cast.Week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 7, Seat = new WorkloadSeat(Cast.ArtId, Cast.Mona.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Mona.Id, Cast.Week.AddDays(9), false), (after.Assignee!.Id, after.DueDate, moved.IsSuggested));
        Assert.NotNull(moved.Dates.UndoToken);
    }

    [Fact]
    public async Task Dropping_an_Intake_task_with_a_Requested_date_on_a_member_on_another_day_keeps_the_moved_Due_date_and_Undo_restores_both()
    {
        long task = await IntakeTaskOfAsync(Cast.ArtId, new Work("Poster", Cast.Week.AddDays(2)));
        await Cast.Lead.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = Cast.Week.AddDays(4) }, Ct);

        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 7, Seat = new WorkloadSeat(Cast.ArtId, Cast.Mona.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Mona.Id, Cast.Week.AddDays(9), Cast.Week.AddDays(4), false), (after.Assignee!.Id, after.DueDate, after.RequestedDate, moved.IsSuggested));
        Assert.Equal(moved.Dates.UndoToken, moved.Assignment!.UndoToken);

        await Cast.Lead.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        TaskDetail undone = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((null, "Art", Cast.Week.AddDays(2), Cast.Week.AddDays(4)), (undone.Assignee?.Id, undone.AssigneeTeam!.Name, undone.DueDate, undone.RequestedDate));
    }

    [Fact]
    public async Task Dropping_an_Intake_task_on_another_day_of_its_own_row_moves_its_dates_and_leaves_it_waiting()
    {
        long task = await IntakeTaskOfAsync(Cast.ArtId, new Work("Poster", Cast.Week.AddDays(2)));

        await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 2 }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((null, "Art", Cast.Week.AddDays(4)), (after.Assignee?.Id, after.AssigneeTeam!.Name, after.DueDate));
    }

    [Fact]
    public async Task An_Intake_drop_whose_assignment_is_refused_leaves_its_dates_as_they_were()
    {
        long task = await IntakeTaskOfAsync(Cast.ArtId, new Work("Poster", Cast.Week.AddDays(2)));

        Refusal? refused = await TestWorkspace.OutcomeAsync(
            () => Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Days = 1, Seat = new WorkloadSeat(Cast.ArtId, Cast.Sara.Id) }, Ct));
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal(Refusal.AssigneeNotInTeam, refused);
        Assert.Equal((null, "Art", Cast.Week.AddDays(2)), (after.Assignee?.Id, after.AssigneeTeam!.Name, after.DueDate));
    }

    [Fact]
    public async Task Dropping_an_Intake_task_on_a_member_of_another_group_assigns_them_when_the_dropper_may()
    {
        long task = await IntakeTaskOfAsync(Cast.CharactersId, new Work("Hero", Cast.Week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.ArtId, Cast.Mona.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((Cast.Mona.Id, "Art", false), (after.Assignee!.Id, after.AssigneeTeam!.Name, moved.IsSuggested));
    }

    [Fact]
    public async Task Dropping_an_Intake_task_on_a_member_of_another_group_the_dropper_may_not_assign_hands_it_to_their_Intake_with_them_suggested()
    {
        await Cast.Lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsLeadOnly = true, TriageTargetWorkingDays = 4 }, Ct);
        await Cast.Lead.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.CharactersId, PersonId = Cast.Mona.Id, Role = TeamRole.Dispatcher }, Ct);
        long task = await IntakeTaskOfAsync(Cast.CharactersId, new Work("Hero", Cast.Week.AddDays(2)));

        WorkloadMoveResult moved = await Moves(Cast.Mona).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.ArtId, Cast.Lead.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.True(moved.IsSuggested);
        Assert.Equal((null, "Art", Cast.Lead.Id), (after.Assignee?.Id, after.AssigneeTeam!.Name, after.SuggestedAssignee!.Id));
    }

    [Fact]
    public async Task A_member_takes_an_Intake_task_only_by_a_Claim()
    {
        await Cast.Lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsClaimingAllowed = true }, Ct);
        long task = await IntakeTaskOfAsync(Cast.ArtId, new Work("Poster", Cast.Week.AddDays(2)));

        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed,
            () => Moves(Cast.Mona).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(Cast.ArtId), TaskId = task, Seat = new WorkloadSeat(Cast.ArtId, Cast.Mona.Id) }, Ct));
        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Mona.Browser).ClaimAsync(task, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal(Cast.Mona.Id, after.Assignee!.Id);
    }

    private IWorkloadMoveService Moves(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IWorkloadMoveService>(member.Browser);

    /// <summary>The seat, Hand-off and refusal of reassigning to <paramref name="member" /> in <paramref name="choices" />.</summary>
    private static (WorkloadSeat Seat, bool IsSuggested, Refusal? Refusal) SeatOf(WorkloadMoveChoices choices, TestWorkspace.Member member)
    {
        WorkloadReassignChoice choice = choices.Seats.Single(offered => offered.Seat.PersonId == member.Id);
        return (choice.Seat, choice.IsSuggested, choice.Refusal);
    }
}
