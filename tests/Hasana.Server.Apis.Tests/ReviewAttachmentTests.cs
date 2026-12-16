using System.Net;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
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

namespace Hasana.Server.Apis.Tests;

/// <summary>Files and links on the rounds of a task's reviews, and what changing them does to the approvals given.</summary>
public sealed class ReviewAttachmentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _engLead = null!;
    private TestWorkspace.Member _huda = null!;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_engineering, TeamRole.Lead));
        _huda = await _workspace.AddPersonAsync("Huda Karim");
        _project = await _mona.CreateProjectAsync("Reorganisation", (art, ProjectVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_rounds_files_are_listed_on_it_read_by_its_reviewers_and_recorded()
    {
        await RequestAsync(Asked(_omar));

        long id = await AddAsync(_mona);

        DeliverableView deliverable = await DeliverableAsync();
        Assert.True(deliverable.CanAttach);
        AttachmentView listed = Assert.Single(deliverable.Rounds[^1].Attachments!);
        Assert.Equal((id, "hero.png", true), (listed.Id, listed.Name, listed.CanRemove));
        Assert.Empty((await DetailAsync()).Attachments!);
        Assert.Equal(HttpStatusCode.OK, await Files(_omar).DownloadStatusAsync(id));
        Assert.Equal(HttpStatusCode.NotFound, await Files(_huda).DownloadStatusAsync(id));
        Assert.False((await DeliverableAsync(_omar)).CanAttach);
        Assert.Contains(ActivityKind.ReviewAttachmentAdded, await HistoryAsync());

        await Files(_sara).Service.RemoveAsync(id, Ct);

        Assert.Empty((await DeliverableAsync()).Rounds[^1].Attachments!);
        Assert.Contains(ActivityKind.ReviewAttachmentRemoved, await HistoryAsync());
    }

    [Fact]
    public async Task A_file_restored_to_a_round_returns_without_touching_the_approvals_given_while_it_was_missing()
    {
        await RequestAsync(Asked(_sara, _omar));
        long id = await AddAsync(_mona);
        await Files(_mona).Service.RemoveAsync(id, Ct);
        await VerdictAsync(_sara, Verdict.Approve);
        DeliverableView before = await DeliverableAsync();

        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = id }, Ct);

        DeliverableView after = await DeliverableAsync();
        Assert.Equal(["hero.png"], after.Rounds[^1].Attachments!.Select(file => file.Name));
        Assert.Equal((before.Approvals, before.Outcome), (after.Approvals, after.Outcome));
        Assert.Equal(before.WaitingOn.Select(person => person.Id), after.WaitingOn.Select(person => person.Id));
        Assert.Equal(1, after.Approvals);
        Assert.DoesNotContain(after.Rounds[^1].Verdicts, verdict => verdict.IsStale);
    }

    [Fact]
    public async Task A_round_takes_links()
    {
        await RequestAsync(Asked(_omar));

        await Files(_mona).Service.AddLinkAsync(new NewLinkForm { Place = await RoundAsync(), Url = "https://drive.example/hero" }, Ct);

        Assert.Equal("https://drive.example/hero", Assert.Single((await DeliverableAsync()).Rounds[^1].Attachments!).Address);
    }

    [Theory]
    [InlineData(ApprovalRule.All, false)]
    [InlineData(ApprovalRule.All, true)]
    [InlineData(ApprovalRule.AnyOne, false)]
    [InlineData(ApprovalRule.AnyOne, true)]
    [InlineData(ApprovalRule.AtLeast, false)]
    [InlineData(ApprovalRule.AtLeast, true)]
    public async Task A_file_added_after_approval_makes_it_stale_and_the_project_says_whether_it_still_counts(ApprovalRule rule, bool isKept)
    {
        await SetRulesAsync(isKept);
        TestWorkspace.Member[] reviewers = [_sara, _omar, _lina];
        DeliverableForm form = Asked(reviewers);
        form.Rule = rule;
        form.ApprovalsAsked = rule == ApprovalRule.AtLeast ? 2 : null;
        await RequestAsync(form);
        int needed = rule switch { ApprovalRule.All => 3, ApprovalRule.AtLeast => 2, _ => 1 };
        foreach (TestWorkspace.Member reviewer in reviewers.Take(needed))
            await VerdictAsync(reviewer, Verdict.Approve);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);

        await AddAsync(_mona);

        TaskDetail detail = await DetailAsync();
        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal(
            isKept ? (WorkStatus.InProgress, ReviewOutcome.Approved, needed) : (WorkStatus.InReview, ReviewOutcome.Pending, 0),
            (detail.Status, deliverable.Outcome, deliverable.Approvals));
        Assert.Equal(isKept ? 0 : 3, deliverable.WaitingOn.Count);
        Assert.All(deliverable.Rounds[^1].Verdicts, verdict => Assert.True(verdict.IsStale));
        Assert.All(deliverable.Reviewers.Where(view => view.IsApprovedBeforeChange), view => Assert.Equal(isKept ? Verdict.Approve : null, view.Standing));
        Assert.Equal(needed, deliverable.Reviewers.Count(view => view.IsApprovedBeforeChange));
        foreach (TestWorkspace.Member reviewer in reviewers)
            Assert.Equal(isKept ? 1 : 2, (await RequestsAsync(reviewer)).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reviewer_whose_approval_is_stale_may_answer_again(bool isKept)
    {
        await SetRulesAsync(isKept);
        await RequestAsync(Asked(_sara, _omar));
        await VerdictAsync(_sara, Verdict.Approve);
        await AddAsync(_mona);
        Assert.True((await DeliverableAsync(_sara)).CanAnswer);
        Assert.Equal(isKept ? 1 : 0, (await DeliverableAsync()).Approvals);
        Assert.Equal(isKept ? 1 : 2, (await RequestsAsync(_sara)).Count);
        Assert.Single(await RequestsAsync(_omar));

        await VerdictAsync(_sara, Verdict.RequestChanges);

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((ReviewOutcome.ChangesRequested, 0, WorkStatus.ChangesRequested), (deliverable.Outcome, deliverable.Approvals, (await DetailAsync()).Status));
    }

    [Fact]
    public async Task A_stale_approval_given_again_counts()
    {
        await RequestAsync(Asked(_sara, _omar));
        await VerdictAsync(_sara, Verdict.Approve);
        await AddAsync(_mona);

        await VerdictAsync(_sara, Verdict.Approve);

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((1, false), (deliverable.Approvals, deliverable.Reviewers.Single(view => view.Person.Id == _sara.Id).IsApprovedBeforeChange));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictAlreadyGiven, () => VerdictAsync(_sara, Verdict.Approve));
    }

    [Theory]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested)]
    [InlineData(Verdict.Reject, WorkStatus.ReviewRejected)]
    public async Task An_objection_does_not_go_stale(Verdict objection, WorkStatus status)
    {
        await RequestAsync(Asked(_sara, _omar));
        await VerdictAsync(_sara, objection);

        await AddAsync(_mona);

        Assert.Equal((status, objection, false), ((await DetailAsync()).Status, (await DeliverableAsync()).Reviewers.Single(view => view.Person.Id == _sara.Id).Standing,
            Assert.Single((await DeliverableAsync()).Rounds[^1].Verdicts).IsStale));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictAlreadyGiven, () => VerdictAsync(_sara, Verdict.Approve));
    }

    [Fact]
    public async Task Taking_a_file_off_also_makes_an_approval_stale()
    {
        await RequestAsync(Asked(_sara, _omar));
        long id = await AddAsync(_mona);
        await VerdictAsync(_sara, Verdict.Approve);

        await Files(_mona).Service.RemoveAsync(id, Ct);

        Assert.Equal(0, (await DeliverableAsync()).Approvals);
        Assert.Equal(2, (await RequestsAsync(_sara)).Count);
    }

    [Fact]
    public async Task A_required_reviewers_stale_approval_is_asked_for_again()
    {
        await _lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false, RequiredReviewerIds = [_huda.Id] }, Ct);
        DeliverableForm form = Asked(_sara);
        form.Rule = ApprovalRule.AnyOne;
        await RequestAsync(form);
        await VerdictAsync(_huda, Verdict.Approve);
        await VerdictAsync(_sara, Verdict.Approve);

        await AddAsync(_mona);

        Assert.Equal([_sara.Id, _huda.Id], (await DeliverableAsync()).WaitingOn.Select(person => person.Id).Order());
    }

    [Fact]
    public async Task An_approval_of_files_that_changed_since_the_reviewer_saw_them_is_refused()
    {
        await RequestAsync(Asked(_sara, _omar));
        DeliverableView seen = await DeliverableAsync(_sara);
        await AddAsync(_mona);

        VerdictForm form = VerdictOn(seen, Verdict.Approve);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewAttachmentsChanged, () => _sara.Reviews.GiveVerdictAsync(form, Ct));
        await _sara.Reviews.GiveVerdictAsync(VerdictOn(seen, Verdict.Comment), Ct);
        await _sara.Reviews.GiveVerdictAsync(VerdictOn(seen, Verdict.RequestChanges), Ct);
    }

    [Fact]
    public async Task A_round_is_changed_by_whoever_may_change_the_task_but_none_of_its_reviewers()
    {
        await RequestAsync(Asked(_sara, _omar));
        long id = await AddAsync(_mona);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => AddAsync(_sara));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => Files(_sara).Service.RemoveAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AddAsync(_omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Files(_omar).Service.RemoveAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => AddAsync(_huda));
        Assert.False(Assert.Single((await DeliverableAsync(_sara)).Rounds[^1].Attachments!).CanRemove);
        Assert.Equal(HttpStatusCode.OK, await Files(_mona).DownloadStatusAsync(id));
    }

    [Fact]
    public async Task Only_the_current_round_takes_files_and_a_new_round_starts_without_them()
    {
        await RequestAsync(Asked(_sara));
        long id = await AddAsync(_mona);
        AttachmentPlace first = await RoundAsync();
        await VerdictAsync(_sara, Verdict.RequestChanges);
        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = first.DeliverableId!.Value }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => Files(_mona).UploadAsync(first, "late.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => Files(_mona).Service.RemoveAsync(id, Ct));

        IReadOnlyList<ReviewRoundView> rounds = (await DeliverableAsync()).Rounds;
        Assert.Equal((id, false), (Assert.Single(rounds[0].Attachments!).Id, rounds[0].Attachments![0].CanRemove));
        Assert.Empty(rounds[1].Attachments!);
    }

    [Fact]
    public async Task A_round_ended_by_a_status_set_by_hand_takes_no_files()
    {
        await RequestAsync(Asked(_sara));
        AttachmentPlace round = await RoundAsync();
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => Files(_mona).UploadAsync(round, "late.png"));
    }

    [Fact]
    public async Task A_task_closed_by_an_approval_keeps_its_rounds_as_they_were()
    {
        await RequestAsync(Asked(_sara));
        long id = await AddAsync(_mona);
        AttachmentPlace round = await RoundAsync();
        await VerdictAsync(_sara, Verdict.Approve);
        WorkStatus closed = (await DetailAsync()).Status;

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => Files(_mona).UploadAsync(round, "late.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => Files(_mona).Service.RemoveAsync(id, Ct));

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((closed, false, false), ((await DetailAsync()).Status, deliverable.CanAttach, Assert.Single(deliverable.Rounds[^1].Attachments!).CanRemove));
    }

    [Fact]
    public async Task A_deliverable_that_holds_files_stays_on_the_request()
    {
        DeliverableForm code = Asked(_sara);
        code.Name = "Code";
        DeliverableForm video = Asked(_omar);
        video.Name = "Video";
        await RequestAsync(code, video);
        DeliverableView held = (await DetailAsync()).Review!.Deliverables[1];
        await Files(_mona).UploadAsync(new AttachmentPlace { TaskId = _task, DeliverableId = held.Id, Round = 1 }, "take.mp4");
        code.Id = (await DetailAsync()).Review!.Deliverables[0].Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableHasAttachments,
            () => _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [code] }, Ct));
    }

    [Fact]
    public async Task A_deliverable_whose_file_was_taken_off_stays_on_the_request_until_the_file_is_purged_and_the_file_can_be_restored()
    {
        DeliverableForm code = Asked(_sara);
        code.Name = "Code";
        DeliverableForm video = Asked(_omar);
        video.Name = "Video";
        await RequestAsync(code, video);
        DeliverableView held = (await DetailAsync()).Review!.Deliverables[1];
        long file = await Files(_mona).UploadAsync(new AttachmentPlace { TaskId = _task, DeliverableId = held.Id, Round = 1 }, "take.mp4");
        await Files(_mona).Service.RemoveAsync(file, Ct);
        code.Id = (await DetailAsync()).Review!.Deliverables[0].Id;
        RequestApprovalForm withoutVideo = new() { TaskId = _task, Deliverables = [code] };

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableHasAttachments, () => _mona.Reviews.ChangeRequestAsync(withoutVideo, Ct));

        TestWorkspace.Member admin = await _workspace.AddAdminAsync("Amal Admin");
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(admin.Browser);
        Assert.Contains(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Attachment && item.Id == file);
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = file }, Ct);
        Assert.Equal("take.mp4", Assert.Single((await DetailAsync()).Review!.Deliverables[1].Rounds[^1].Attachments!).Name);
    }

    [Fact]
    public async Task An_approval_given_while_a_file_is_added_never_counts_for_the_new_files()
    {
        await RequestAsync(Asked(_sara, _omar));
        DeliverableView seen = await DeliverableAsync(_sara);

        await Task.WhenAll(AddAsync(_mona), IgnoringRefusalAsync(() => _sara.Reviews.GiveVerdictAsync(VerdictOn(seen, Verdict.Approve), Ct)));

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((0, 1), (deliverable.Approvals, deliverable.Rounds[^1].Attachments!.Count));
    }

    [Fact]
    public async Task A_decisions_round_takes_files_from_whoever_may_change_the_task_but_the_decider()
    {
        await AskAsync(_sara);
        AttachmentPlace round = await DecisionRoundAsync();

        long id = await Files(_mona).UploadAsync(round, "styles.pdf");

        DecisionRequestView decision = await DecisionAsync();
        Assert.True(decision.CanAttach);
        Assert.Equal((id, true), (Assert.Single(decision.Rounds[^1].Attachments!).Id, decision.Rounds[^1].Attachments![0].CanRemove));
        Assert.Equal(HttpStatusCode.OK, await Files(_sara).DownloadStatusAsync(id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotDecide, () => Files(_sara).UploadAsync(round, "mine.pdf"));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotDecide, () => Files(_sara).Service.RemoveAsync(id, Ct));
        Assert.False((await DecisionAsync(_sara)).CanAttach);
    }

    [Fact]
    public async Task An_answer_to_files_that_changed_since_the_decider_saw_them_is_refused_and_an_answered_round_is_kept()
    {
        await AskAsync(_omar);
        AttachmentPlace round = await DecisionRoundAsync();
        DecisionRequestView seen = await DecisionAsync(_omar);
        long id = await Files(_mona).UploadAsync(round, "styles.pdf");
        Assert.Equal(HttpStatusCode.OK, await Files(_omar).DownloadStatusAsync(id));
        DecideForm answer = new() { TaskId = _task, DecisionRequestId = seen.Id, Version = seen.Version, Outcome = DecisionOutcome.Answered, Answer = "Go on." };

        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionChanged, () => _omar.DecisionRequests.DecideAsync(answer, Ct));
        answer.Version = (await DecisionAsync(_omar)).Version;
        await _omar.DecisionRequests.DecideAsync(answer, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotWaiting, () => Files(_mona).UploadAsync(round, "late.pdf"));
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotWaiting, () => Files(_mona).Service.RemoveAsync(id, Ct));
        Assert.Equal(HttpStatusCode.OK, await Files(_omar).DownloadStatusAsync(id));
    }

    private static DeliverableForm Asked(params TestWorkspace.Member[] reviewers) => new() { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() };

    private static async Task IgnoringRefusalAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (RefusedException refused)
        {
            Assert.Equal(Refusal.ReviewAttachmentsChanged, refused.Reason);
        }
    }

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private Task<DeliverableView> DeliverableAsync() => DeliverableAsync(_mona);

    private async Task<DeliverableView> DeliverableAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);

    private async Task<DecisionRequestView> DecisionAsync() => await DecisionAsync(_mona);

    private async Task<DecisionRequestView> DecisionAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);

    private async Task RequestAsync(params DeliverableForm[] deliverables)
    {
        List<int> routeOmar = new();
        for (int index = 0; index < deliverables.Length; index++)
        {
            if (deliverables[index].ReviewerIds.Contains(_omar.Id))
            {
                deliverables[index].ReviewerIds = deliverables[index].ReviewerIds.Where(id => id != _omar.Id).ToList();
                deliverables[index].TeamId = _engineering;
                routeOmar.Add(index);
            }
        }

        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);
        if (routeOmar.Count > 0)
        {
            TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
            foreach (int index in routeOmar)
                await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = detail.Review!.Deliverables[index].Id, TargetId = _omar.Id }, Ct);
        }
    }

    private async Task AskAsync(TestWorkspace.Member decider)
    {
        bool isOmar = decider.Id == _omar.Id;
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which style?", DeciderId = isOmar ? null : decider.Id, TeamId = isOmar ? _engineering : null }, Ct);
        if (isOmar)
        {
            long decisionId = (await DecisionAsync()).Id;
            await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = decisionId, TargetId = _omar.Id }, Ct);
        }
    }

    /// <summary>The place of the current round of the only deliverable.</summary>
    private async Task<AttachmentPlace> RoundAsync()
    {
        DeliverableView deliverable = await DeliverableAsync();
        return new AttachmentPlace { TaskId = _task, DeliverableId = deliverable.Id, Round = deliverable.Rounds[^1].Number };
    }

    private async Task<AttachmentPlace> DecisionRoundAsync()
    {
        DecisionRequestView decision = await DecisionAsync();
        return new AttachmentPlace { TaskId = _task, DecisionRequestId = decision.Id, Round = decision.Rounds[^1].Number };
    }

    private async Task<long> AddAsync(TestWorkspace.Member member) => await Files(member).UploadAsync(await RoundAsync(), "hero.png");

    private VerdictForm VerdictOn(DeliverableView seen, Verdict verdict) =>
        new() { TaskId = _task, DeliverableId = seen.Id, Round = seen.Rounds[^1].Number, Revision = seen.Rounds[^1].Revision, Verdict = verdict, Comment = "Noted" };

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict) =>
        await reviewer.Reviews.GiveVerdictAsync(VerdictOn(await DeliverableAsync(reviewer), verdict), Ct);

    private async Task<IReadOnlyList<InboxItemView>> RequestsAsync(TestWorkspace.Member member) =>
        await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.ReviewsForMe, Ct);

    /// <summary>Leaves approved tasks open, keeping earlier approvals when <paramref name="isKept" />, as a lead of the owning team.</summary>
    private Task SetRulesAsync(bool isKept) =>
        _lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false, ShouldCountStaleApprovals = isKept }, Ct);

    private async Task<IReadOnlyList<ActivityKind>> HistoryAsync() =>
        (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct)).Select(entry => entry.Kind).ToList();
}
