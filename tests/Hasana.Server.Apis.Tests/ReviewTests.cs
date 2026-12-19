using Hasana.Application.Activity;
using Hasana.Application.Inbox;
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

public sealed class ReviewTests(PostgresContainer postgres) : IAsyncLifetime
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
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Request_approval_names_the_reviewers_and_puts_the_task_In_review()
    {
        await RequestAsync(_sara, _omar);

        TaskDetail detail = await DetailAsync();
        DeliverableView review = Only(detail);
        Assert.Equal((WorkStatus.InReview, "Mona Al-Saud", ApprovalRule.All, 0, 2, ReviewOutcome.Pending, false),
            (detail.Status, review.Rounds[0].Author.Name, review.Rule, review.Approvals, review.ApprovalsNeeded, review.Outcome, review.IsOver));
        Assert.Equal(["Omar Salem", "Sara Nasser"], NamesOf(review));
        Assert.Equal(["Omar Salem", "Sara Nasser"], review.WaitingOn.Select(person => person.Name));
        Assert.Equal(1, Assert.Single(review.Rounds).Number);
        Assert.Empty(review.Rounds[0].Verdicts);
        Assert.Equal((false, false), (review.CanAnswer, review.CanResubmit));
        Assert.True(Only(await _sara.Tasks.GetTaskAsync(_task, Ct)).CanAnswer);
    }

    [Fact]
    public async Task A_request_names_at_least_one_person_each_once_and_never_the_Author()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => RequestAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateReviewer, () => RequestAsync(_sara, _sara));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => RequestAsync(_sara, _mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson,
            () => _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [TestWorkspace.UNKNOWN_ID] }] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownApprovalRule, () => RequestAsync(((ApprovalRule)9, null), _sara));
        foreach (int? count in new int?[] { null, 0, 3 })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidApprovalCount, () => RequestAsync((ApprovalRule.AtLeast, count), _sara, _omar));

        Assert.Null((await DetailAsync()).Review);
    }

    [Fact]
    public async Task Guests_of_the_tasks_team_and_deactivated_people_are_neither_offered_nor_named()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Gus Farouk", (_art, TeamRole.Guest));
        TestWorkspace.Member gone = await _workspace.AddPersonAsync("Nora Aziz");
        await DeactivateAsync(gone);

        List<long> offered = (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Candidates.Select(person => person.Id).ToList();

        Assert.Contains(_sara.Id, offered);
        Assert.Contains(_huda.Id, offered);
        Assert.DoesNotContain(guest.Id, offered);
        Assert.DoesNotContain(gone.Id, offered);
        Assert.DoesNotContain(_mona.Id, offered);
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => RequestAsync(guest));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => RequestAsync(gone));
    }

    [Fact]
    public async Task Whoever_may_change_a_task_asks_for_its_review_and_nobody_else()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Reviews.RequestApprovalAsync(Form(_task, _huda), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ResubmitAsync(_omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Reviews.GetRequestOptionsAsync(_task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, Round = 1 }, Ct));

        await RequestAsync(_omar);

        Assert.Empty((await _omar.Reviews.GetRequestOptionsAsync(_task, Ct)).Candidates);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Reviews.RequestApprovalAsync(Form(_task, _huda), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => ResubmitAsync(_omar));
    }

    [Fact]
    public async Task A_task_has_one_review_and_a_closed_task_is_reopened_before_it_gets_one()
    {
        await StatusAsync(WorkStatus.Done);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => RequestAsync(_sara));
        await StatusAsync(WorkStatus.InProgress);
        await RequestAsync(_sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewAlreadyRequested, () => RequestAsync(_omar));
    }

    [Theory]
    [InlineData(ApprovalRule.All, null, 3)]
    [InlineData(ApprovalRule.AnyOne, null, 1)]
    [InlineData(ApprovalRule.AtLeast, 2, 2)]
    public async Task The_approval_rule_says_how_many_Approves_close_the_task(ApprovalRule rule, int? asked, int needed)
    {
        await RequestAsync((rule, asked), _sara, _omar, _huda);
        TestWorkspace.Member[] reviewers = [_sara, _omar, _huda];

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
        await RequestAsync((ApprovalRule.AnyOne, null), _sara, _omar);

        foreach (Verdict verdict in new[] { Verdict.RequestChanges, Verdict.Reject, Verdict.Comment })
            await TestWorkspace.AssertRefusedAsync(Refusal.MissingVerdictComment, () => VerdictAsync(_sara, (verdict, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictCommentTooLong,
            () => VerdictAsync(_sara, (Verdict.Comment, new string('a', ReviewVerdict.MAX_COMMENT_LENGTH + 1))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownVerdict, () => VerdictAsync(_sara, ((Verdict)9, "What")));
        await VerdictAsync(_sara, (Verdict.Comment, "  Which hero?  "));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, 0, ReviewOutcome.Pending), (detail.Status, Only(detail).Approvals, detail.Review!.Outcome));
        Assert.Equal(["Omar Salem", "Sara Nasser"], Only(detail).WaitingOn.Select(person => person.Name));
        VerdictView comment = Assert.Single(Only(detail).Rounds[0].Verdicts);
        Assert.Equal((Verdict.Comment, "Which hero?", "Sara Nasser"), (comment.Verdict, comment.Comment, comment.Reviewer.Name));
    }

    [Fact]
    public async Task Any_objection_sends_the_work_back_at_once_and_Reject_outranks_Request_changes()
    {
        await RequestAsync(_sara, _omar, _huda);

        await VerdictAsync(_sara, Verdict.Approve);
        await VerdictAsync(_omar, (Verdict.RequestChanges, "Darker"));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        Assert.True(Only(await _huda.Tasks.GetTaskAsync(_task, Ct)).CanAnswer);

        await VerdictAsync(_huda, (Verdict.Reject, "Start over"));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.ReviewRejected, ReviewOutcome.Rejected), (detail.Status, detail.Review!.Outcome));
        ActivityView entry = (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct))[0];
        Assert.Equal((ActivityKind.StatusChanged, "ChangesRequested", "ReviewRejected", "Huda Karim"), (entry.Kind, entry.From, entry.To, entry.Actor.Name));
    }

    [Fact]
    public async Task A_reviewer_decides_once_a_round_and_only_reviewers_answer()
    {
        long unreviewed = await _mona.QuickAddAsync(_project, "Ink the hero");
        await RequestAsync(_sara, _omar);
        await VerdictAsync(_sara, Verdict.Approve);

        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictAlreadyGiven, () => VerdictAsync(_sara, (Verdict.Reject, "No")));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotAReviewer, () => VerdictAsync(_mona, Verdict.Approve));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoReview,
            () => _mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = unreviewed, Round = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoReview, () => _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = unreviewed }, Ct));
        await VerdictAsync(_sara, (Verdict.Comment, "Nice work"));
    }

    [Fact]
    public async Task Each_resubmission_is_a_numbered_round_asking_the_same_reviewers_with_earlier_verdicts_kept()
    {
        await RequestAsync(_sara, _omar);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewStillPending, () => ResubmitAsync(_mona));
        await VerdictAsync(_sara, (Verdict.RequestChanges, "Darker"));
        Assert.True(Only(await DetailAsync()).CanResubmit);

        await ResubmitAsync(_mona);

        TaskDetail detail = await DetailAsync();
        DeliverableView resubmitted = Only(detail);
        Assert.Equal((WorkStatus.InReview, 0, ReviewOutcome.Pending), (detail.Status, resubmitted.Approvals, resubmitted.Outcome));
        Assert.Equal([1, 2], resubmitted.Rounds.Select(round => round.Number));
        Assert.Equal("Darker", Assert.Single(resubmitted.Rounds[0].Verdicts).Comment);
        Assert.Empty(resubmitted.Rounds[1].Verdicts);
        Assert.Equal(["Omar Salem", "Sara Nasser"], resubmitted.WaitingOn.Select(person => person.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver,
            () => _omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = resubmitted.Id, Round = 1 }, Ct));
    }

    [Fact]
    public async Task Two_resubmissions_at_the_same_time_start_one_round()
    {
        for (int round = 2; round < 7; round++)
        {
            if (round == 2)
                await RequestAsync(_sara);

            long deliverable = Only(await DetailAsync()).Id;
            await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = round - 1, Verdict = Verdict.RequestChanges, Comment = "Again" }, Ct);
            Exception?[] results = await Task.WhenAll(Enumerable.Range(0, 4)
                .Select(_ => Record.ExceptionAsync(() => _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = deliverable }, Ct)).AsTask()));

            Assert.Single(results, result => result is null);
            Assert.All(results.OfType<Exception>(), result => Assert.Equal(Refusal.ReviewStillPending, Assert.IsType<RefusedException>(result).Reason));
            Assert.Equal(round, Only(await DetailAsync()).Rounds.Count);
        }
    }

    [Fact]
    public async Task A_resubmission_leaves_out_reviewers_who_may_no_longer_review()
    {
        await RequestAsync((ApprovalRule.AtLeast, 2), _sara, _omar);
        await VerdictAsync(_sara, (Verdict.RequestChanges, "Darker"));
        await DeactivateAsync(_omar);

        await ResubmitAsync(_mona);

        DeliverableView review = Only(await DetailAsync());
        Assert.Equal(["Sara Nasser"], NamesOf(review));
        Assert.Equal(1, review.ApprovalsNeeded);
        await VerdictAsync(_sara, (Verdict.RequestChanges, "Darker still"));
        await DeactivateAsync(_sara);
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => ResubmitAsync(_mona));
    }

    [Fact]
    public async Task A_reviewer_who_may_change_the_task_does_not_resubmit_it()
    {
        await RequestAsync(_sara);
        await VerdictAsync(_sara, (Verdict.RequestChanges, "Darker"));

        Assert.False(Only(await _sara.Tasks.GetTaskAsync(_task, Ct)).CanResubmit);
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => ResubmitAsync(_sara));
    }

    [Theory]
    [InlineData(Verdict.Reject, Verdict.RequestChanges, WorkStatus.ReviewRejected)]
    [InlineData(Verdict.Approve, Verdict.Approve, WorkStatus.Approved)]
    public async Task Verdicts_given_at_the_same_time_are_all_kept_and_the_strongest_decides(Verdict first, Verdict second, WorkStatus status)
    {
        List<TestWorkspace.Member> reviewers = [_sara, _omar, _huda];
        foreach (string name in new[] { "Dana Omar", "Zaid Mansour", "Lina Haddad" })
            reviewers.Add(await _workspace.AddPersonToAsync(name, (_art, TeamRole.Member)));
        await RequestAsync(reviewers.ToArray());
        long deliverable = Only(await DetailAsync()).Id;

        await Task.WhenAll(reviewers.Select((reviewer, index) =>
            reviewer.Reviews.GiveVerdictAsync(new VerdictForm
            {
                TaskId = _task,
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
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick colours" }, Ct);
        long sibling = await _mona.QuickAddAsync(_project, "Ink the hero");
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));

        await RequestAsync(_omar);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((false, false, false, false, null),
            (detail.CanEdit, detail.CanAssign, detail.CanAddToProject, Only(detail).CanResubmit, detail.ProjectName));
        await _omar.Tasks.GetTaskAsync(subtask, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(sibling, Ct));
        Assert.DoesNotContain(await _omar.Projects.GetProjectsAsync(Ct), project => project.Id == _project);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _omar.RenameAsync(_task, "Mine"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _omar.AssignAsync(_task, _omar.Id));
    }

    [Fact]
    public async Task Reviewers_are_told_in_Reviews_for_me_each_round_and_nobody_else_is()
    {
        await RequestAsync(_sara, _omar);

        foreach (TestWorkspace.Member reviewer in new[] { _sara, _omar })
        {
            InboxItemView item = Assert.Single(await Inbox(reviewer).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
            Assert.Equal((NoticeKind.ReviewRequested, _task, true), (item.Kind, item.TaskId, item.IsNew));
            string expectedActor = reviewer.Id == _omar.Id ? "Tariq Mansour" : "Mona Al-Saud";
            Assert.Equal($"⁨{expectedActor}⁩ asked you to review ⁨Sketch the hero⁩", item.Text);
        }

        Assert.Empty(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Empty(await Inbox(_mona).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await VerdictAsync(_sara, (Verdict.RequestChanges, "Darker"));

        await ResubmitAsync(_mona);

        Assert.Equal(2, (await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        Assert.Contains(await Inbox(_omar).GetQueuesAsync(Ct), queue => queue is { Queue: InboxQueue.ReviewsForMe, NewCount: 2 });
    }

    [Theory]
    [InlineData(WorkStatus.AwaitingDecision)]
    [InlineData(WorkStatus.ChangesRequested)]
    [InlineData(WorkStatus.ReviewRejected)]
    [InlineData(WorkStatus.Approved)]
    public async Task The_statuses_a_review_gives_are_not_set_by_hand_on_a_reviewed_task(WorkStatus status)
    {
        await RequestAsync(_sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusNotSetByHand, () => StatusAsync(status));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo)]
    [InlineData(WorkStatus.InProgress)]
    [InlineData(WorkStatus.Done)]
    public async Task A_task_with_an_open_review_is_not_moved_by_hand_and_cancelling_the_review_ends_its_round_until_resubmitted(WorkStatus status)
    {
        await RequestAsync(_sara, _omar);
        await VerdictAsync(_sara, Verdict.Approve);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(status));
        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, true, 1), (detail.Status, Only(detail).IsOver, Only(detail).Rounds[0].Verdicts.Count));
        Assert.False(Only(await _sara.Tasks.GetTaskAsync(_task, Ct)).CanAnswer);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => VerdictAsync(_sara, (Verdict.Reject, "No")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => VerdictAsync(_omar, (Verdict.Reject, "No")));
        await ResubmitAsync(_mona);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        Assert.True(Only(await _omar.Tasks.GetTaskAsync(_task, Ct)).CanAnswer);
    }

    [Fact]
    public async Task Asking_a_new_round_reopens_an_approved_task_into_review_and_nothing_else_does()
    {
        await RequestAsync(_sara);
        await VerdictAsync(_sara, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.True(Only(await DetailAsync()).CanResubmit);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => StatusAsync(WorkStatus.InProgress));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ResubmitAsync(_omar));

        await ResubmitAsync(_mona);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, 2), (detail.Status, Only(detail).Rounds.Count));
        Assert.True(Only(await _sara.Tasks.GetTaskAsync(_task, Ct)).CanAnswer);
    }

    [Fact]
    public async Task Asking_a_new_round_reopens_a_task_closed_as_rejected_after_a_rejection()
    {
        await RequestAsync(_sara);
        await VerdictAsync(_sara, (Verdict.Reject, "No"));
        await StatusAsync(WorkStatus.Rejected);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => StatusAsync(WorkStatus.InProgress));
        Assert.True(Only(await DetailAsync()).CanResubmit);

        await ResubmitAsync(_mona);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, 2), (detail.Status, Only(detail).Rounds.Count));
    }

    [Fact]
    public async Task A_task_completed_by_hand_is_not_reopened_by_asking_again()
    {
        await RequestAsync(_sara);
        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        await StatusAsync(WorkStatus.Done);

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => ResubmitAsync(_mona));

        Assert.False(Only(await DetailAsync()).CanResubmit);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Work_sent_back_still_hears_its_other_reviewers_and_is_not_taken_up_by_hand()
    {
        await RequestAsync(_sara, _omar, _huda);
        await VerdictAsync(_sara, (Verdict.RequestChanges, "Darker"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(WorkStatus.InProgress));

        await VerdictAsync(_omar, (Verdict.RequestChanges, "Also bigger"));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(WorkStatus.ToDo));
    }

    [Fact]
    public async Task An_objection_after_approval_reopens_the_task()
    {
        await RequestAsync((ApprovalRule.AnyOne, null), _sara, _omar);
        await VerdictAsync(_sara, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);

        await VerdictAsync(_omar, (Verdict.RequestChanges, "Wait"));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_changed_request_asks_the_reviewers_added_and_forgets_those_taken_off()
    {
        await RequestAsync(_sara, _omar);

        await ChangeAsync((ApprovalRule.AtLeast, 1), _sara, _huda);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, ApprovalRule.AtLeast, 1), (detail.Status, Only(detail).Rule, Only(detail).ApprovalsNeeded));
        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Only(detail)));
        Assert.Equal((1, "Mona Al-Saud"), (Only(detail).Rounds.Count, Only(detail).Rounds[0].Author.Name));
        Assert.Single(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
        Assert.Empty(await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Contains(await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct), entry => entry.Kind == ActivityKind.ReviewChanged);
    }

    [Fact]
    public async Task Only_the_Approves_of_the_changed_reviewers_count_but_every_objection_stays()
    {
        await RequestAsync(_sara, _omar, _huda);
        await VerdictAsync(_sara, Verdict.Approve);

        await ChangeAsync((ApprovalRule.All, null), _omar, _huda);
        Assert.Equal((WorkStatus.InReview, 0), ((await DetailAsync()).Status, Only(await DetailAsync()).Approvals));
        await VerdictAsync(_omar, (Verdict.RequestChanges, "Darker"));
        await ChangeAsync((ApprovalRule.All, null), _huda);

        Assert.Equal((WorkStatus.ChangesRequested, ReviewOutcome.ChangesRequested), ((await DetailAsync()).Status, (await DetailAsync()).Review!.Outcome));
        await ResubmitAsync(_mona);
        await VerdictAsync(_huda, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_change_that_leaves_enough_Approves_approves_the_task()
    {
        await RequestAsync(_sara, _omar);
        await VerdictAsync(_sara, Verdict.Approve);

        await ChangeAsync((ApprovalRule.All, null), _sara);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.False((await DetailAsync()).Review!.CanCancel);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => ChangeAsync((ApprovalRule.All, null), _omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => _mona.Reviews.CancelRequestAsync(_task, Ct));
    }

    [Fact]
    public async Task A_request_is_changed_by_whoever_may_change_the_task_and_does_not_review_it()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NoReview, () => ChangeAsync((ApprovalRule.All, null), _sara));
        await RequestAsync(_sara, _omar);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => _sara.Reviews.ChangeRequestAsync(Form(_task, _omar), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Reviews.ChangeRequestAsync(Form(_task, _sara), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Reviews.CancelRequestAsync(_task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => ChangeAsync((ApprovalRule.All, null), _mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => ChangeAsync((ApprovalRule.All, null)));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidApprovalCount, () => ChangeAsync((ApprovalRule.AtLeast, 2), _sara));
        WorkReviewView review = (await DetailAsync()).Review!;
        Assert.Equal((true, true, 2), (review.CanChange, review.CanCancel, Only(await DetailAsync()).Reviewers.Count));
        WorkReviewView saraView = (await _sara.Tasks.GetTaskAsync(_task, Ct)).Review!;
        Assert.Equal((false, true), (saraView.CanChange, saraView.CanCancel));
        await _sara.Reviews.CancelRequestAsync(_task, Ct);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_cancelled_request_hears_nobody_keeps_its_verdicts_and_can_be_asked_again()
    {
        await RequestAsync(_sara, _omar);
        await VerdictAsync(_sara, Verdict.Approve);

        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, true, 1), (detail.Status, Only(detail).IsOver, Only(detail).Rounds[0].Verdicts.Count));
        Assert.Equal((true, true, false), (Only(detail).CanResubmit, detail.Review!.CanChange, detail.Review.CanCancel));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => _mona.Reviews.CancelRequestAsync(_task, Ct));
        await ChangeAsync((ApprovalRule.All, null), _huda);
        Assert.Empty(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));

        await ResubmitAsync(_mona);

        Assert.Equal((WorkStatus.InReview, 2), ((await DetailAsync()).Status, Only(await DetailAsync()).Rounds.Count));
        Assert.Single(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
    }

    [Theory]
    [InlineData(Verdict.Approve, NoticeKind.ReviewApproved, "⁨Omar Salem⁩ approved ⁨Sketch the hero⁩")]
    [InlineData(Verdict.RequestChanges, NoticeKind.ReviewChangesRequested, "⁨Omar Salem⁩ requested changes to ⁨Sketch the hero⁩")]
    [InlineData(Verdict.Reject, NoticeKind.ReviewRejected, "⁨Omar Salem⁩ rejected ⁨Sketch the hero⁩")]
    [InlineData(Verdict.Comment, NoticeKind.ReviewCommented, "⁨Omar Salem⁩ commented on the review of ⁨Sketch the hero⁩")]
    public async Task The_assignee_is_told_of_each_verdict(Verdict verdict, NoticeKind kind, string text)
    {
        await _mona.AssignAsync(_task, _sara.Id);
        await RequestAsync(_omar);

        await VerdictAsync(_omar, (verdict, "Words"));

        InboxItemView item = Assert.Single(await Inbox(_sara).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((kind, _task, text), (item.Kind, item.TaskId, item.Text));
        Assert.Empty(await Inbox(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Empty(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task The_Author_is_told_of_a_verdict_while_nobody_is_assigned()
    {
        await RequestAsync(_omar);

        await VerdictAsync(_omar, Verdict.Approve);

        Assert.Equal(NoticeKind.ReviewApproved, Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.Activity, Ct)).Kind);
    }

    [Fact]
    public async Task Lists_say_which_tasks_have_a_review()
    {
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick colours" }, Ct);
        await _mona.Reviews.RequestApprovalAsync(Form(subtask, _sara), Ct);
        await RequestAsync(_sara);

        ProjectDetail project = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);

        Assert.True(Assert.Single(project.Sections.SelectMany(section => section.Tasks)).IsReviewed);
        Assert.True(Assert.Single((await DetailAsync()).Subtasks).IsReviewed);
    }

    private static RequestApprovalForm Form(long taskId, params TestWorkspace.Member[] reviewers) =>
        new() { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] };

    private static DeliverableView Only(TaskDetail detail) => Assert.Single(detail.Review!.Deliverables);

    private static IEnumerable<string> NamesOf(DeliverableView deliverable) => deliverable.Reviewers.Select(reviewer => reviewer.Person.Name);

    /// <summary>Asks for the next round of the task's first deliverable.</summary>
    private async Task ResubmitAsync(TestWorkspace.Member member) =>
        await member.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = await DeliverableIdAsync() }, Ct);

    private async Task<long> DeliverableIdAsync() => (await DetailAsync()).Review?.Deliverables[0].Id ?? 0;

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private Task RequestAsync(params TestWorkspace.Member[] reviewers) => RequestWithAsync((ApprovalRule.All, null), reviewers);

    private Task RequestAsync((ApprovalRule Rule, int? Asked) terms, params TestWorkspace.Member[] reviewers) => RequestWithAsync(terms, reviewers);

    private async Task RequestWithAsync((ApprovalRule Rule, int? Asked) terms, params TestWorkspace.Member[] reviewers)
    {
        bool isOmar = reviewers.Any(reviewer => reviewer.Id == _omar.Id);
        RequestApprovalForm form = Form(_task, reviewers.Where(reviewer => reviewer.Id != _omar.Id).ToArray());
        form.Deliverables[0].TeamId = isOmar ? _engineering : null;
        form.Deliverables[0].Rule = terms.Rule;
        form.Deliverables[0].ApprovalsAsked = terms.Asked;
        await _mona.Reviews.RequestApprovalAsync(form, Ct);
        if (isOmar)
            await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = await DeliverableIdAsync(), TargetId = _omar.Id }, Ct);
    }

    private async Task ChangeAsync((ApprovalRule Rule, int? Asked) terms, params TestWorkspace.Member[] reviewers)
    {
        DeliverableView? existing = (await DetailAsync()).Review?.Deliverables.SingleOrDefault();
        bool isOmar = existing is not null && reviewers.Any(reviewer => reviewer.Id == _omar.Id) && existing.Reviewers.All(r => r.Person.Id != _omar.Id);
        RequestApprovalForm form = Form(_task, isOmar ? reviewers.Where(reviewer => reviewer.Id != _omar.Id).ToArray() : reviewers);
        form.Deliverables[0].Id = existing?.Id;
        form.Deliverables[0].TeamId = isOmar ? _engineering : null;
        form.Deliverables[0].Rule = terms.Rule;
        form.Deliverables[0].ApprovalsAsked = terms.Asked;
        await _mona.Reviews.ChangeRequestAsync(form, Ct);
        if (isOmar)
            await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = existing!.Id, TargetId = _omar.Id }, Ct);
    }

    private Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict) => VerdictAsync(reviewer, (verdict, string.Empty));

    /// <summary>Gives a verdict on the latest round, as a screen showing the task now would.</summary>
    private async Task VerdictAsync(TestWorkspace.Member reviewer, (Verdict Verdict, string Comment) answer)
    {
        DeliverableView deliverable = Only(await DetailAsync());
        await reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _task, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = answer.Verdict, Comment = answer.Comment }, Ct);
    }

    private Task StatusAsync(WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status }, Ct);

    private async Task DeactivateAsync(TestWorkspace.Member person)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(row => row.Id == person.Id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeactivatedAt, HasanaServer.START), Ct);
    }

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
