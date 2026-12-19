using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class DeliverableTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string CODE = "Code";
    private const string VIDEO = "Video";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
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
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_engineering, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Each_deliverable_has_its_own_reviewers_verdicts_and_rounds()
    {
        await RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _omar));

        await TestWorkspace.AssertRefusedAsync(Refusal.NotAReviewer, () => VerdictAsync(_sara, (VIDEO, Verdict.Approve)));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewStillPending, () => ResubmitAsync(VIDEO));
        await VerdictAsync(_omar, (VIDEO, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);

        TaskDetail detail = await DetailAsync();
        Assert.Equal(WorkStatus.InReview, detail.Status);
        Assert.Equal([CODE, VIDEO], detail.Review!.Deliverables.Select(deliverable => deliverable.Name));
        Assert.Equal((ReviewOutcome.Approved, 1), (Named(detail, CODE).Outcome, Named(detail, CODE).Rounds.Count));
        Assert.Equal((ReviewOutcome.Pending, 2), (Named(detail, VIDEO).Outcome, Named(detail, VIDEO).Rounds.Count));
        Assert.Equal(["Omar Salem"], Named(detail, VIDEO).WaitingOn.Select(person => person.Name));
        await VerdictAsync(_omar, (VIDEO, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_Reject_of_one_deliverable_outranks_the_changes_asked_on_another()
    {
        await RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _omar));
        await VerdictAsync(_omar, (VIDEO, Verdict.Reject));
        await VerdictAsync(_sara, (CODE, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);

        await ResubmitAsync(CODE);

        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task An_optional_deliverable_does_not_hold_the_review_up_or_send_the_task_back()
    {
        await RequestAsync(Asked(CODE, _sara), Optional(VIDEO, _omar));
        await VerdictAsync(_omar, (VIDEO, Verdict.Reject));
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);

        await VerdictAsync(_sara, (CODE, Verdict.Approve));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, ReviewOutcome.Approved, ReviewOutcome.Pending), (detail.Status, detail.Review!.Outcome, Named(detail, VIDEO).Outcome));
        await VerdictAsync(_omar, (VIDEO, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_has_a_deliverable_that_is_not_optional_and_names_several_apart()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequiredDeliverable, () => RequestAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequiredDeliverable, () => RequestAsync(Optional(CODE, _sara)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableName, () => RequestAsync(Asked(CODE, _sara), Asked(" ", _omar)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableName, () => RequestAsync(Asked(CODE, _sara), Asked("code ", _omar)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableNameTooLong, () => RequestAsync(Asked(new string('a', Deliverable.MAX_NAME_LENGTH + 1), _sara)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => RequestAsync(Asked(CODE, _sara), Asked(VIDEO)));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _mona)));

        Assert.Null((await DetailAsync()).Review);
    }

    [Fact]
    public async Task A_person_asked_on_several_deliverables_is_told_once()
    {
        await RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _sara, _omar));

        Assert.Single(await Inbox(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));

        await ChangeAsync(Asked(CODE, _sara, _huda), Asked(VIDEO, _sara, _omar, _huda));

        Assert.Single(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
    }

    [Fact]
    public async Task A_reviewer_of_one_deliverable_reads_the_task_while_theirs_stands()
    {
        await RequestAsync(Asked(CODE, _omar), Asked(VIDEO, _huda));

        await _omar.Tasks.GetTaskAsync(_task, Ct);
        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
        await ResubmitAsync(VIDEO);
        await _huda.Tasks.GetTaskAsync(_task, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task The_request_is_changed_by_adding_and_removing_deliverables_nobody_answered()
    {
        await RequestAsync(Asked(CODE, _sara));
        long code = Named(await DetailAsync(), CODE).Id;

        await ChangeAsync(Asked(CODE, _sara), Asked(VIDEO, _omar));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((code, "Mona Al-Saud"), (Named(detail, CODE).Id, Named(detail, VIDEO).Rounds[0].Author.Name));
        Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await ChangeAsync(Asked(CODE, _sara));
        Assert.Equal([CODE], (await DetailAsync()).Review!.Deliverables.Select(deliverable => deliverable.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverable, () => _mona.Reviews.ChangeRequestAsync(
            new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { Id = TestWorkspace.UNKNOWN_ID, ReviewerIds = [_sara.Id] }] }, Ct));
    }

    [Fact]
    public async Task An_answered_deliverable_stays_and_a_sent_back_one_is_not_made_optional()
    {
        await RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _omar));
        await VerdictAsync(_omar, (VIDEO, Verdict.RequestChanges));

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableHasVerdicts, () => ChangeAsync(Asked(CODE, _sara)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableSentBack, () => ChangeAsync(Asked(CODE, _sara), Optional(VIDEO, _omar)));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(VIDEO);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableSentBack, () => ChangeAsync(Asked(CODE, _sara), Optional(VIDEO, _omar)));
        await VerdictAsync(_omar, (VIDEO, Verdict.Approve));
        await ChangeAsync(Asked(CODE, _sara), Optional(VIDEO, _omar));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Cancelling_the_request_leaves_the_task_sent_back_while_an_objection_stands()
    {
        await RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _omar));
        await VerdictAsync(_sara, (CODE, Verdict.Reject));

        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_deliverable_added_to_a_cancelled_request_waits_to_be_asked()
    {
        await RequestAsync(Asked(CODE, _sara));
        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        await ChangeAsync(Asked(CODE, _sara), Asked(VIDEO, _huda));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, true), (detail.Status, Named(detail, VIDEO).IsOver));
        Assert.Empty(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await ResubmitAsync(VIDEO);
        Assert.Single(await Inbox(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
    }

    [Fact]
    public async Task Rework_leaves_the_other_deliverables_with_their_reviewers_and_is_not_taken_up_by_hand()
    {
        await RequestAsync(Asked(CODE, _sara), Asked(VIDEO, _omar));
        await VerdictAsync(_sara, (CODE, Verdict.RequestChanges));

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => StatusAsync(WorkStatus.InProgress));

        Assert.False(Named(await DetailAsync(), VIDEO).IsOver);
        await VerdictAsync(_omar, (VIDEO, Verdict.Approve));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(CODE);
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Verdicts_on_different_deliverables_at_the_same_time_approve_the_task()
    {
        TestWorkspace.Member[] reviewers = [_sara, _lina, _huda];
        for (int attempt = 0; attempt < 4; attempt++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Part {attempt}");
            await _mona.Reviews.RequestApprovalAsync(Form(task, reviewers.Select((reviewer, index) => Asked($"Part {index}", reviewer)).ToArray()), Ct);
            IReadOnlyList<DeliverableView> deliverables = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables;

            await Task.WhenAll(reviewers.Select((reviewer, index) =>
                reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverables[index].Id, Round = 1 }, Ct)));

            Assert.Equal(WorkStatus.Approved, (await _mona.Tasks.GetTaskAsync(task, Ct)).Status);
        }
    }

    [Fact]
    public async Task Only_the_owning_teams_leads_set_a_projects_review_rules_and_its_readers_see_them()
    {
        ProjectReviewRules rules = await _mona.Projects.GetReviewRulesAsync(_project, Ct);
        Assert.Equal((true, false, 0), (rules.ShouldCompleteOnApproval, rules.ShouldCountStaleApprovals, rules.RequiredReviewers.Count));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.GetReviewRulesAsync(_project, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => SetRulesAsync(_omar, new ReviewRulesForm()));
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = _omar.Id }, Ct);
        foreach (TestWorkspace.Member member in new[] { _omar, _mona, _workspace.Admin })
            await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRulesNotAllowed, () => SetRulesAsync(member, new ReviewRulesForm()));

        Assert.Equal((false, true), (rules.CanEdit, (await _lina.Projects.GetReviewRulesAsync(_project, Ct)).CanEdit));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => SetRulesAsync(_lina, new ReviewRulesForm { RequiredReviewerIds = [TestWorkspace.UNKNOWN_ID] }));

        await SetRulesAsync(_lina, new ReviewRulesForm { ShouldCompleteOnApproval = false, ShouldCountStaleApprovals = true, RequiredReviewerIds = [_sara.Id, _huda.Id, _sara.Id] });

        rules = await _omar.Projects.GetReviewRulesAsync(_project, Ct);
        Assert.Equal((false, true), (rules.ShouldCompleteOnApproval, rules.ShouldCountStaleApprovals));
        Assert.Equal(["Huda Karim", "Sara Nasser"], rules.RequiredReviewers.Select(person => person.Name));
    }

    [Fact]
    public async Task Rules_set_at_the_same_time_end_as_one_of_them()
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            await SetRulesAsync(_lina, new ReviewRulesForm());

            await Task.WhenAll(new[] { _sara.Id, _omar.Id, _huda.Id }.Select(id => SetRulesAsync(_lina, new ReviewRulesForm { RequiredReviewerIds = [id] })));

            Assert.Single((await _mona.Projects.GetReviewRulesAsync(_project, Ct)).RequiredReviewers);
        }
    }

    [Fact]
    public async Task A_required_reviewer_is_asked_on_every_deliverable_that_is_not_optional_and_cannot_be_skipped()
    {
        await SetRulesAsync(_lina, new ReviewRulesForm { RequiredReviewerIds = [_huda.Id] });
        ReviewRequestOptions options = await _mona.Reviews.GetRequestOptionsAsync(_task, Ct);
        Assert.Equal(["Huda Karim"], options.Required.Select(person => person.Name));
        DeliverableForm code = Asked(CODE, _sara);
        code.Rule = ApprovalRule.AnyOne;

        await RequestAsync(code, Optional(VIDEO, _omar));

        TaskDetail detail = await DetailAsync();
        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Named(detail, CODE)));
        Assert.True(Named(detail, CODE).Reviewers[0].IsRequired);
        Assert.Equal(["Omar Salem"], NamesOf(Named(detail, VIDEO)));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        DeliverableView waiting = Named(await DetailAsync(), CODE);
        Assert.Equal((ReviewOutcome.Pending, 1, 2), (waiting.Outcome, waiting.Approvals, waiting.ApprovalsNeeded));
        Assert.Equal(["Huda Karim"], waiting.WaitingOn.Select(person => person.Name));
        await ChangeAsync(code, Optional(VIDEO, _omar));
        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Named(await DetailAsync(), CODE)));
        await VerdictAsync(_huda, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Required_reviewers_are_added_when_the_work_is_submitted_again()
    {
        await RequestAsync(Asked(string.Empty, _sara));
        await VerdictAsync(_sara, (string.Empty, Verdict.RequestChanges));
        await SetRulesAsync(_lina, new ReviewRulesForm { RequiredReviewerIds = [_huda.Id, _mona.Id] });

        await ResubmitAsync(string.Empty);

        Assert.Equal(["Huda Karim", "Sara Nasser"], NamesOf(Named(await DetailAsync(), string.Empty)));
    }

    [Fact]
    public async Task A_required_reviewer_who_may_not_review_the_task_is_not_asked()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Gus Farouk", (_art, TeamRole.Guest));
        await SetRulesAsync(_lina, new ReviewRulesForm { RequiredReviewerIds = [guest.Id] });

        await RequestAsync(Asked(CODE, _sara));

        Assert.Equal(["Sara Nasser"], NamesOf(Named(await DetailAsync(), CODE)));
    }

    [Theory]
    [InlineData(false, ReviewOutcome.Pending, WorkStatus.InReview)]
    [InlineData(true, ReviewOutcome.Approved, WorkStatus.Approved)]
    public async Task An_Approve_counts_on_the_next_round_only_where_the_project_counts_stale_approvals(bool isCounted, ReviewOutcome outcome, WorkStatus status)
    {
        await SetRulesAsync(_lina, new ReviewRulesForm { ShouldCountStaleApprovals = isCounted });
        await RequestAsync(Asked(CODE, _sara, _omar));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        await _mona.Reviews.CancelRequestAsync(_task, Ct);

        await ResubmitAsync(CODE);

        DeliverableView round = Named(await DetailAsync(), CODE);
        Assert.Equal(isCounted ? 1 : 0, round.Approvals);
        Assert.Equal(isCounted ? ["Omar Salem"] : new[] { "Omar Salem", "Sara Nasser" }, round.WaitingOn.Select(person => person.Name));
        ReviewerView sara = round.Reviewers.Single(reviewer => reviewer.Person.Id == _sara.Id);
        Assert.Equal((isCounted ? Verdict.Approve : default(Verdict?), isCounted), (sara.Standing, sara.IsFromEarlierRound));
        Assert.Equal(isCounted ? 1 : 2, (await Inbox(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        await VerdictAsync(_omar, (CODE, Verdict.Approve));
        Assert.Equal((outcome, status), (Named(await DetailAsync(), CODE).Outcome, (await DetailAsync()).Status));
    }

    [Theory]
    [InlineData(ApprovalRule.AnyOne)]
    [InlineData(ApprovalRule.AtLeast)]
    public async Task Counted_Approves_do_not_approve_over_the_objection_of_someone_asked_again(ApprovalRule rule)
    {
        await SetRulesAsync(_lina, new ReviewRulesForm { ShouldCountStaleApprovals = true });
        DeliverableForm code = Asked(CODE, _sara, _omar);
        (code.Rule, code.ApprovalsAsked) = (rule, 1);
        await RequestAsync(code);
        await VerdictAsync(_omar, (CODE, Verdict.RequestChanges));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));

        await ResubmitAsync(CODE);

        TaskDetail detail = await DetailAsync();
        Assert.Equal(WorkStatus.InReview, detail.Status);
        Assert.Equal(["Omar Salem"], Named(detail, CODE).WaitingOn.Select(person => person.Name));
        Assert.Equal(2, (await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        await VerdictAsync(_omar, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_counted_Approve_gives_way_to_a_verdict_on_the_new_round()
    {
        await SetRulesAsync(_lina, new ReviewRulesForm { ShouldCountStaleApprovals = true });
        await RequestAsync(Asked(CODE, _sara, _omar));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        await VerdictAsync(_omar, (CODE, Verdict.RequestChanges));
        await ResubmitAsync(CODE);

        await VerdictAsync(_sara, (CODE, Verdict.RequestChanges));

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(CODE);
        Assert.Equal(0, Named(await DetailAsync(), CODE).Approvals);
    }

    [Fact]
    public async Task Where_approval_does_not_complete_the_task_an_approved_task_goes_back_to_In_progress()
    {
        await SetRulesAsync(_lina, new ReviewRulesForm { ShouldCompleteOnApproval = false });
        DeliverableForm code = Asked(CODE, _sara, _omar);
        code.Rule = ApprovalRule.AnyOne;
        await RequestAsync(code);

        await VerdictAsync(_sara, (CODE, Verdict.Approve));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, ReviewOutcome.Approved), (detail.Status, detail.Review!.Outcome));
        await VerdictAsync(_omar, (CODE, Verdict.RequestChanges));
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        await ResubmitAsync(CODE);
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        await StatusAsync(WorkStatus.Done);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task The_rules_of_the_owning_project_hold_for_a_task_listed_in_another()
    {
        long other = await _mona.CreateProjectAsync("Launch", (_art, ProjectVisibility.Public));
        await _lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = other, ShouldCompleteOnApproval = false, RequiredReviewerIds = [_huda.Id] }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = other }, Ct);

        await RequestAsync(Asked(CODE, _sara));

        Assert.Equal(["Sara Nasser"], NamesOf(Named(await DetailAsync(), CODE)));
        await VerdictAsync(_sara, (CODE, Verdict.Approve));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    private static DeliverableForm Asked(string name, params TestWorkspace.Member[] reviewers) =>
        new() { Name = name, ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() };

    private static DeliverableForm Optional(string name, params TestWorkspace.Member[] reviewers)
    {
        DeliverableForm form = Asked(name, reviewers);
        form.IsOptional = true;
        return form;
    }

    private static RequestApprovalForm Form(long taskId, params DeliverableForm[] deliverables) => new() { TaskId = taskId, Deliverables = deliverables.ToList() };

    private static DeliverableView Named(TaskDetail detail, string name) => detail.Review!.Deliverables.Single(deliverable => deliverable.Name == name);

    private static IEnumerable<string> NamesOf(DeliverableView deliverable) => deliverable.Reviewers.Select(reviewer => reviewer.Person.Name);

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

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

        await _mona.Reviews.RequestApprovalAsync(Form(_task, deliverables), Ct);
        if (routeOmar.Count > 0)
        {
            TaskDetail detail = await DetailAsync();
            foreach (int index in routeOmar)
                await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = detail.Review!.Deliverables[index].Id, TargetId = _omar.Id }, Ct);
        }
    }

    /// <summary>Changes the request, keeping the deliverables whose names it names.</summary>
    private async Task ChangeAsync(params DeliverableForm[] deliverables)
    {
        TaskDetail detail = await DetailAsync();
        List<int> routeOmar = new();
        for (int index = 0; index < deliverables.Length; index++)
        {
            DeliverableForm form = deliverables[index];
            DeliverableView? existing = detail.Review!.Deliverables.SingleOrDefault(deliverable => deliverable.Name == form.Name);
            form.Id = existing?.Id;
            if (form.ReviewerIds.Contains(_omar.Id) && existing?.Reviewers.All(r => r.Person.Id != _omar.Id) != false)
            {
                form.ReviewerIds = form.ReviewerIds.Where(id => id != _omar.Id).ToList();
                form.TeamId = _engineering;
                routeOmar.Add(index);
            }
        }

        await _mona.Reviews.ChangeRequestAsync(Form(_task, deliverables), Ct);
        if (routeOmar.Count > 0)
        {
            TaskDetail updated = await DetailAsync();
            foreach (int index in routeOmar)
                await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = updated.Review!.Deliverables[index].Id, TargetId = _omar.Id }, Ct);
        }
    }

    private async Task ResubmitAsync(string name) =>
        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = Named(await DetailAsync(), name).Id }, Ct);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, (string Deliverable, Verdict Verdict) answer)
    {
        DeliverableView deliverable = Named(await DetailAsync(), answer.Deliverable);
        await reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _task, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = answer.Verdict, Comment = "Noted" }, Ct);
    }

    private Task SetRulesAsync(TestWorkspace.Member member, ReviewRulesForm form)
    {
        form.ProjectId = _project;
        return member.Projects.SetReviewRulesAsync(form, Ct);
    }

    private Task StatusAsync(WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status }, Ct);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
