using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class ReviewTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ReorganisationCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ReorganisationCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Request_approval_names_the_reviewers_and_puts_the_task_In_review()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);

        TaskDetail detail = await DetailAsync();
        DeliverableView review = Only(detail);
        Assert.Equal((WorkStatus.InReview, "Mona Al-Saud", ApprovalRule.All, 0, 2, ReviewOutcome.Pending, false),
            (detail.Status, review.Rounds[0].Author.Name, review.Rule, review.Approvals, review.ApprovalsNeeded, review.Outcome, review.IsOver));
        Assert.Equal(["Omar Salem", "Sara Nasser"], NamesOf(review));
        Assert.Equal(["Omar Salem", "Sara Nasser"], review.WaitingOn.Select(person => person.Name));
        Assert.Equal(1, Assert.Single(review.Rounds).Number);
        Assert.Empty(review.Rounds[0].Verdicts);
        Assert.Equal((false, false), (review.CanAnswer, review.CanResubmit));
        Assert.True(Only(await _cast.Sara.Tasks.GetTaskAsync(_cast.TaskId, Ct)).CanAnswer);
    }

    [Fact]
    public async Task A_request_names_at_least_one_person_each_once_and_never_the_Author()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => RequestAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateReviewer, () => RequestAsync(_cast.Sara, _cast.Sara));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => RequestAsync(_cast.Sara, _cast.Mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson,
            () => _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { ReviewerIds = [TestWorkspace.UNKNOWN_ID] }] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownApprovalRule, () => RequestAsync(((ApprovalRule)9, null), _cast.Sara));
        foreach (int? count in new int?[] { null, 0, 3 })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidApprovalCount, () => RequestAsync((ApprovalRule.AtLeast, count), _cast.Sara, _cast.Omar));

        Assert.Null((await DetailAsync()).Review);
    }

    [Fact]
    public async Task Guests_of_the_tasks_team_and_deactivated_people_are_neither_offered_nor_named()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gus Farouk", (_cast.ArtId, TeamRole.Guest));
        TestWorkspace.Member gone = await _cast.Workspace.AddPersonAsync("Nora Aziz");
        await DeactivateAsync(gone);

        List<long> offered = (await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Candidates.Select(person => person.Id).ToList();

        Assert.Contains(_cast.Sara.Id, offered);
        Assert.Contains(_cast.Huda.Id, offered);
        Assert.DoesNotContain(guest.Id, offered);
        Assert.DoesNotContain(gone.Id, offered);
        Assert.DoesNotContain(_cast.Mona.Id, offered);
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => RequestAsync(guest));
        await TestWorkspace.AssertRefusedAsync(Refusal.AskedPersonDeactivated, () => RequestAsync(gone));
    }

    [Fact]
    public async Task Whoever_may_change_a_task_asks_for_its_review_and_nobody_else()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Reviews.RequestApprovalAsync(Form(_cast.TaskId, _cast.Huda), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ResubmitAsync(_cast.Omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _cast.Omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, Round = 1 }, Ct));

        await RequestAsync(_cast.Omar);

        Assert.Empty((await _cast.Omar.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Candidates);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _cast.Omar.Reviews.RequestApprovalAsync(Form(_cast.TaskId, _cast.Huda), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => ResubmitAsync(_cast.Omar));
    }

    [Fact]
    public async Task A_task_has_one_review_and_a_closed_task_is_reopened_before_it_gets_one()
    {
        await StatusAsync(WorkStatus.Done);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => RequestAsync(_cast.Sara));
        await StatusAsync(WorkStatus.InProgress);
        await RequestAsync(_cast.Sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewAlreadyRequested, () => RequestAsync(_cast.Omar));
    }

    [Theory]
    [InlineData(ApprovalRule.All, null, 3)]
    [InlineData(ApprovalRule.AnyOne, null, 1)]
    [InlineData(ApprovalRule.AtLeast, 2, 2)]
    public async Task The_approval_rule_says_how_many_Approves_close_the_task(ApprovalRule rule, int? asked, int needed)
    {
        await RequestAsync((rule, asked), _cast.Sara, _cast.Omar, _cast.Huda);
        TestWorkspace.Member[] reviewers = [_cast.Sara, _cast.Omar, _cast.Huda];

        for (int index = 0; index < needed; index++)
        {
            Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
            await VerdictAsync(reviewers[index], Verdict.Approve);
        }

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, needed, needed, ReviewOutcome.Approved),
            (detail.Status, Only(detail).ApprovalsNeeded, Only(detail).Approvals, detail.Review!.Outcome));
    }

    [Fact]
    public async Task Only_Approves_count_and_Request_changes_Reject_and_Comment_need_a_comment()
    {
        await RequestAsync((ApprovalRule.AnyOne, null), _cast.Sara, _cast.Omar);

        foreach (Verdict verdict in new[] { Verdict.RequestChanges, Verdict.Reject, Verdict.Comment })
            await TestWorkspace.AssertRefusedAsync(Refusal.MissingVerdictComment, () => VerdictAsync(_cast.Sara, (verdict, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictCommentTooLong,
            () => VerdictAsync(_cast.Sara, (Verdict.Comment, new string('a', ReviewVerdict.MAX_COMMENT_LENGTH + 1))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownVerdict, () => VerdictAsync(_cast.Sara, ((Verdict)9, "What")));
        await VerdictAsync(_cast.Sara, (Verdict.Comment, "  Which hero?  "));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, 0, ReviewOutcome.Pending), (detail.Status, Only(detail).Approvals, detail.Review!.Outcome));
        Assert.Equal(["Omar Salem", "Sara Nasser"], Only(detail).WaitingOn.Select(person => person.Name));
        VerdictView comment = Assert.Single(Only(detail).Rounds[0].Verdicts);
        Assert.Equal((Verdict.Comment, "<p dir=\"ltr\">Which hero?</p>", "Sara Nasser"), (comment.Verdict, comment.CommentHtml.Trim(), comment.Reviewer.Name));
    }

    [Fact]
    public async Task Any_objection_sends_the_work_back_at_once_and_Reject_outranks_Request_changes()
    {
        await RequestAsync(_cast.Sara, _cast.Omar, _cast.Huda);

        await VerdictAsync(_cast.Sara, Verdict.Approve);
        await VerdictAsync(_cast.Omar, (Verdict.RequestChanges, "Darker"));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        Assert.True(Only(await _cast.Huda.Tasks.GetTaskAsync(_cast.TaskId, Ct)).CanAnswer);

        await VerdictAsync(_cast.Huda, (Verdict.Reject, "Start over"));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.ReviewRejected, ReviewOutcome.Rejected), (detail.Status, detail.Review!.Outcome));
        ActivityView entry = (await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_cast.TaskId, Ct))[0];
        Assert.Equal((ActivityKind.StatusChanged, "ChangesRequested", "ReviewRejected", "Huda Karim"), (entry.Kind, entry.From, entry.To, entry.Actor.Name));
    }

    [Fact]
    public async Task A_reviewer_decides_once_a_round_and_only_reviewers_answer()
    {
        long unreviewed = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await RequestAsync(_cast.Sara, _cast.Omar);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictAlreadyGiven, () => VerdictAsync(_cast.Sara, (Verdict.Reject, "No")));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotAReviewer, () => VerdictAsync(_cast.Mona, Verdict.Approve));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoReview,
            () => _cast.Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = unreviewed, Round = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoReview, () => _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = unreviewed }, Ct));
        await VerdictAsync(_cast.Sara, (Verdict.Comment, "Nice work"));
    }

    [Fact]
    public async Task Each_resubmission_is_a_numbered_round_asking_the_same_reviewers_with_earlier_verdicts_kept()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewStillPending, () => ResubmitAsync(_cast.Mona));
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Darker"));
        Assert.True(Only(await DetailAsync()).CanResubmit);

        await ResubmitAsync(_cast.Mona);

        TaskDetail detail = await DetailAsync();
        DeliverableView resubmitted = Only(detail);
        Assert.Equal((WorkStatus.InReview, 0, ReviewOutcome.Pending), (detail.Status, resubmitted.Approvals, resubmitted.Outcome));
        Assert.Equal([1, 2], resubmitted.Rounds.Select(round => round.Number));
        Assert.Equal("<p dir=\"ltr\">Darker</p>", Assert.Single(resubmitted.Rounds[0].Verdicts).CommentHtml.Trim());
        Assert.Empty(resubmitted.Rounds[1].Verdicts);
        Assert.Equal(["Omar Salem", "Sara Nasser"], resubmitted.WaitingOn.Select(person => person.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver,
            () => _cast.Omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, DeliverableId = resubmitted.Id, Round = 1 }, Ct));
    }

    [Fact]
    public async Task Two_resubmissions_at_the_same_time_start_one_round()
    {
        for (int round = 2; round < 7; round++)
        {
            if (round == 2)
                await RequestAsync(_cast.Sara);

            long deliverable = Only(await DetailAsync()).Id;
            await _cast.Sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, DeliverableId = deliverable, Round = round - 1, Verdict = Verdict.RequestChanges, Comment = "Again" }, Ct);
            Exception?[] results = await Task.WhenAll(Enumerable.Range(0, 4)
                .Select(_ => Record.ExceptionAsync(() => _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = deliverable }, Ct)).AsTask()));

            Assert.Single(results, result => result is null);
            Assert.All(results.OfType<Exception>(), result => Assert.Equal(Refusal.ReviewStillPending, Assert.IsType<RefusedException>(result).Reason));
            Assert.Equal(round, Only(await DetailAsync()).Rounds.Count);
        }
    }

    [Fact]
    public async Task A_resubmission_leaves_out_reviewers_who_may_no_longer_review()
    {
        await RequestAsync((ApprovalRule.AtLeast, 2), _cast.Sara, _cast.Omar);
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Darker"));
        await DeactivateAsync(_cast.Omar);

        await ResubmitAsync(_cast.Mona);

        DeliverableView review = Only(await DetailAsync());
        Assert.Equal(["Sara Nasser"], NamesOf(review));
        Assert.Equal(1, review.ApprovalsNeeded);
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Darker still"));
        await DeactivateAsync(_cast.Sara);
        await TestWorkspace.AssertRefusedAsync(Refusal.AskedPersonDeactivated, () => ResubmitAsync(_cast.Mona));
    }

    [Fact]
    public async Task A_reviewer_who_may_change_the_task_does_not_resubmit_it()
    {
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Darker"));

        Assert.False(Only(await _cast.Sara.Tasks.GetTaskAsync(_cast.TaskId, Ct)).CanResubmit);
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => ResubmitAsync(_cast.Sara));
    }

    [Theory]
    [InlineData(Verdict.Reject, Verdict.RequestChanges, WorkStatus.ReviewRejected)]
    [InlineData(Verdict.Approve, Verdict.Approve, WorkStatus.Approved)]
    public async Task Verdicts_given_at_the_same_time_are_all_kept_and_the_strongest_decides(Verdict first, Verdict second, WorkStatus status)
    {
        List<TestWorkspace.Member> reviewers = [_cast.Sara, _cast.Omar, _cast.Huda];
        foreach (string name in new[] { "Dana Omar", "Zaid Mansour", "Rana Haddad" })
            reviewers.Add(await _cast.Workspace.AddPersonToAsync(name, (_cast.ArtId, TeamRole.Member)));
        await RequestAsync(reviewers.ToArray());
        long deliverable = Only(await DetailAsync()).Id;

        await Task.WhenAll(reviewers.Select((reviewer, index) =>
            reviewer.Reviews.GiveVerdictAsync(new VerdictForm
            {
                TaskId = _cast.TaskId,
                DeliverableId = deliverable,
                Round = 1,
                Verdict = index == 0 ? first : index == 1 ? second : Verdict.Approve,
                Comment = "Done",
            }, Ct)));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((status, reviewers.Count), (detail.Status, Only(detail).Rounds[0].Verdicts.Count));
    }

    [Fact]
    public async Task A_reviewer_reads_the_task_and_its_subtasks_but_nothing_else_of_a_Private_project_and_changes_nothing()
    {
        long subtask = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _cast.TaskId, Name = "Pick colours" }, Ct);
        long sibling = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct));

        await RequestAsync(_cast.Omar);

        TaskDetail detail = await _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct);
        Assert.Equal((false, false, false, false, null),
            (detail.CanEdit, detail.CanAssign, detail.CanAddToProject, Only(detail).CanResubmit, detail.ProjectName));
        await _cast.Omar.Tasks.GetTaskAsync(subtask, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(sibling, Ct));
        Assert.DoesNotContain(await _cast.Omar.Projects.GetProjectsAsync(Ct), project => project.Id == _cast.ProjectId);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _cast.Omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _cast.TaskId, Status = WorkStatus.Done }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _cast.Omar.RenameAsync(_cast.TaskId, "Mine"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _cast.Omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _cast.Omar.AssignAsync(_cast.TaskId, _cast.Omar.Id));
    }

    [Fact]
    public async Task Reviewers_are_told_in_Reviews_for_me_each_round_and_nobody_else_is()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);

        foreach (TestWorkspace.Member reviewer in new[] { _cast.Sara, _cast.Omar })
        {
            InboxItemView item = Assert.Single(await Inbox(reviewer).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
            Assert.Equal((NoticeKind.ReviewRequested, _cast.TaskId, true), (item.Kind, item.TaskId, item.IsNew));
            string expectedActor = reviewer.Id == _cast.Omar.Id ? "Tariq Mansour" : "Mona Al-Saud";
            Assert.Equal($"⁨{expectedActor}⁩ asked you to review ⁨Sketch the hero⁩", item.Text);
        }

        Assert.Empty(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Empty(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Darker"));

        await ResubmitAsync(_cast.Mona);

        Assert.Equal([true, false], (await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Select(item => item.IsNew));
        Assert.Contains(await Inbox(_cast.Omar).GetQueuesAsync(Ct), queue => queue is { Queue: InboxQueue.ReviewsForMe, NewCount: 1 });
    }

    [Theory]
    [InlineData(WorkStatus.AwaitingDecision)]
    [InlineData(WorkStatus.ChangesRequested)]
    [InlineData(WorkStatus.ReviewRejected)]
    [InlineData(WorkStatus.Approved)]
    public async Task The_statuses_a_review_gives_are_not_set_by_hand_on_a_reviewed_task(WorkStatus status)
    {
        await RequestAsync(_cast.Sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusNotSetByHand, () => StatusAsync(status));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo)]
    [InlineData(WorkStatus.InProgress)]
    [InlineData(WorkStatus.Done)]
    public async Task A_task_with_an_open_review_is_not_moved_by_hand_and_cancelling_the_review_ends_its_round_until_resubmitted(WorkStatus status)
    {
        await RequestAsync(_cast.Sara, _cast.Omar);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(status));
        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, true, 1), (detail.Status, Only(detail).IsOver, Only(detail).Rounds[0].Verdicts.Count));
        Assert.False(Only(await _cast.Sara.Tasks.GetTaskAsync(_cast.TaskId, Ct)).CanAnswer);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => VerdictAsync(_cast.Sara, (Verdict.Reject, "No")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => VerdictAsync(_cast.Omar, (Verdict.Reject, "No")));
        await ResubmitAsync(_cast.Mona);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        Assert.True(Only(await _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct)).CanAnswer);
    }

    [Fact]
    public async Task Asking_a_new_round_reopens_an_approved_task_into_review_and_nothing_else_does()
    {
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.True(Only(await DetailAsync()).CanResubmit);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => StatusAsync(WorkStatus.InProgress));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ResubmitAsync(_cast.Omar));

        await ResubmitAsync(_cast.Mona);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, 2), (detail.Status, Only(detail).Rounds.Count));
        Assert.True(Only(await _cast.Sara.Tasks.GetTaskAsync(_cast.TaskId, Ct)).CanAnswer);
    }

    [Fact]
    public async Task Asking_a_new_round_reopens_a_task_closed_as_rejected_after_a_rejection()
    {
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, (Verdict.Reject, "No"));
        await StatusAsync(WorkStatus.Rejected);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => StatusAsync(WorkStatus.InProgress));
        Assert.True(Only(await DetailAsync()).CanResubmit);

        await ResubmitAsync(_cast.Mona);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, 2), (detail.Status, Only(detail).Rounds.Count));
    }

    [Fact]
    public async Task A_task_completed_by_hand_is_not_reopened_by_asking_again()
    {
        await RequestAsync(_cast.Sara);
        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);
        await StatusAsync(WorkStatus.Done);

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => ResubmitAsync(_cast.Mona));

        Assert.False(Only(await DetailAsync()).CanResubmit);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_task_tells_why_it_is_not_completed_by_hand_only_while_the_service_refuses_it()
    {
        await RequestAsync(_cast.Sara);
        await AssertCompletionAsync(Refusal.ReviewOrDecisionOpen);

        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);
        await AssertCompletionAsync(null);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);

        await AssertCompletionAsync(null);
        Assert.Equal(WorkStatus.ToDo, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Rejected_work_tells_that_it_is_not_completed_and_once_closed_as_Rejected_that_it_is_not_reopened()
    {
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, (Verdict.Reject, "No"));
        await AssertCompletionAsync(Refusal.RejectedWorkNotCompleted);

        await StatusAsync(WorkStatus.InProgress);
        await AssertCompletionAsync(Refusal.RejectedWorkNotCompleted);

        await StatusAsync(WorkStatus.Rejected);
        await AssertCompletionAsync(Refusal.ClosedByReviewNotReopened);
    }

    [Theory]
    [InlineData(true, Refusal.ClosedByReviewNotReopened)]
    [InlineData(false, null)]
    public async Task An_approved_task_is_completed_by_hand_where_approval_does_not_complete_it(bool isCompleting, Refusal? expected)
    {
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = isCompleting }, Ct);
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await AssertCompletionAsync(expected);
    }

    [Fact]
    public async Task Work_sent_back_still_hears_its_other_reviewers_and_is_not_taken_up_by_hand()
    {
        await RequestAsync(_cast.Sara, _cast.Omar, _cast.Huda);
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Darker"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(WorkStatus.InProgress));

        await VerdictAsync(_cast.Omar, (Verdict.RequestChanges, "Also bigger"));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(WorkStatus.ToDo));
    }

    [Fact]
    public async Task An_objection_after_approval_reopens_the_task()
    {
        await RequestAsync((ApprovalRule.AnyOne, null), _cast.Sara, _cast.Omar);
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);

        await VerdictAsync(_cast.Omar, (Verdict.RequestChanges, "Wait"));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_changed_request_asks_the_reviewers_added_and_forgets_those_taken_off()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);

        await ChangeAsync((ApprovalRule.AtLeast, 1), _cast.Sara, _cast.Huda);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, ApprovalRule.AtLeast, 1), (detail.Status, Only(detail).Rule, Only(detail).ApprovalsNeeded));
        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Only(detail)));
        Assert.Equal((1, "Mona Al-Saud"), (Only(detail).Rounds.Count, Only(detail).Rounds[0].Author.Name));
        Assert.Single(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_cast.Sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct));
        Assert.Empty(await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Contains(await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_cast.TaskId, Ct), entry => entry.Kind == ActivityKind.ReviewChanged);
    }

    [Fact]
    public async Task Only_the_Approves_of_the_changed_reviewers_count_but_every_objection_stays()
    {
        await RequestAsync(_cast.Sara, _cast.Omar, _cast.Huda);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await ChangeAsync((ApprovalRule.All, null), _cast.Omar, _cast.Huda);
        Assert.Equal((WorkStatus.InReview, 0), ((await DetailAsync()).Status, Only(await DetailAsync()).Approvals));
        await VerdictAsync(_cast.Omar, (Verdict.RequestChanges, "Darker"));
        await ChangeAsync((ApprovalRule.All, null), _cast.Huda);

        Assert.Equal((WorkStatus.ChangesRequested, ReviewOutcome.ChangesRequested), ((await DetailAsync()).Status, (await DetailAsync()).Review!.Outcome));
        await ResubmitAsync(_cast.Mona);
        await VerdictAsync(_cast.Huda, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_change_that_leaves_enough_Approves_approves_the_task()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await ChangeAsync((ApprovalRule.All, null), _cast.Sara);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.False((await DetailAsync()).Review!.CanCancel);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => ChangeAsync((ApprovalRule.All, null), _cast.Omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct));
    }

    [Fact]
    public async Task A_request_is_changed_by_whoever_may_change_the_task_and_does_not_review_it()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NoReview, () => ChangeAsync((ApprovalRule.All, null), _cast.Sara));
        await RequestAsync(_cast.Sara, _cast.Omar);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => _cast.Sara.Reviews.ChangeRequestAsync(Form(_cast.TaskId, _cast.Omar), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _cast.Omar.Reviews.ChangeRequestAsync(Form(_cast.TaskId, _cast.Sara), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _cast.Omar.Reviews.CancelRequestAsync(_cast.TaskId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => ChangeAsync((ApprovalRule.All, null), _cast.Mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => ChangeAsync((ApprovalRule.All, null)));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidApprovalCount, () => ChangeAsync((ApprovalRule.AtLeast, 2), _cast.Sara));
        WorkReviewView review = (await DetailAsync()).Review!;
        Assert.Equal((true, true, 2), (review.CanChange, review.CanCancel, Only(await DetailAsync()).Reviewers.Count));
        WorkReviewView saraView = (await _cast.Sara.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!;
        Assert.Equal((false, true), (saraView.CanChange, saraView.CanCancel));
        await _cast.Sara.Reviews.CancelRequestAsync(_cast.TaskId, Ct);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_round_sent_back_waits_on_nobody_though_a_reviewer_has_not_answered()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);
        Assert.Equal(2, Only(await DetailAsync()).WaitingOn.Count);

        await _cast.Sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, DeliverableId = Only(await DetailAsync()).Id, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);

        Assert.Empty(Only(await DetailAsync()).WaitingOn);
    }

    [Fact]
    public async Task Who_cancelled_is_told_until_approval_is_asked_for_again()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);
        Assert.Null((await DetailAsync()).Review!.CancelledBy);

        await _cast.Sara.Reviews.CancelRequestAsync(_cast.TaskId, Ct);
        Assert.Equal("Sara Nasser", (await DetailAsync()).Review!.CancelledBy?.Name);
        Assert.Empty(Only(await DetailAsync()).WaitingOn);

        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = Only(await DetailAsync()).Id }, Ct);
        Assert.Null((await DetailAsync()).Review!.CancelledBy);
    }

    [Fact]
    public async Task A_cancelled_request_hears_nobody_keeps_its_verdicts_and_can_be_asked_again()
    {
        await RequestAsync(_cast.Sara, _cast.Omar);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, true, 1), (detail.Status, Only(detail).IsOver, Only(detail).Rounds[0].Verdicts.Count));
        Assert.Equal((true, true, false), (Only(detail).CanResubmit, detail.Review!.CanChange, detail.Review.CanCancel));
        Assert.Equal(_cast.Mona.Id, detail.Review.CancelledBy?.Id);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct));
        await ChangeAsync((ApprovalRule.All, null), _cast.Huda);
        Assert.Empty(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));

        await ResubmitAsync(_cast.Mona);

        Assert.Equal((WorkStatus.InReview, 2), ((await DetailAsync()).Status, Only(await DetailAsync()).Rounds.Count));
        Assert.Single(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
    }

    [Theory]
    [InlineData(Verdict.Approve, NoticeKind.ReviewApproved, "⁨Omar Salem⁩ approved ⁨Sketch the hero⁩")]
    [InlineData(Verdict.RequestChanges, NoticeKind.ReviewChangesRequested, "⁨Omar Salem⁩ requested changes to ⁨Sketch the hero⁩")]
    [InlineData(Verdict.Reject, NoticeKind.ReviewRejected, "⁨Omar Salem⁩ rejected ⁨Sketch the hero⁩")]
    [InlineData(Verdict.Comment, NoticeKind.ReviewCommented, "⁨Omar Salem⁩ commented on the review of ⁨Sketch the hero⁩")]
    public async Task The_assignee_is_told_of_each_verdict(Verdict verdict, NoticeKind kind, string text)
    {
        await _cast.Mona.AssignAsync(_cast.TaskId, _cast.Sara.Id);
        await RequestAsync(_cast.Omar);

        await VerdictAsync(_cast.Omar, (verdict, "Words"));

        InboxItemView item = Assert.Single(await Inbox(_cast.Sara).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((kind, _cast.TaskId, text), (item.Kind, item.TaskId, item.Text));
        Assert.Empty(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Empty(await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task The_Author_is_told_of_a_verdict_while_nobody_is_assigned()
    {
        await RequestAsync(_cast.Omar);

        await VerdictAsync(_cast.Omar, Verdict.Approve);

        Assert.Equal(NoticeKind.ReviewApproved, Assert.Single(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.Activity, Ct)).Kind);
    }

    [Fact]
    public async Task Each_round_keeps_its_Authors_note()
    {
        RequestApprovalForm asked = Form(_cast.TaskId, _cast.Sara);
        asked.Note = " Look at the headline ";
        await _cast.Mona.Reviews.RequestApprovalAsync(asked, Ct);
        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Shorter"));
        ResubmitForm again = new() { TaskId = _cast.TaskId, DeliverableId = await DeliverableIdAsync(), Note = new string('a', ReviewRound.MAX_NOTE_LENGTH + 1) };
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictCommentTooLong, () => _cast.Mona.Reviews.ResubmitAsync(again, Ct));
        again.Note = "Half as long";

        await _cast.Mona.Reviews.ResubmitAsync(again, Ct);

        Assert.Equal(["Look at the headline", "Half as long"], Only(await DetailAsync()).Rounds.Select(round => round.Note));
    }

    [Fact]
    public async Task Lists_say_which_tasks_have_a_review()
    {
        long subtask = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _cast.TaskId, Name = "Pick colours" }, Ct);
        await _cast.Mona.Reviews.RequestApprovalAsync(Form(subtask, _cast.Sara), Ct);
        await RequestAsync(_cast.Sara);

        ProjectDetail project = await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId }, Ct);

        Assert.True(Assert.Single(project.Sections.SelectMany(section => section.Tasks)).IsReviewed);
        Assert.True(Assert.Single((await DetailAsync()).Subtasks).IsReviewed);
    }

    private static RequestApprovalForm Form(long taskId, params TestWorkspace.Member[] reviewers) =>
        new() { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] };

    private static DeliverableView Only(TaskDetail detail) => Assert.Single(detail.Review!.Deliverables);

    private static IEnumerable<string> NamesOf(DeliverableView deliverable) => deliverable.Reviewers.Select(reviewer => reviewer.Person.Name);

    /// <summary>Asks for the next round of the task's first deliverable.</summary>
    private async Task ResubmitAsync(TestWorkspace.Member member) =>
        await member.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = await DeliverableIdAsync() }, Ct);

    private async Task<long> DeliverableIdAsync() => (await DetailAsync()).Review?.Deliverables[0].Id ?? 0;

    private Task<TaskDetail> DetailAsync() => _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct);

    private Task RequestAsync(params TestWorkspace.Member[] reviewers) => RequestWithAsync((ApprovalRule.All, null), reviewers);

    private Task RequestAsync((ApprovalRule Rule, int? Asked) terms, params TestWorkspace.Member[] reviewers) => RequestWithAsync(terms, reviewers);

    private async Task RequestWithAsync((ApprovalRule Rule, int? Asked) terms, params TestWorkspace.Member[] reviewers)
    {
        bool isOmar = reviewers.Any(reviewer => reviewer.Id == _cast.Omar.Id);
        RequestApprovalForm form = Form(_cast.TaskId, reviewers.Where(reviewer => reviewer.Id != _cast.Omar.Id).ToArray());
        form.Deliverables[0].TeamId = isOmar ? _cast.EngineeringId : null;
        form.Deliverables[0].Rule = terms.Rule;
        form.Deliverables[0].ApprovalsAsked = terms.Asked;
        await _cast.Mona.Reviews.RequestApprovalAsync(form, Ct);
        if (isOmar)
            await _cast.EngLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _cast.TaskId, DeliverableId = await DeliverableIdAsync(), TargetId = _cast.Omar.Id }, Ct);
    }

    private async Task ChangeAsync((ApprovalRule Rule, int? Asked) terms, params TestWorkspace.Member[] reviewers)
    {
        DeliverableView? existing = (await DetailAsync()).Review?.Deliverables.SingleOrDefault();
        bool isOmar = existing is not null && reviewers.Any(reviewer => reviewer.Id == _cast.Omar.Id) && existing.Reviewers.All(r => r.Person.Id != _cast.Omar.Id);
        RequestApprovalForm form = Form(_cast.TaskId, isOmar ? reviewers.Where(reviewer => reviewer.Id != _cast.Omar.Id).ToArray() : reviewers);
        form.Deliverables[0].Id = existing?.Id;
        form.Deliverables[0].TeamId = isOmar ? _cast.EngineeringId : null;
        form.Deliverables[0].Rule = terms.Rule;
        form.Deliverables[0].ApprovalsAsked = terms.Asked;
        await _cast.Mona.Reviews.ChangeRequestAsync(form, Ct);
        if (isOmar)
            await _cast.EngLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _cast.TaskId, DeliverableId = existing!.Id, TargetId = _cast.Omar.Id }, Ct);
    }

    private Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict) => VerdictAsync(reviewer, (verdict, string.Empty));

    /// <summary>Gives a verdict on the latest round, as a screen showing the task now would.</summary>
    private async Task VerdictAsync(TestWorkspace.Member reviewer, (Verdict Verdict, string Comment) answer)
    {
        DeliverableView deliverable = Only(await DetailAsync());
        await reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _cast.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = answer.Verdict, Comment = answer.Comment }, Ct);
    }

    private Task StatusAsync(WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _cast.TaskId, Status = status }, Ct);

    /// <summary>Checks that the task tells <paramref name="expected" /> of completing it, or reopening it once closed, and that the service then answers the same.</summary>
    private async Task AssertCompletionAsync(Refusal? expected)
    {
        TaskDetail detail = await DetailAsync();
        Assert.Equal(expected, detail.CompletionRefusal);
        WorkStatus next = detail.Status == WorkStatus.Done ? WorkStatus.ToDo : WorkStatus.Done;
        if (expected is { } reason)
            await TestWorkspace.AssertRefusedAsync(reason, () => StatusAsync(next));
        else
            await StatusAsync(next);
    }

    private async Task DeactivateAsync(TestWorkspace.Member person)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.People.Where(row => row.Id == person.Id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeactivatedAt, HasanaServer.START), Ct);
    }

    private IInboxService Inbox(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IInboxService>(member.Browser);
}
