using Hasana.Application.Activity;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class DecisionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _engLead = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_engineering, TeamRole.Lead));
        _huda = await _workspace.AddPersonAsync("Huda Karim");
        _project = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Decision_request_carries_its_question_options_context_decider_answer_by_date_and_Required()
    {
        DecisionRequestForm form = new() { TaskId = _task, Question = "Which style?", TeamId = _engineering };
        form.Context = "The store ships with the season.";
        form.Options = [new DecisionOptionForm { Name = "Flat", TradeOff = "Ships sooner" }, new DecisionOptionForm { Name = "Painted" }];
        form.AnswerBy = new DateOnly(2027, 3, 4);
        form.IsRequired = true;

        await _mona.DecisionRequests.AskAsync(form, Ct);
        await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = (await OnlyAsync(_mona)).Id, TargetId = _omar.Id }, Ct);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView decision = Assert.Single(detail.DecisionRequests!);
        DecisionRoundView round = Assert.Single(decision.Rounds);
        Assert.Equal((WorkStatus.AwaitingDecision, true, true, true, false), (detail.Status, decision.IsRequired, decision.IsWaiting, decision.IsOpen, decision.IsDecided));
        Assert.Equal(("Which style?", "The store ships with the season.", "Mona Al-Saud", "Omar Salem", new DateOnly(2027, 3, 4)),
            (round.Question, round.Context, round.Author.Name, round.Decider!.Name, round.AnswerDue.Date));
        Assert.Equal([("Flat", "Ships sooner"), ("Painted", "")], round.Options.Select(option => (option.Name, option.TradeOff)));
        Assert.Equal((false, true, true), (decision.CanAnswer, decision.CanChange, decision.CanWithdraw));
        Assert.True((await OnlyAsync(_omar)).CanAnswer);
    }

    [Fact]
    public async Task The_answer_by_date_is_two_working_days_from_today_unless_named_and_can_be_changed()
    {
        await AskAsync(_sara);
        DecisionRequestView asked = await OnlyAsync(_mona);
        DateOnly today = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime);
        Assert.InRange(asked.Rounds[0].AnswerDue.Date, today.AddDays(2), today.AddDays(4));

        DecisionRequestForm change = Form(_sara);
        change.DecisionRequestId = asked.Id;
        change.AnswerBy = today.AddDays(30);
        await _mona.DecisionRequests.ChangeAsync(change, Ct);
        Assert.Equal(today.AddDays(30), (await OnlyAsync(_mona)).Rounds[0].AnswerDue.Date);

        change.AnswerBy = null;
        await _mona.DecisionRequests.ChangeAsync(change, Ct);
        Assert.Equal(today.AddDays(30), (await OnlyAsync(_mona)).Rounds[0].AnswerDue.Date);
    }

    [Fact]
    public async Task A_request_says_its_question_its_option_names_once_each_and_a_decider()
    {
        await RefusedAsync(Refusal.MissingQuestion, form => form.Question = " ");
        await RefusedAsync(Refusal.QuestionTooLong, form => form.Question = new string('q', 501));
        await RefusedAsync(Refusal.DecisionContextTooLong, form => form.Context = new string('c', 5001));
        await RefusedAsync(Refusal.MissingDecider, form => form.DeciderId = null);
        await RefusedAsync(Refusal.MissingOptionName, form => form.Options = [new DecisionOptionForm()]);
        await RefusedAsync(Refusal.OptionNameTooLong, form => form.Options = [new DecisionOptionForm { Name = new string('o', 201) }]);
        await RefusedAsync(Refusal.TradeOffTooLong, form => form.Options = [new DecisionOptionForm { Name = "A", TradeOff = new string('t', 1001) }]);
        await RefusedAsync(Refusal.DuplicateOption, form => form.Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "flat " }]);

        Assert.Empty((await DetailAsync()).DecisionRequests!);
        Assert.Equal(WorkStatus.ToDo, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task The_decider_is_an_active_person_other_than_the_Author_and_no_Guest_of_the_tasks_team()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Gus Farouk", (_art, TeamRole.Guest));
        TestWorkspace.Member gone = await _workspace.AddPersonAsync("Nora Aziz");
        await DeactivateAsync(gone);

        List<long> offered = (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Candidates.Select(person => person.Id).ToList();

        Assert.Contains(_sara.Id, offered);
        Assert.DoesNotContain(_omar.Id, offered);
        Assert.DoesNotContain(_mona.Id, offered);
        Assert.DoesNotContain(guest.Id, offered);
        Assert.DoesNotContain(gone.Id, offered);
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotDecide, () => _mona.DecisionRequests.AskAsync(Form(_mona), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotDecide, () => _mona.DecisionRequests.AskAsync(Form(guest), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.DecisionRequests.AskAsync(Form(gone), Ct));
    }

    [Fact]
    public async Task Whoever_may_change_an_open_task_asks_and_nobody_else()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.DecisionRequests.AskAsync(Form(_huda), Ct));
        await AskAsync(_omar);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.DecisionRequests.AskAsync(Form(_huda), Ct));
        await StatusAsync(WorkStatus.Done);

        DecisionRequestView closed = await OnlyAsync(_mona);
        Assert.Equal((false, false, false, false, false), (closed.CanAnswer, closed.CanChange, closed.CanAskAgain, closed.CanWithdraw, closed.CanAttach));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => _mona.DecisionRequests.AskAsync(Form(_omar), Ct));
        DecisionRequestForm changeForm = Form(_huda);
        changeForm.DecisionRequestId = closed.Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => _mona.DecisionRequests.ChangeAsync(changeForm, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = closed.Id }, Ct));
    }

    [Fact]
    public async Task The_decider_reads_the_task_and_its_subtasks_in_a_Private_project_and_changes_nothing()
    {
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Palette" }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));

        await AskAsync(_omar);

        Assert.False((await _omar.Tasks.GetTaskAsync(_task, Ct)).CanEdit);
        await _omar.Tasks.GetTaskAsync(subtask, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct));

        await WithdrawAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task Picking_an_option_records_the_decision_and_puts_the_task_back_In_progress()
    {
        await AskWithOptionsAsync(_omar);

        DecideForm pick = await DecideFormAsync(_omar, DecisionOutcome.OptionPicked);
        pick.OptionId = (await OnlyAsync(_omar)).Rounds[0].Options[1].Id;
        await _omar.DecisionRequests.DecideAsync(pick, Ct);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView decision = Assert.Single(detail.DecisionRequests!);
        Assert.Equal((WorkStatus.InProgress, false, false, true), (detail.Status, decision.IsWaiting, decision.IsOpen, decision.IsDecided));
        Assert.Equal((DecisionOutcome.OptionPicked, "", HasanaServer.START), (decision.Rounds[0].Outcome, decision.Rounds[0].Answer, decision.Rounds[0].DecidedAt));
        Assert.Equal([false, true], decision.Rounds[0].Options.Select(option => option.IsChosen));
    }

    [Theory]
    [InlineData(DecisionOutcome.Answered, true)]
    [InlineData(DecisionOutcome.Declined, true)]
    [InlineData(DecisionOutcome.RevisionAsked, false)]
    public async Task The_other_outcomes_need_words_and_put_the_task_back_In_progress(DecisionOutcome outcome, bool isDecided)
    {
        await AskWithOptionsAsync(_omar);
        DecideForm form = await DecideFormAsync(_omar, outcome);
        form.Answer = "  ";
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDecisionComment, () => _omar.DecisionRequests.DecideAsync(form, Ct));
        form.Answer = new string('a', 5001);
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionCommentTooLong, () => _omar.DecisionRequests.DecideAsync(form, Ct));
        form.Answer = " Ask the players first. ";

        await _omar.DecisionRequests.DecideAsync(form, Ct);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView decision = Assert.Single(detail.DecisionRequests!);
        Assert.Equal((WorkStatus.InProgress, outcome, "Ask the players first.", isDecided, !isDecided),
            (detail.Status, decision.Rounds[0].Outcome, decision.Rounds[0].Answer, decision.IsDecided, decision.IsOpen));
        Assert.DoesNotContain(decision.Rounds[0].Options, option => option.IsChosen);
    }

    [Fact]
    public async Task Only_the_decider_records_it_once_on_the_question_as_it_stands()
    {
        await AskWithOptionsAsync(_omar);
        DecideForm form = await DecideFormAsync(_omar, DecisionOutcome.OptionPicked);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownOption, () => _omar.DecisionRequests.DecideAsync(form, Ct));
        form.OptionId = long.MaxValue;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownOption, () => _omar.DecisionRequests.DecideAsync(form, Ct));
        form.OptionId = (await OnlyAsync(_omar)).Rounds[0].Options[0].Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.NotTheDecider, () => _mona.DecisionRequests.DecideAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _huda.DecisionRequests.DecideAsync(form, Ct));

        DecisionRequestForm change = Form(_omar);
        change.DecisionRequestId = form.DecisionRequestId;
        change.Question = "Which style, really?";
        await _mona.DecisionRequests.ChangeAsync(change, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionChanged, () => _omar.DecisionRequests.DecideAsync(form, Ct));

        form = await DecideFormAsync(_omar, DecisionOutcome.Answered);
        await _omar.DecisionRequests.DecideAsync(form, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotWaiting, () => _omar.DecisionRequests.DecideAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotWaiting, () => _mona.DecisionRequests.ChangeAsync(change, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotOpen, WithdrawAsync);
    }

    [Fact]
    public async Task After_None_of_these_revise_the_Author_asks_again_as_the_next_round_or_withdraws()
    {
        await AskWithOptionsAsync(_omar);
        DecisionRequestForm again = Form(_sara);
        again.DecisionRequestId = (await OnlyAsync(_mona)).Id;
        again.Question = "Which style, with a third option?";
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotSentBack, () => _mona.DecisionRequests.AskAsync(again, Ct));
        await DecideAsync(_omar, DecisionOutcome.RevisionAsked);
        DecisionRequestView sentBack = await OnlyAsync(_mona);
        Assert.Equal((true, true, false, false), (sentBack.CanAskAgain, sentBack.CanWithdraw, sentBack.CanChange, sentBack.IsWaiting));

        await _mona.DecisionRequests.AskAsync(again, Ct);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView decision = Assert.Single(detail.DecisionRequests!);
        Assert.Equal(WorkStatus.AwaitingDecision, detail.Status);
        Assert.Equal([(1, "Which style?", "Omar Salem", (DecisionOutcome?)DecisionOutcome.RevisionAsked), (2, "Which style, with a third option?", "Sara Nasser", null)],
            decision.Rounds.Select(round => (round.Number, round.Question, round.Decider!.Name, round.Outcome)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task A_waiting_request_is_changed_by_whoever_may_change_the_task_and_does_not_decide_it()
    {
        await AskAsync(_sara);
        DecisionRequestForm change = new() { TaskId = _task, Question = "Which style?", TeamId = _engineering };
        change.DecisionRequestId = (await OnlyAsync(_mona)).Id;
        DecisionRequestForm saraChange = Form(_sara);
        saraChange.DecisionRequestId = change.DecisionRequestId;

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotDecide, () => _sara.DecisionRequests.ChangeAsync(saraChange, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.DecisionRequests.ChangeAsync(change, Ct));
        await _mona.DecisionRequests.ChangeAsync(change, Ct);
        await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = change.DecisionRequestId!.Value, TargetId = _omar.Id }, Ct);

        Assert.Equal("Omar Salem", (await OnlyAsync(_mona)).Rounds[0].Decider!.Name);
        Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe));
        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.DecisionChanged && entry.To == "Which style?");
    }

    [Fact]
    public async Task A_task_has_several_requests_at_once_and_over_time_and_waits_until_none_does()
    {
        await AskAsync(_omar);
        DecisionRequestForm second = Form(_sara);
        second.Question = "Which engine?";
        await _mona.DecisionRequests.AskAsync(second, Ct);

        await DecideAsync(_omar, DecisionOutcome.Answered);
        Assert.Equal(WorkStatus.AwaitingDecision, (await DetailAsync()).Status);
        await DecideAsync(_sara, DecisionOutcome.Answered);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        await AskAsync(_omar);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, 3), (detail.Status, detail.DecisionRequests!.Count));
    }

    [Theory]
    [InlineData(WorkStatus.Done)]
    [InlineData(WorkStatus.Approved)]
    public async Task An_open_required_request_keeps_the_task_from_being_completed(WorkStatus completed)
    {
        await AskAsync(_omar, true);

        await TestWorkspace.AssertRefusedAsync(Refusal.RequiredDecisionOpen, () => StatusAsync(completed));
        await DecideAsync(_omar, DecisionOutcome.RevisionAsked);
        await TestWorkspace.AssertRefusedAsync(Refusal.RequiredDecisionOpen, () => StatusAsync(completed));
        await WithdrawAsync();
        await StatusAsync(completed);

        Assert.Equal(completed, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_request_that_is_not_required_is_withdrawn_when_the_task_is_completed()
    {
        await AskAsync(_omar);

        await StatusAsync(WorkStatus.Done);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView decision = Assert.Single(detail.DecisionRequests!);
        Assert.Equal((WorkStatus.Done, false, false, false), (detail.Status, decision.IsWaiting, decision.IsOpen, decision.IsDecided));
        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.DecisionWithdrawn);
        await StatusAsync(WorkStatus.ToDo);
        Assert.False((await OnlyAsync(_mona)).IsOpen);
    }

    [Theory]
    [InlineData(WorkStatus.ToDo, false)]
    [InlineData(WorkStatus.InProgress, true)]
    [InlineData(WorkStatus.Rejected, true)]
    public async Task A_status_set_by_hand_on_a_task_awaiting_a_decision_withdraws_the_request(WorkStatus status, bool isRequired)
    {
        await AskAsync(_omar, isRequired);

        await StatusAsync(status);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((status, false), (detail.Status, Assert.Single(detail.DecisionRequests!).IsOpen));
    }

    [Fact]
    public async Task A_status_set_by_hand_leaves_a_request_sent_back_open_while_the_task_stays_open()
    {
        await AskAsync(_omar, true);
        await DecideAsync(_omar, DecisionOutcome.RevisionAsked);

        await StatusAsync(WorkStatus.ToDo);

        Assert.True((await OnlyAsync(_mona)).IsOpen);
        await StatusAsync(WorkStatus.Rejected);
        Assert.False((await OnlyAsync(_mona)).IsOpen);
    }

    [Fact]
    public async Task A_hand_off_leaves_the_request_waiting_and_a_Decline_from_the_Intake_withdraws_it()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lama Haddad", (_engineering, TeamRole.Lead));
        await _mona.AssignAsync(_task, _mona.Id);
        await AskAsync(_sara, true);

        await _mona.HandOffAsync(_task, _engineering);

        TaskDetail handed = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, true), (handed.Status, Assert.Single(handed.DecisionRequests!).IsWaiting));

        await _workspace.Server.Api<IIntakeService>(lead.Browser).DeclineAsync(new DeclineForm { TaskId = _task, Reason = "Not ours." }, Ct);

        TaskDetail declined = await DetailAsync();
        Assert.Equal((WorkStatus.Rejected, false), (declined.Status, Assert.Single(declined.DecisionRequests!).IsOpen));
    }

    [Fact]
    public async Task A_review_that_approves_does_not_complete_a_task_while_a_required_decision_is_open()
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar, true);
        Assert.Equal(WorkStatus.AwaitingDecision, (await DetailAsync()).Status);

        await ApproveAsync(_sara);
        TaskDetail held = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, ReviewOutcome.Approved), (held.Status, held.Review!.Outcome));
        await DecideAsync(_omar, DecisionOutcome.RevisionAsked);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        await WithdrawAsync();

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Theory]
    [InlineData(DecisionOutcome.Answered)]
    [InlineData(DecisionOutcome.Declined)]
    public async Task Deciding_the_last_required_request_of_an_approved_task_completes_it(DecisionOutcome outcome)
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar, true);
        await ApproveAsync(_sara);

        await DecideAsync(_omar, outcome);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_that_approves_completes_a_task_and_withdraws_a_request_that_is_not_required()
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar);

        await ApproveAsync(_sara);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, false), (detail.Status, Assert.Single(detail.DecisionRequests!).IsOpen));
    }

    [Fact]
    public async Task A_task_shows_Awaiting_decision_over_its_review_and_a_review_that_sends_the_work_back_over_that()
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar);
        Assert.Equal(WorkStatus.AwaitingDecision, (await DetailAsync()).Status);
        await DecideAsync(_omar, DecisionOutcome.Answered);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        await AskAsync(_omar);

        await VerdictAsync(_sara, Verdict.RequestChanges);

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        Assert.True((await DetailAsync()).DecisionRequests![1].IsWaiting);
        await DecideAsync(_omar, DecisionOutcome.Answered);
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
    }

    [Theory]
    [InlineData(DecisionOutcome.Answered, false)]
    [InlineData(DecisionOutcome.RevisionAsked, true)]
    public async Task Asking_again_without_Required_on_an_approved_task_leaves_completing_it_to_a_person(DecisionOutcome outcome, bool isOpen)
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar, true);
        await ApproveAsync(_sara);
        await DecideAsync(_omar, DecisionOutcome.RevisionAsked);
        DecisionRequestForm again = Form(_omar);
        again.DecisionRequestId = (await OnlyAsync(_mona)).Id;
        await _mona.DecisionRequests.AskAsync(again, Ct);

        await DecideAsync(_omar, outcome);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, isOpen), (detail.Status, Assert.Single(detail.DecisionRequests!).IsOpen));
    }

    [Fact]
    public async Task A_decision_never_completes_a_task_approved_while_approval_did_not_complete_it()
    {
        await SetCompletesOnApprovalAsync(false);
        await RequestReviewAsync(_sara);
        await AskAsync(_omar, true);
        await ApproveAsync(_sara);
        await DecideAsync(_omar, DecisionOutcome.Answered);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        await SetCompletesOnApprovalAsync(true);
        await AskAsync(_omar);

        await DecideAsync(_omar, DecisionOutcome.Answered);

        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_request_on_a_task_moved_on_by_hand_after_being_sent_back_shows_Awaiting_decision()
    {
        await RequestReviewAsync(_sara);
        await VerdictAsync(_sara, Verdict.RequestChanges);
        await StatusAsync(WorkStatus.InProgress);

        await AskAsync(_omar);

        Assert.Equal(WorkStatus.AwaitingDecision, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_task_sent_back_and_moved_on_by_hand_shows_the_decision_it_still_waits_for()
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar);
        await VerdictAsync(_sara, Verdict.RequestChanges);

        await StatusAsync(WorkStatus.InProgress);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, true), (detail.Status, Assert.Single(detail.DecisionRequests!).IsWaiting));
    }

    [Fact]
    public async Task Cancelling_the_review_of_a_task_awaiting_a_decision_leaves_it_waiting()
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar);

        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        Assert.Equal(WorkStatus.AwaitingDecision, (await DetailAsync()).Status);
        await DecideAsync(_omar, DecisionOutcome.Answered);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task The_decider_is_told_in_Reviews_for_me_and_the_Author_and_assignee_what_was_decided()
    {
        await _mona.AssignAsync(_task, _sara.Id);
        await AskAsync(_omar);

        InboxItemView asked = Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe));
        Assert.Equal((NoticeKind.DecisionRequested, "Tariq Mansour"), (asked.Kind, asked.Actor.Name));
        Assert.Contains("Sketch the hero", asked.Text);

        await DecideAsync(_omar, DecisionOutcome.Declined);

        Assert.Equal(NoticeKind.ProposalDeclined, Assert.Single(await ItemsAsync(_mona, InboxQueue.Activity)).Kind);
        Assert.Equal(NoticeKind.ProposalDeclined, Assert.Single(await ItemsAsync(_sara, InboxQueue.WaitingOnOthers)).Kind);
        Assert.Empty(await ItemsAsync(_omar, InboxQueue.Activity));
    }

    [Fact]
    public async Task A_decision_recorded_twice_at_the_same_time_is_kept_once()
    {
        await AskAsync(_omar);
        DecideForm form = await DecideFormAsync(_omar, DecisionOutcome.Answered);

        Refusal?[] results = await Task.WhenAll(OutcomeAsync(() => _omar.DecisionRequests.DecideAsync(form, Ct)), OutcomeAsync(() => _omar.DecisionRequests.DecideAsync(form, Ct)));

        Assert.Equal([null, Refusal.DecisionNotWaiting], results.Order());
        Assert.Single(await ItemsAsync(_mona, InboxQueue.Activity));
    }

    [Fact]
    public async Task Completing_a_task_and_asking_a_required_decision_at_the_same_time_never_leaves_it_completed_and_held()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Race {attempt}");
            DecisionRequestForm form = Form(_omar);
            form.TaskId = task;
            form.IsRequired = true;

            await Task.WhenAll(
                OutcomeAsync(() => _mona.DecisionRequests.AskAsync(form, Ct)),
                OutcomeAsync(() => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct)));

            TaskDetail detail = await _mona.Tasks.GetTaskAsync(task, Ct);
            Assert.False(detail.Status == WorkStatus.Done && detail.DecisionRequests!.Any(decision => decision.IsOpen));
        }
    }

    [Fact]
    public async Task The_last_Approve_and_the_decision_at_the_same_time_complete_the_task()
    {
        await RequestReviewAsync(_sara);
        await AskAsync(_omar, true);
        DecideForm decide = await DecideFormAsync(_omar, DecisionOutcome.Answered);

        await Task.WhenAll(ApproveAsync(_sara), _omar.DecisionRequests.DecideAsync(decide, Ct));

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    private static async Task<Refusal?> OutcomeAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    private DecisionRequestForm Form(TestWorkspace.Member decider) => new() { TaskId = _task, Question = "Which style?", DeciderId = decider.Id };

    private async Task RefusedAsync(Refusal refusal, Action<DecisionRequestForm> spoil)
    {
        DecisionRequestForm form = Form(_sara);
        spoil(form);
        await TestWorkspace.AssertRefusedAsync(refusal, () => _mona.DecisionRequests.AskAsync(form, Ct));
    }

    private async Task AskAsync(TestWorkspace.Member decider, bool isRequired = false)
    {
        if (decider.Id == _omar.Id)
        {
            await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which style?", TeamId = _engineering, IsRequired = isRequired }, Ct);
            long id = (await DetailAsync()).DecisionRequests![^1].Id;
            await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = id, TargetId = _omar.Id }, Ct);
            return;
        }

        DecisionRequestForm form = Form(decider);
        form.IsRequired = isRequired;
        await _mona.DecisionRequests.AskAsync(form, Ct);
    }

    private async Task AskWithOptionsAsync(TestWorkspace.Member decider)
    {
        if (decider.Id == _omar.Id)
        {
            DecisionRequestForm teamForm = new() { TaskId = _task, Question = "Which style?", TeamId = _engineering };
            teamForm.Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }];
            await _mona.DecisionRequests.AskAsync(teamForm, Ct);
            long id = (await DetailAsync()).DecisionRequests![^1].Id;
            await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = id, TargetId = _omar.Id }, Ct);
            return;
        }

        DecisionRequestForm form = Form(decider);
        form.Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }];
        await _mona.DecisionRequests.AskAsync(form, Ct);
    }

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<DecisionRequestView> OnlyAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);

    /// <summary>The form the screen of <paramref name="decider" /> would send for the first request waiting on them.</summary>
    private async Task<DecideForm> DecideFormAsync(TestWorkspace.Member decider, DecisionOutcome outcome)
    {
        DecisionRequestView decision = (await DetailAsync()).DecisionRequests!.First(item => item.IsWaiting && item.Rounds[^1].Decider!.Id == decider.Id);
        return new DecideForm
        {
            TaskId = _task,
            DecisionRequestId = decision.Id,
            Version = decision.Version,
            Outcome = outcome,
            Answer = outcome == DecisionOutcome.OptionPicked ? string.Empty : "Go on.",
        };
    }

    private async Task DecideAsync(TestWorkspace.Member decider, DecisionOutcome outcome) =>
        await decider.DecisionRequests.DecideAsync(await DecideFormAsync(decider, outcome), Ct);

    private async Task WithdrawAsync() =>
        await _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = (await OnlyAsync(_mona)).Id }, Ct);

    private Task StatusAsync(WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status }, Ct);

    private async Task RequestReviewAsync(TestWorkspace.Member reviewer)
    {
        if (reviewer.Id == _omar.Id)
        {
            await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { TeamId = _engineering }] }, Ct);
            long deliverableId = (await DetailAsync()).Review!.Deliverables[0].Id;
            await _omar.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = deliverableId, TargetId = _omar.Id }, Ct);
            return;
        }

        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [reviewer.Id] }] }, Ct);
    }

    /// <summary>Sets whether approval completes the tasks of the project, as a lead of the owning team.</summary>
    private async Task SetCompletesOnApprovalAsync(bool isCompleting)
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync(isCompleting ? "Lama Haddad" : "Nora Faris", (_art, TeamRole.Lead));
        await lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = isCompleting }, Ct);
    }

    private Task ApproveAsync(TestWorkspace.Member reviewer) => VerdictAsync(reviewer, Verdict.Approve);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict)
    {
        DeliverableView deliverable = Assert.Single((await DetailAsync()).Review!.Deliverables);
        await reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _task, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = verdict, Comment = "Noted." }, Ct);
    }

    private async Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) =>
        await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync() => _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);

    private async Task DeactivateAsync(TestWorkspace.Member person)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(row => row.Id == person.Id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeactivatedAt, HasanaServer.START), Ct);
    }
}
