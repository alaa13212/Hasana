using System.Net;
using System.Text.RegularExpressions;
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
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Files and links on the rounds of a task's reviews, and what changing them does to the approvals given.</summary>
public sealed partial class ReviewAttachmentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ReorganisationCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ReorganisationCast.StartAsync(postgres, hudaRole: null);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_rounds_files_are_listed_on_it_read_by_its_reviewers_and_recorded()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty));

        long id = await AddAsync(_cast.Mona);

        DeliverableView deliverable = await DeliverableAsync();
        Assert.True(deliverable.CanAttach);
        AttachmentView listed = Assert.Single(deliverable.Rounds[^1].Attachments!);
        Assert.Equal((id, "hero.png", true), (listed.Id, listed.Name, listed.CanRemove));
        Assert.Empty((await DetailAsync()).Attachments!);
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Omar).DownloadStatusAsync(id));
        Assert.Equal(HttpStatusCode.NotFound, await Files(_cast.Huda).DownloadStatusAsync(id));
        Assert.False((await DeliverableAsync(_cast.Omar)).CanAttach);
        Assert.Contains(ActivityKind.ReviewAttachmentAdded, await HistoryAsync());

        await Files(_cast.Sara).Service.RemoveAsync(id, Ct);

        Assert.Empty((await DeliverableAsync()).Rounds[^1].Attachments!);
        Assert.Contains(ActivityKind.ReviewAttachmentRemoved, await HistoryAsync());
    }

    [Fact]
    public async Task A_file_restored_to_a_round_returns_without_touching_the_approvals_given_while_it_was_missing()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        long id = await AddAsync(_cast.Mona);
        await Files(_cast.Mona).Service.RemoveAsync(id, Ct);
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        DeliverableView before = await DeliverableAsync();

        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = id }, Ct);

        DeliverableView after = await DeliverableAsync();
        Assert.Equal(["hero.png"], after.Rounds[^1].Attachments!.Select(file => file.Name));
        Assert.Equal((before.Approvals, before.Outcome), (after.Approvals, after.Outcome));
        Assert.Equal(before.WaitingOn.Select(person => person.Id), after.WaitingOn.Select(person => person.Id));
        Assert.Equal(1, after.Approvals);
        Assert.DoesNotContain(after.Rounds[^1].Verdicts, verdict => verdict.IsStale);
    }

    [Fact]
    public async Task A_request_brings_its_files_to_the_first_round_where_its_reviewers_open_them_and_only_there()
    {
        DeliverableForm code = Asked(_cast.Sara);
        code.Name = "Code";
        DeliverableForm video = _cast.ThroughTariqToOmar(string.Empty);
        video.Name = "Video";
        long id = await DraftAsync(_cast.Mona, _cast.TaskId);
        Assert.Equal(HttpStatusCode.NotFound, await Files(_cast.Sara).DownloadStatusAsync(id));
        video.Files = [new DeliverableFile(id, "ignored.png")];

        await _cast.RequestApprovalAsync(code, video);

        TaskDetail detail = await DetailAsync();
        Assert.Empty(detail.Review!.Deliverables[0].Rounds[^1].Attachments!);
        ReviewRoundView round = Assert.Single(detail.Review.Deliverables[1].Rounds);
        Assert.Equal((id, "hero.png", 0), (Assert.Single(round.Attachments!).Id, round.Attachments![0].Name, round.Revision));
        Assert.Empty(detail.Attachments!);
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Omar).DownloadStatusAsync(id));
        Assert.Single(await RequestsAsync(_cast.Sara));
    }

    [Fact]
    public async Task A_request_takes_only_files_its_Author_uploaded_for_the_task_and_did_not_send_yet()
    {
        long other = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Another sketch");
        long elsewhere = await DraftAsync(_cast.Mona, other);
        long someone = await DraftAsync(_cast.Sara, _cast.TaskId);
        long sent = await Files(_cast.Mona).UploadAsync(new AttachmentPlace { TaskId = _cast.TaskId }, "sent.png");
        DeliverableForm form = _cast.ThroughTariqToOmar(string.Empty);

        foreach (long id in new[] { elsewhere, someone, sent })
        {
            form.Files = [new DeliverableFile(id)];
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [form] }, Ct));
        }

        Assert.Null((await DetailAsync()).Review);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => DraftAsync(_cast.Omar, _cast.TaskId));
    }

    [Fact]
    public async Task A_deliverable_added_to_a_request_brings_its_files()
    {
        DeliverableForm code = Asked(_cast.Sara);
        code.Name = "Code";
        await _cast.RequestApprovalAsync(code);
        code.Id = (await DeliverableAsync()).Id;
        DeliverableForm video = Asked(_cast.Lina);
        video.Name = "Video";
        long id = await DraftAsync(_cast.Mona, _cast.TaskId);
        video.Files = [new DeliverableFile(id)];

        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [code, video] }, Ct);

        Assert.Equal(id, Assert.Single((await DetailAsync()).Review!.Deliverables[1].Rounds[^1].Attachments!).Id);
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Lina).DownloadStatusAsync(id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_files_of_every_deliverable_are_read_in_one_and_each_goes_to_its_own(bool isAdding)
    {
        QueryCount queries = new();
        _cast.Workspace.Server.Intercept(queries);
        List<DeliverableForm> parts = [];
        if (isAdding)
        {
            DeliverableForm code = Asked(_cast.Sara);
            code.Name = "Code";
            await _cast.RequestApprovalAsync(code);
            code.Id = (await DeliverableAsync()).Id;
            parts.Add(code);
        }

        List<long> ids = [];
        foreach (string name in new[] { "Video", "Poster", "Banner" })
        {
            DeliverableForm part = Asked(_cast.Lina);
            part.Name = name;
            ids.Add(await DraftAsync(_cast.Mona, _cast.TaskId));
            part.Files = [new DeliverableFile(ids[^1])];
            parts.Add(part);
        }

        RequestApprovalForm form = new() { TaskId = _cast.TaskId, Deliverables = parts };
        await queries.OfAsync(() => isAdding ? _cast.Mona.Reviews.ChangeRequestAsync(form, Ct) : _cast.Mona.Reviews.RequestApprovalAsync(form, Ct));

        Assert.Equal(1, queries.OfPattern(UnsentFilesRead()));
        Assert.Equal(ids, (await DetailAsync()).Review!.Deliverables.TakeLast(ids.Count).Select(deliverable => Assert.Single(deliverable.Rounds[^1].Attachments!).Id));
    }

    [Fact]
    public async Task A_round_takes_links()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty));

        await Files(_cast.Mona).Service.AddLinkAsync(new NewLinkForm { Place = await RoundAsync(), Url = "https://drive.example/hero" }, Ct);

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
        TestWorkspace.Member[] reviewers = [_cast.Sara, _cast.Omar, _cast.Lina];
        DeliverableForm form = _cast.ThroughTariqToOmar(string.Empty, _cast.Sara, _cast.Lina);
        form.Rule = rule;
        form.ApprovalsAsked = rule == ApprovalRule.AtLeast ? 2 : null;
        await _cast.RequestApprovalAsync(form);
        int needed = rule switch { ApprovalRule.All => 3, ApprovalRule.AtLeast => 2, _ => 1 };
        foreach (TestWorkspace.Member reviewer in reviewers.Take(needed))
            await VerdictAsync(reviewer, Verdict.Approve);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);

        await AddAsync(_cast.Mona);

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
            Assert.Equal(isKept ? NoticeKind.ReviewRequested : NoticeKind.ReviewFilesChanged, Assert.Single(await RequestsAsync(reviewer)).Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reviewer_whose_approval_is_stale_may_answer_again(bool isKept)
    {
        await SetRulesAsync(isKept);
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        await AddAsync(_cast.Mona);
        Assert.True((await DeliverableAsync(_cast.Sara)).CanAnswer);
        Assert.Equal(isKept ? 1 : 0, (await DeliverableAsync()).Approvals);
        Assert.Equal(isKept ? NoticeKind.ReviewRequested : NoticeKind.ReviewFilesChanged, Assert.Single(await RequestsAsync(_cast.Sara)).Kind);
        Assert.Single(await RequestsAsync(_cast.Omar));

        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((ReviewOutcome.ChangesRequested, 0, WorkStatus.ChangesRequested), (deliverable.Outcome, deliverable.Approvals, (await DetailAsync()).Status));
    }

    [Fact]
    public async Task A_stale_approval_given_again_counts()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        await AddAsync(_cast.Mona);

        await VerdictAsync(_cast.Sara, Verdict.Approve);

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((1, false), (deliverable.Approvals, deliverable.Reviewers.Single(view => view.Person.Id == _cast.Sara.Id).IsApprovedBeforeChange));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictAlreadyGiven, () => VerdictAsync(_cast.Sara, Verdict.Approve));
    }

    [Theory]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested)]
    [InlineData(Verdict.Reject, WorkStatus.ReviewRejected)]
    public async Task An_objection_does_not_go_stale(Verdict objection, WorkStatus status)
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        await VerdictAsync(_cast.Sara, objection);

        await AddAsync(_cast.Mona);

        Assert.Equal((status, objection, false), ((await DetailAsync()).Status, (await DeliverableAsync()).Reviewers.Single(view => view.Person.Id == _cast.Sara.Id).Standing,
            Assert.Single((await DeliverableAsync()).Rounds[^1].Verdicts).IsStale));
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictAlreadyGiven, () => VerdictAsync(_cast.Sara, Verdict.Approve));
    }

    [Fact]
    public async Task Taking_a_file_off_also_makes_an_approval_stale()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        long id = await AddAsync(_cast.Mona);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await Files(_cast.Mona).Service.RemoveAsync(id, Ct);

        Assert.Equal(0, (await DeliverableAsync()).Approvals);
        InboxItemView told = Assert.Single(await RequestsAsync(_cast.Sara));
        Assert.Equal((NoticeKind.ReviewFilesChanged, true, "\u2068Mona Al-Saud\u2069 changed the files you are asked to review on \u2068Sketch the hero\u2069"), (told.Kind, told.IsNew, told.Text));
        Assert.Equal((false, true), (told.Standing.IsSettled, told.Standing.DueDate is not null));
    }

    [Fact]
    public async Task Changed_files_take_their_round_out_of_the_earlier_item_and_leave_it_with_the_others()
    {
        await SetRulesAsync(isKept: false);
        DeliverableForm code = Asked(_cast.Sara);
        code.Name = "Code";
        DeliverableForm video = Asked(_cast.Sara);
        video.Name = "Video";
        await _cast.RequestApprovalAsync(code, video);
        foreach (DeliverableView asked in (await DetailAsync()).Review!.Deliverables)
            await _cast.Sara.Reviews.GiveVerdictAsync(VerdictOn(asked, Verdict.Approve), Ct);

        await AddToAsync("Code");
        Assert.Equal([(NoticeKind.ReviewFilesChanged, "Code", true, false), (NoticeKind.ReviewRequested, "Video", false, true)], await ToldAsync());

        await AddToAsync("Video");
        Assert.Equal([(NoticeKind.ReviewFilesChanged, "Code", true, false), (NoticeKind.ReviewFilesChanged, "Video", true, false)], await ToldAsync());

        async Task AddToAsync(string name)
        {
            DeliverableView deliverable = (await DetailAsync()).Review!.Deliverables.Single(part => part.Name == name);
            await Files(_cast.Mona).UploadAsync(new AttachmentPlace { TaskId = _cast.TaskId, DeliverableId = deliverable.Id, Round = 1 }, "hero.png");
        }

        async Task<IEnumerable<(NoticeKind, string?, bool, bool)>> ToldAsync() =>
            (await RequestsAsync(_cast.Sara)).OrderBy(item => item.Asked).Select(item => (item.Kind, item.Asked, item.IsNew, item.Standing.IsSettled));
    }

    [Fact]
    public async Task A_required_reviewers_stale_approval_is_asked_for_again()
    {
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = false, RequiredReviewerIds = [_cast.Huda.Id] }, Ct);
        DeliverableForm form = Asked(_cast.Sara);
        form.Rule = ApprovalRule.AnyOne;
        await _cast.RequestApprovalAsync(form);
        await VerdictAsync(_cast.Huda, Verdict.Approve);
        await VerdictAsync(_cast.Sara, Verdict.Approve);

        await AddAsync(_cast.Mona);

        Assert.Equal([_cast.Sara.Id, _cast.Huda.Id], (await DeliverableAsync()).WaitingOn.Select(person => person.Id).Order());
    }

    [Fact]
    public async Task An_approval_of_files_that_changed_since_the_reviewer_saw_them_is_refused()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        DeliverableView seen = await DeliverableAsync(_cast.Sara);
        await AddAsync(_cast.Mona);

        VerdictForm form = VerdictOn(seen, Verdict.Approve);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewedWorkChanged, () => _cast.Sara.Reviews.GiveVerdictAsync(form, Ct));
        await _cast.Sara.Reviews.GiveVerdictAsync(VerdictOn(seen, Verdict.Comment), Ct);
        await _cast.Sara.Reviews.GiveVerdictAsync(VerdictOn(seen, Verdict.RequestChanges), Ct);
    }

    [Fact]
    public async Task A_round_is_changed_by_whoever_may_change_the_task_but_none_of_its_reviewers()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        long id = await AddAsync(_cast.Mona);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => AddAsync(_cast.Sara));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => Files(_cast.Sara).Service.RemoveAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AddAsync(_cast.Omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Files(_cast.Omar).Service.RemoveAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => AddAsync(_cast.Huda));
        Assert.False(Assert.Single((await DeliverableAsync(_cast.Sara)).Rounds[^1].Attachments!).CanRemove);
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Mona).DownloadStatusAsync(id));
    }

    [Fact]
    public async Task Only_the_current_round_takes_files_and_a_new_round_starts_without_them()
    {
        await _cast.RequestApprovalAsync(Asked(_cast.Sara));
        long id = await AddAsync(_cast.Mona);
        AttachmentPlace first = await RoundAsync();
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = first.DeliverableId!.Value }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => Files(_cast.Mona).UploadAsync(first, "late.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => Files(_cast.Mona).Service.RemoveAsync(id, Ct));

        IReadOnlyList<ReviewRoundView> rounds = (await DeliverableAsync()).Rounds;
        Assert.Equal((id, false), (Assert.Single(rounds[0].Attachments!).Id, rounds[0].Attachments![0].CanRemove));
        Assert.Empty(rounds[1].Attachments!);
    }

    [Fact]
    public async Task A_round_ended_by_cancelling_the_review_takes_no_files()
    {
        await _cast.RequestApprovalAsync(Asked(_cast.Sara));
        AttachmentPlace round = await RoundAsync();
        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => Files(_cast.Mona).UploadAsync(round, "late.png"));
    }

    [Fact]
    public async Task A_task_closed_by_an_approval_keeps_its_rounds_as_they_were()
    {
        await _cast.RequestApprovalAsync(Asked(_cast.Sara));
        long id = await AddAsync(_cast.Mona);
        AttachmentPlace round = await RoundAsync();
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        WorkStatus closed = (await DetailAsync()).Status;

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => Files(_cast.Mona).UploadAsync(round, "late.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReviewed, () => Files(_cast.Mona).Service.RemoveAsync(id, Ct));

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((closed, false, false), ((await DetailAsync()).Status, deliverable.CanAttach, Assert.Single(deliverable.Rounds[^1].Attachments!).CanRemove));
    }

    [Fact]
    public async Task A_deliverable_that_holds_files_stays_on_the_request()
    {
        DeliverableForm code = Asked(_cast.Sara);
        code.Name = "Code";
        DeliverableForm video = _cast.ThroughTariqToOmar(string.Empty);
        video.Name = "Video";
        await _cast.RequestApprovalAsync(code, video);
        DeliverableView held = (await DetailAsync()).Review!.Deliverables[1];
        await Files(_cast.Mona).UploadAsync(new AttachmentPlace { TaskId = _cast.TaskId, DeliverableId = held.Id, Round = 1 }, "take.mp4");
        code.Id = (await DetailAsync()).Review!.Deliverables[0].Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableHasAttachments,
            () => _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [code] }, Ct));
    }

    [Fact]
    public async Task A_deliverable_whose_file_was_taken_off_stays_on_the_request_until_the_file_is_purged_and_the_file_can_be_restored()
    {
        DeliverableForm code = Asked(_cast.Sara);
        code.Name = "Code";
        DeliverableForm video = _cast.ThroughTariqToOmar(string.Empty);
        video.Name = "Video";
        await _cast.RequestApprovalAsync(code, video);
        DeliverableView held = (await DetailAsync()).Review!.Deliverables[1];
        long file = await Files(_cast.Mona).UploadAsync(new AttachmentPlace { TaskId = _cast.TaskId, DeliverableId = held.Id, Round = 1 }, "take.mp4");
        await Files(_cast.Mona).Service.RemoveAsync(file, Ct);
        code.Id = (await DetailAsync()).Review!.Deliverables[0].Id;
        RequestApprovalForm withoutVideo = new() { TaskId = _cast.TaskId, Deliverables = [code] };

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableHasAttachments, () => _cast.Mona.Reviews.ChangeRequestAsync(withoutVideo, Ct));

        TestWorkspace.Member admin = await _cast.Workspace.AddAdminAsync("Amal Admin");
        IDeletionService deletion = _cast.Workspace.Server.Api<IDeletionService>(admin.Browser);
        Assert.Contains(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Attachment && item.Id == file);
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = file }, Ct);
        Assert.Equal("take.mp4", Assert.Single((await DetailAsync()).Review!.Deliverables[1].Rounds[^1].Attachments!).Name);
    }

    [Fact]
    public async Task An_approval_given_while_a_file_is_added_never_counts_for_the_new_files()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(string.Empty, _cast.Sara));
        DeliverableView seen = await DeliverableAsync(_cast.Sara);

        await Task.WhenAll(AddAsync(_cast.Mona), IgnoringRefusalAsync(() => _cast.Sara.Reviews.GiveVerdictAsync(VerdictOn(seen, Verdict.Approve), Ct)));

        DeliverableView deliverable = await DeliverableAsync();
        Assert.Equal((0, 1), (deliverable.Approvals, deliverable.Rounds[^1].Attachments!.Count));
    }

    [Fact]
    public async Task A_decisions_round_takes_files_from_whoever_may_change_the_task_but_the_decider()
    {
        await AskAsync(_cast.Sara);
        AttachmentPlace round = await DecisionRoundAsync();

        long id = await Files(_cast.Mona).UploadAsync(round, "styles.pdf");

        DecisionRequestView decision = await DecisionAsync();
        Assert.True(decision.CanAttach);
        Assert.Equal((id, true), (Assert.Single(decision.Rounds[^1].Attachments!).Id, decision.Rounds[^1].Attachments![0].CanRemove));
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Sara).DownloadStatusAsync(id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotDecide, () => Files(_cast.Sara).UploadAsync(round, "mine.pdf"));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotDecide, () => Files(_cast.Sara).Service.RemoveAsync(id, Ct));
        Assert.False((await DecisionAsync(_cast.Sara)).CanAttach);
    }

    [Fact]
    public async Task An_answer_to_files_that_changed_since_the_decider_saw_them_is_refused_and_an_answered_round_is_kept()
    {
        await AskAsync(_cast.Omar);
        AttachmentPlace round = await DecisionRoundAsync();
        DecisionRequestView seen = await DecisionAsync(_cast.Omar);
        long id = await Files(_cast.Mona).UploadAsync(round, "styles.pdf");
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Omar).DownloadStatusAsync(id));
        DecideForm answer = new() { TaskId = _cast.TaskId, DecisionRequestId = seen.Id, Version = seen.Version, Outcome = DecisionOutcome.Answered, Answer = "Go on." };

        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionChanged, () => _cast.Omar.DecisionRequests.DecideAsync(answer, Ct));
        answer.Version = (await DecisionAsync(_cast.Omar)).Version;
        await _cast.Omar.DecisionRequests.DecideAsync(answer, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotWaiting, () => Files(_cast.Mona).UploadAsync(round, "late.pdf"));
        await TestWorkspace.AssertRefusedAsync(Refusal.DecisionNotWaiting, () => Files(_cast.Mona).Service.RemoveAsync(id, Ct));
        Assert.Equal(HttpStatusCode.OK, await Files(_cast.Omar).DownloadStatusAsync(id));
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
            Assert.Equal(Refusal.ReviewedWorkChanged, refused.Reason);
        }
    }

    /// <summary>Uploads a file for a review request on the task with <paramref name="taskId" /> that is not sent yet.</summary>
    private Task<long> DraftAsync(TestWorkspace.Member member, long taskId) => Files(member).UploadAsync(new AttachmentPlace { TaskId = taskId, IsForReviewRequest = true }, "hero.png");

    [GeneratedRegex(@"FROM attachments AS (\w+)\s+WHERE .*\1\.is_draft AND \1\.task_id = ", RegexOptions.Singleline)]
    private static partial Regex UnsentFilesRead();

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_cast.Workspace, member);

    private Task<TaskDetail> DetailAsync() => _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct);

    private Task<DeliverableView> DeliverableAsync() => DeliverableAsync(_cast.Mona);

    private async Task<DeliverableView> DeliverableAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!.Deliverables);

    private async Task<DecisionRequestView> DecisionAsync() => await DecisionAsync(_cast.Mona);

    private async Task<DecisionRequestView> DecisionAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(_cast.TaskId, Ct)).DecisionRequests!);

    private async Task AskAsync(TestWorkspace.Member decider)
    {
        bool isOmar = decider.Id == _cast.Omar.Id;
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, Question = "Which style?", DeciderId = isOmar ? null : decider.Id, TeamId = isOmar ? _cast.EngineeringId : null }, Ct);
        if (isOmar)
        {
            long decisionId = (await DecisionAsync()).Id;
            await _cast.EngLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _cast.TaskId, DecisionRequestId = decisionId, TargetId = _cast.Omar.Id }, Ct);
        }
    }

    /// <summary>The place of the current round of the only deliverable.</summary>
    private async Task<AttachmentPlace> RoundAsync()
    {
        DeliverableView deliverable = await DeliverableAsync();
        return new AttachmentPlace { TaskId = _cast.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds[^1].Number };
    }

    private async Task<AttachmentPlace> DecisionRoundAsync()
    {
        DecisionRequestView decision = await DecisionAsync();
        return new AttachmentPlace { TaskId = _cast.TaskId, DecisionRequestId = decision.Id, Round = decision.Rounds[^1].Number };
    }

    private async Task<long> AddAsync(TestWorkspace.Member member) => await Files(member).UploadAsync(await RoundAsync(), "hero.png");

    private VerdictForm VerdictOn(DeliverableView seen, Verdict verdict) =>
        new() { TaskId = _cast.TaskId, DeliverableId = seen.Id, Round = seen.Rounds[^1].Number, Revision = seen.Rounds[^1].Revision, Verdict = verdict, Comment = "Noted" };

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict) =>
        await reviewer.Reviews.GiveVerdictAsync(VerdictOn(await DeliverableAsync(reviewer), verdict), Ct);

    private async Task<IReadOnlyList<InboxItemView>> RequestsAsync(TestWorkspace.Member member) =>
        await _cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.ReviewsForMe, Ct);

    /// <summary>Leaves approved tasks open, keeping earlier approvals when <paramref name="isKept" />, as a lead of the owning team.</summary>
    private Task SetRulesAsync(bool isKept) =>
        _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = false, ShouldCountStaleApprovals = isKept }, Ct);

    private async Task<IReadOnlyList<ActivityKind>> HistoryAsync() =>
        (await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_cast.TaskId, Ct)).Select(entry => entry.Kind).ToList();
}
