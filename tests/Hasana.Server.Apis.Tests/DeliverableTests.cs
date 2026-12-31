using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class DeliverableTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string CODE = "Code";
    private const string VIDEO = "Video";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ReorganisationCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ReorganisationCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Each_deliverable_has_its_own_reviewers_verdicts_and_rounds()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO));

        await TestWorkspace.AssertRefusedAsync(Refusal.NotAReviewer, () => VerdictAsync(_cast.Sara, (VIDEO, Verdict.Approve)));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewStillPending, () => ResubmitAsync(VIDEO));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);

        TaskDetail detail = await DetailAsync();
        Assert.Equal(WorkStatus.InReview, detail.Status);
        Assert.Equal([CODE, VIDEO], detail.Review!.Deliverables.Select(deliverable => deliverable.Name));
        Assert.Equal((ReviewOutcome.Approved, 1), (Named(detail, CODE).Outcome, Named(detail, CODE).Rounds.Count));
        Assert.Equal((ReviewOutcome.Pending, 2), (Named(detail, VIDEO).Outcome, Named(detail, VIDEO).Rounds.Count));
        Assert.Equal(["Omar Salem"], Named(detail, VIDEO).WaitingOn.Select(person => person.Name));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_Reject_of_one_deliverable_outranks_the_changes_asked_on_another()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.Reject));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);

        await ResubmitAsync(CODE);

        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task An_optional_deliverable_does_not_hold_the_review_up_or_send_the_task_back()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), Optional(_cast.ThroughTariqToOmar(VIDEO)));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.Reject));
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);

        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, ReviewOutcome.Approved, ReviewOutcome.Pending), (detail.Status, detail.Review!.Outcome, Named(detail, VIDEO).Outcome));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_has_a_deliverable_that_is_not_optional_and_names_several_apart()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequiredDeliverable, () => _cast.RequestApprovalAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequiredDeliverable, () => _cast.RequestApprovalAsync(Optional(Asked(CODE, _cast.Sara))));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableName, () => _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar("code ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableNameTooLong, () => _cast.RequestApprovalAsync(Asked(new string('a', Deliverable.MAX_NAME_LENGTH + 1), _cast.Sara)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), Asked(VIDEO)));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), Asked(VIDEO, _cast.Mona)));

        Assert.Null((await DetailAsync()).Review);
    }

    [Fact]
    public async Task Several_deliverables_without_a_name_are_asked_changed_and_asked_again()
    {
        await _cast.RequestApprovalAsync(Asked(string.Empty, _cast.Sara), Asked(" ", _cast.Sara), Asked(CODE, _cast.Sara));
        List<DeliverableView> asked = [.. (await DetailAsync()).Review!.Deliverables];
        Assert.Equal([string.Empty, string.Empty, CODE], asked.Select(deliverable => deliverable.Name));

        DeliverableForm[] changed = [.. asked.Take(2).Select(deliverable => new DeliverableForm { Id = deliverable.Id, ReviewerIds = [_cast.Sara.Id, _cast.Huda.Id] }), Asked(string.Empty, _cast.Sara)];
        await _cast.Mona.Reviews.ChangeRequestAsync(Form(_cast.TaskId, changed), Ct);
        IReadOnlyList<DeliverableView> left = (await DetailAsync()).Review!.Deliverables;
        Assert.Equal([asked[0].Id, asked[1].Id], left.Take(2).Select(deliverable => deliverable.Id));
        Assert.Equal([2, 2, 1], left.Select(deliverable => deliverable.Reviewers.Count));

        await _cast.Sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, DeliverableId = left[1].Id, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = left[1].Id }, Ct);
        Assert.Equal([1, 2, 1], (await DetailAsync()).Review!.Deliverables.Select(deliverable => deliverable.Rounds.Count));
    }

    [Fact]
    public async Task A_person_asked_on_several_deliverables_is_told_once()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO, _cast.Sara));

        Assert.Single(await Inbox(_cast.Sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));

        await ChangeAsync(Asked(CODE, _cast.Sara, _cast.Huda), Asked(VIDEO, _cast.Sara, _cast.Omar, _cast.Huda));

        Assert.Single(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_cast.Sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
    }

    [Fact]
    public async Task A_reviewer_of_one_deliverable_reads_the_task_while_theirs_stands()
    {
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(CODE), Asked(VIDEO, _cast.Huda));

        await _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct);
        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct));
        await ResubmitAsync(VIDEO);
        await _cast.Huda.Tasks.GetTaskAsync(_cast.TaskId, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct));
    }

    [Fact]
    public async Task The_request_is_changed_by_adding_and_removing_deliverables_nobody_answered()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara));
        long code = Named(await DetailAsync(), CODE).Id;

        await ChangeAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((code, "Mona Al-Saud"), (Named(detail, CODE).Id, Named(detail, VIDEO).Rounds[0].Author.Name));
        Assert.Single(await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await ChangeAsync(Asked(CODE, _cast.Sara));
        Assert.Equal([CODE], (await DetailAsync()).Review!.Deliverables.Select(deliverable => deliverable.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverable, () => _cast.Mona.Reviews.ChangeRequestAsync(
            new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { Id = TestWorkspace.UNKNOWN_ID, ReviewerIds = [_cast.Sara.Id] }] }, Ct));
    }

    [Fact]
    public async Task An_answered_deliverable_stays_and_a_sent_back_one_is_not_made_optional()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.RequestChanges));

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableHasVerdicts, () => ChangeAsync(Asked(CODE, _cast.Sara)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableSentBack, () => ChangeAsync(Asked(CODE, _cast.Sara), Optional(Asked(VIDEO, _cast.Omar))));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableSentBack, () => ChangeAsync(Asked(CODE, _cast.Sara), Optional(Asked(VIDEO, _cast.Omar))));
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.Approve));
        await ChangeAsync(Asked(CODE, _cast.Sara), Optional(Asked(VIDEO, _cast.Omar)));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Cancelling_the_request_leaves_the_task_sent_back_while_an_objection_stands()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Reject));

        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_deliverable_added_to_a_cancelled_request_waits_to_be_asked()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara));
        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        await ChangeAsync(Asked(CODE, _cast.Sara), Asked(VIDEO, _cast.Huda));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, true), (detail.Status, Named(detail, VIDEO).IsOver));
        Assert.Empty(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await ResubmitAsync(VIDEO);
        Assert.Single(await Inbox(_cast.Huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
    }

    [Fact]
    public async Task Rework_leaves_the_other_deliverables_with_their_reviewers_and_is_not_taken_up_by_hand()
    {
        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara), _cast.ThroughTariqToOmar(VIDEO));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.RequestChanges));

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(WorkStatus.InProgress));

        Assert.False(Named(await DetailAsync(), VIDEO).IsOver);
        await VerdictAsync(_cast.Omar, (VIDEO, Verdict.Approve));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(CODE);
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Verdicts_on_different_deliverables_at_the_same_time_approve_the_task()
    {
        TestWorkspace.Member[] reviewers = [_cast.Sara, _cast.Lina, _cast.Huda];
        for (int attempt = 0; attempt < 4; attempt++)
        {
            long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Part {attempt}");
            await _cast.Mona.Reviews.RequestApprovalAsync(Form(task, reviewers.Select((reviewer, index) => Asked($"Part {index}", reviewer)).ToArray()), Ct);
            IReadOnlyList<DeliverableView> deliverables = (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables;

            await Task.WhenAll(reviewers.Select((reviewer, index) =>
                reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverables[index].Id, Round = 1 }, Ct)));

            Assert.Equal(WorkStatus.Approved, (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        }
    }

    [Fact]
    public async Task Only_the_owning_teams_leads_set_a_projects_review_rules_and_its_readers_see_them()
    {
        ProjectReviewRules rules = await _cast.Mona.Projects.GetReviewRulesAsync(_cast.ProjectId, Ct);
        Assert.Equal((true, false, 0), (rules.ShouldCompleteOnApproval, rules.ShouldCountStaleApprovals, rules.RequiredReviewers.Count));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _cast.Omar.Projects.GetReviewRulesAsync(_cast.ProjectId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => SetRulesAsync(_cast.Omar, new ReviewRulesForm()));
        await _cast.Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = _cast.Omar.Id }, Ct);
        foreach (TestWorkspace.Member member in new[] { _cast.Omar, _cast.Mona, _cast.Workspace.Admin })
            await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRulesNotAllowed, () => SetRulesAsync(member, new ReviewRulesForm()));

        Assert.Equal((false, true), (rules.CanEdit, (await _cast.Lina.Projects.GetReviewRulesAsync(_cast.ProjectId, Ct)).CanEdit));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => SetRulesAsync(_cast.Lina, new ReviewRulesForm { RequiredReviewerIds = [TestWorkspace.UNKNOWN_ID] }));

        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { ShouldCompleteOnApproval = false, ShouldCountStaleApprovals = true, RequiredReviewerIds = [_cast.Sara.Id, _cast.Huda.Id, _cast.Sara.Id] });

        rules = await _cast.Omar.Projects.GetReviewRulesAsync(_cast.ProjectId, Ct);
        Assert.Equal((false, true), (rules.ShouldCompleteOnApproval, rules.ShouldCountStaleApprovals));
        Assert.Equal(["Huda Karim", "Sara Nasser"], rules.RequiredReviewers.Select(person => person.Name));
    }

    [Fact]
    public async Task Rules_set_at_the_same_time_end_as_one_of_them()
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            await SetRulesAsync(_cast.Lina, new ReviewRulesForm());

            await Task.WhenAll(new[] { _cast.Sara.Id, _cast.Omar.Id, _cast.Huda.Id }.Select(id => SetRulesAsync(_cast.Lina, new ReviewRulesForm { RequiredReviewerIds = [id] })));

            Assert.Single((await _cast.Mona.Projects.GetReviewRulesAsync(_cast.ProjectId, Ct)).RequiredReviewers);
        }
    }

    [Fact]
    public async Task A_required_reviewer_is_asked_on_every_deliverable_that_is_not_optional_and_cannot_be_skipped()
    {
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { RequiredReviewerIds = [_cast.Huda.Id] });
        ReviewRequestOptions options = await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct);
        Assert.Equal(["Huda Karim"], options.Required.Select(person => person.Name));
        DeliverableForm code = Asked(CODE, _cast.Sara);
        code.Rule = ApprovalRule.AnyOne;

        await _cast.RequestApprovalAsync(code, Optional(_cast.ThroughTariqToOmar(VIDEO)));

        TaskDetail detail = await DetailAsync();
        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Named(detail, CODE)));
        Assert.True(Named(detail, CODE).Reviewers[0].IsRequired);
        Assert.Equal(["Omar Salem"], NamesOf(Named(detail, VIDEO)));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        DeliverableView waiting = Named(await DetailAsync(), CODE);
        Assert.Equal((ReviewOutcome.Pending, 1, 2), (waiting.Outcome, waiting.Approvals, waiting.ApprovalsNeeded));
        Assert.Equal(["Huda Karim"], waiting.WaitingOn.Select(person => person.Name));
        await ChangeAsync(code, Optional(Asked(VIDEO, _cast.Omar)));
        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Named(await DetailAsync(), CODE)));
        await VerdictAsync(_cast.Huda, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Required_reviewers_are_added_when_the_work_is_submitted_again()
    {
        await _cast.RequestApprovalAsync(Asked(string.Empty, _cast.Sara));
        await VerdictAsync(_cast.Sara, (string.Empty, Verdict.RequestChanges));
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { RequiredReviewerIds = [_cast.Huda.Id, _cast.Mona.Id] });

        await ResubmitAsync(string.Empty);

        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Named(await DetailAsync(), string.Empty)));
    }

    [Fact]
    public async Task A_required_reviewer_who_may_not_review_the_task_is_not_asked()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gus Farouk", (_cast.ArtId, TeamRole.Member));
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { RequiredReviewerIds = [guest.Id] });
        await _cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = guest.Id }, Ct);
        await _cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _cast.ArtId, PersonId = guest.Id, Role = TeamRole.Guest }, Ct);

        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara));

        Assert.Equal(["Sara Nasser"], NamesOf(Named(await DetailAsync(), CODE)));
    }

    [Theory]
    [InlineData(false, ReviewOutcome.Pending, WorkStatus.InReview)]
    [InlineData(true, ReviewOutcome.Approved, WorkStatus.Approved)]
    public async Task An_Approve_counts_on_the_next_round_only_where_the_project_counts_stale_approvals(bool isCounted, ReviewOutcome outcome, WorkStatus status)
    {
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { ShouldCountStaleApprovals = isCounted });
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(CODE, _cast.Sara));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        await _cast.Mona.Reviews.CancelRequestAsync(_cast.TaskId, Ct);

        await ResubmitAsync(CODE);

        DeliverableView round = Named(await DetailAsync(), CODE);
        Assert.Equal(isCounted ? 1 : 0, round.Approvals);
        Assert.Equal(isCounted ? ["Omar Salem"] : new[] { "Omar Salem", "Sara Nasser" }, round.WaitingOn.Select(person => person.Name));
        ReviewerView sara = round.Reviewers.Single(reviewer => reviewer.Person.Id == _cast.Sara.Id);
        Assert.Equal((isCounted ? Verdict.Approve : default(Verdict?), isCounted), (sara.Standing, sara.IsFromEarlierRound));
        Assert.Equal(isCounted ? 1 : 2, (await Inbox(_cast.Sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        await VerdictAsync(_cast.Omar, (CODE, Verdict.Approve));
        Assert.Equal((outcome, status), (Named(await DetailAsync(), CODE).Outcome, (await DetailAsync()).Status));
    }

    [Theory]
    [InlineData(ApprovalRule.AnyOne)]
    [InlineData(ApprovalRule.AtLeast)]
    public async Task Counted_Approves_do_not_approve_over_the_objection_of_someone_asked_again(ApprovalRule rule)
    {
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { ShouldCountStaleApprovals = true });
        DeliverableForm code = _cast.ThroughTariqToOmar(CODE, _cast.Sara);
        (code.Rule, code.ApprovalsAsked) = (rule, 1);
        await _cast.RequestApprovalAsync(code);
        await VerdictAsync(_cast.Omar, (CODE, Verdict.RequestChanges));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));

        await ResubmitAsync(CODE);

        TaskDetail detail = await DetailAsync();
        Assert.Equal(WorkStatus.InReview, detail.Status);
        Assert.Equal(["Omar Salem"], Named(detail, CODE).WaitingOn.Select(person => person.Name));
        Assert.Equal(2, (await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        await VerdictAsync(_cast.Omar, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_counted_Approve_gives_way_to_a_verdict_on_the_new_round()
    {
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { ShouldCountStaleApprovals = true });
        await _cast.RequestApprovalAsync(_cast.ThroughTariqToOmar(CODE, _cast.Sara));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        await VerdictAsync(_cast.Omar, (CODE, Verdict.RequestChanges));
        await ResubmitAsync(CODE);

        await VerdictAsync(_cast.Sara, (CODE, Verdict.RequestChanges));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(CODE);
        Assert.Equal(0, Named(await DetailAsync(), CODE).Approvals);
    }

    [Fact]
    public async Task Where_approval_does_not_complete_the_task_an_approved_task_goes_back_to_In_progress()
    {
        await SetRulesAsync(_cast.Lina, new ReviewRulesForm { ShouldCompleteOnApproval = false });
        DeliverableForm code = _cast.ThroughTariqToOmar(CODE, _cast.Sara);
        code.Rule = ApprovalRule.AnyOne;
        await _cast.RequestApprovalAsync(code);

        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, ReviewOutcome.Approved), (detail.Status, detail.Review!.Outcome));
        await VerdictAsync(_cast.Omar, (CODE, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(CODE);
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        await StatusAsync(WorkStatus.Done);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task The_rules_of_the_owning_project_hold_for_a_task_listed_in_another()
    {
        long other = await _cast.Mona.CreateProjectAsync("Launch", (_cast.ArtId, ItemVisibility.Public));
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = other, ShouldCompleteOnApproval = false, RequiredReviewerIds = [_cast.Huda.Id] }, Ct);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _cast.TaskId, ProjectId = other }, Ct);

        await _cast.RequestApprovalAsync(Asked(CODE, _cast.Sara));

        Assert.Equal(["Sara Nasser"], NamesOf(Named(await DetailAsync(), CODE)));
        await VerdictAsync(_cast.Sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    private static DeliverableForm Asked(string name, params TestWorkspace.Member[] reviewers) =>
        new() { Name = name, ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() };

    private static DeliverableForm Optional(DeliverableForm form)
    {
        form.IsOptional = true;
        return form;
    }

    private static RequestApprovalForm Form(long taskId, params DeliverableForm[] deliverables) => new() { TaskId = taskId, Deliverables = deliverables.ToList() };

    private static DeliverableView Named(TaskDetail detail, string name) => detail.Review!.Deliverables.Single(deliverable => deliverable.Name == name);

    private static IEnumerable<string> NamesOf(DeliverableView deliverable) => deliverable.Reviewers.Select(reviewer => reviewer.Person.Name);

    private Task<TaskDetail> DetailAsync() => _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct);

    /// <summary>Changes the request, keeping the deliverables whose names it names; Tariq routes to Omar each one asked of Engineering that he is not on yet.</summary>
    private async Task ChangeAsync(params DeliverableForm[] deliverables)
    {
        TaskDetail detail = await DetailAsync();
        List<bool> isRouted = new();
        foreach (DeliverableForm form in deliverables)
        {
            DeliverableView? existing = detail.Review!.Deliverables.SingleOrDefault(deliverable => deliverable.Name == form.Name);
            form.Id = existing?.Id;
            isRouted.Add(form.TeamId == _cast.EngineeringId && existing?.Reviewers.All(reviewer => reviewer.Person.Id != _cast.Omar.Id) != false);
        }

        await _cast.Mona.Reviews.ChangeRequestAsync(Form(_cast.TaskId, deliverables), Ct);
        await _cast.RouteToOmarAsync(isRouted);
    }

    private async Task ResubmitAsync(string name) =>
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = Named(await DetailAsync(), name).Id }, Ct);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, (string Deliverable, Verdict Verdict) answer)
    {
        DeliverableView deliverable = Named(await DetailAsync(), answer.Deliverable);
        await reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _cast.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = answer.Verdict, Comment = "Noted" }, Ct);
    }

    private Task SetRulesAsync(TestWorkspace.Member member, ReviewRulesForm form)
    {
        form.ProjectId = _cast.ProjectId;
        return member.Projects.SetReviewRulesAsync(form, Ct);
    }

    private Task StatusAsync(WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _cast.TaskId, Status = status }, Ct);

    private IInboxService Inbox(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IInboxService>(member.Browser);
}
