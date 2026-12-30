using Hasana.Application.Agents;
using Hasana.Application.Decisions;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Agents;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class ReviewTypeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StudioCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await StudioCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_lead_defines_changes_and_removes_a_type_and_each_is_in_the_policy_change_list()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => _cast.Mona.Teams.SaveReviewTypeAsync(Form("Art check"), Ct));

        await _cast.Lina.Teams.SaveReviewTypeAsync(Form("Art check"), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateReviewTypeName, () => _cast.Lina.Teams.SaveReviewTypeAsync(Form("art CHECK"), Ct));
        ReviewTypeView made = Assert.Single((await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).ReviewTypes);
        ReviewTypeForm changed = Form("Art pass");
        changed.Id = made.Id;
        await _cast.Lina.Teams.SaveReviewTypeAsync(changed, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => _cast.Mona.Teams.RemoveReviewTypeAsync(_cast.ArtId, made.Id, Ct));
        await _cast.Lina.Teams.RemoveReviewTypeAsync(_cast.ArtId, made.Id, Ct);

        TeamPolicies policies = await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct);
        Assert.Empty(policies.ReviewTypes);
        Assert.Equal(3, policies.Changes.Count(change => change.Policy == TeamPolicy.ReviewTypes));
    }

    [Fact]
    public async Task Teams_below_inherit_types_and_change_them_only_on_the_owning_team()
    {
        TestWorkspace.Member head = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_cast.StudioId, TeamRole.Lead));
        ReviewTypeForm form = Form("Brand check");
        form.TeamId = _cast.StudioId;
        await head.Teams.SaveReviewTypeAsync(form, Ct);

        ReviewTypeView inherited = Assert.Single((await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).ReviewTypes);

        Assert.Equal((_cast.StudioId, "Studio", "Brand check"), (inherited.TeamId, inherited.TeamName, inherited.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownReviewType, () => _cast.Lina.Teams.RemoveReviewTypeAsync(_cast.ArtId, inherited.Id, Ct));
        await AskForOmarAsync();
        Assert.Equal(["Brand check"], await OfferedNamesAsync(_cast.Omar));
    }

    [Fact]
    public async Task A_task_offers_the_types_of_the_team_of_the_person_just_before_the_assignee()
    {
        await DefineAsync(Form("Art check"));
        ReviewTypeForm engineering = Form("Code check");
        engineering.TeamId = _cast.EngineeringId;
        await _cast.Rami.Teams.SaveReviewTypeAsync(engineering, Ct);
        await AskForOmarAsync();

        Assert.Equal(["Art check"], await OfferedNamesAsync(_cast.Omar));
        Assert.Equal(_cast.Mona.Id, (await OfferedAsync(_cast.Omar)).ReviewerId);

        await _cast.Omar.HandOffAsync(_cast.TaskId, _cast.ArtId);
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Huda.Id);

        Assert.Equal(["Code check"], await OfferedNamesAsync(_cast.Huda));
    }

    [Theory]
    [InlineData(DefaultReviewer.PersonBefore, true)]
    [InlineData(DefaultReviewer.Team, true)]
    [InlineData(DefaultReviewer.PersonBefore, false)]
    public async Task A_task_nobody_asked_for_offers_the_types_of_its_assignees_teams_or_the_callers_and_names_no_reviewer(DefaultReviewer reviewer, bool isAssigned)
    {
        (TestWorkspace.Member Lead, long TeamId) art = (_cast.Lina, _cast.ArtId);
        (TestWorkspace.Member Lead, long TeamId) engineering = (_cast.Rami, _cast.EngineeringId);
        ((TestWorkspace.Member Lead, long TeamId) deciding, (TestWorkspace.Member Lead, long TeamId) other) = isAssigned ? (engineering, art) : (art, engineering);
        ReviewTypeForm foreign = Form("Other check");
        foreign.TeamId = other.TeamId;
        await other.Lead.Teams.SaveReviewTypeAsync(foreign, Ct);
        ReviewTypeForm work = Form("Work check");
        work.TeamId = deciding.TeamId;
        work.DefaultReviewer = reviewer;
        await deciding.Lead.Teams.SaveReviewTypeAsync(work, Ct);
        ReviewTypeForm call = Form("Budget call");
        call.Kind = ReviewKind.DecisionRequest;
        call.TeamId = deciding.TeamId;
        call.DefaultReviewer = reviewer;
        await deciding.Lead.Teams.SaveReviewTypeAsync(call, Ct);
        if (isAssigned)
            await AskForOmarAsync();

        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.Tasks.Where(task => task.Id == _cast.TaskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.RequesterId, (long?)null), Ct);

        IReadOnlyList<OfferedReviewType> offered = (await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Types;

        Assert.Equal(["Budget call", "Work check"], offered.Select(type => type.Name));
        Assert.All(offered, type => Assert.Equal((null, null), (type.ReviewerId, type.TeamId)));
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, TypeId = offered[0].Id, Question = "Spend it?", DeciderId = _cast.Lina.Id }, Ct);
        await _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { TypeId = offered[1].Id, ReviewerIds = [_cast.Lina.Id] }] }, Ct);
        Assert.Equal("Work check", Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!.Deliverables).Name);
    }

    [Fact]
    public async Task An_unassigned_task_offers_the_types_of_its_Requesters_teams_to_whoever_asks()
    {
        await DefineAsync(Form("Art check"));
        ReviewTypeForm engineering = Form("Code check");
        engineering.TeamId = _cast.EngineeringId;
        await _cast.Rami.Teams.SaveReviewTypeAsync(engineering, Ct);
        await _cast.Mona.AssignTeamAsync(_cast.TaskId, _cast.EngineeringId);

        TaskDetail detail = await _cast.Rami.Tasks.GetTaskAsync(_cast.TaskId, Ct);

        Assert.Equal((null, _cast.Mona.Id), (detail.Assignee?.Id, detail.Requester?.Id));
        Assert.Equal(["Art check"], await OfferedNamesAsync(_cast.Rami));
    }

    [Fact]
    public async Task A_reviewed_task_tells_whether_a_Review_type_of_a_Work_review_is_left_to_ask()
    {
        ReviewTypeForm budget = Form("Budget call");
        budget.Kind = ReviewKind.DecisionRequest;
        await DefineAsync(budget);
        await AskForOmarAsync();
        await AskPlainAsync(_cast.Omar, _cast.Mona.Id);
        Assert.False((await DetailAsync()).HasReviewTypeLeft);

        await DefineAsync(Form("Art check"));
        Assert.True((await DetailAsync()).HasReviewTypeLeft);

        long typeId = (await _cast.Omar.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Types.Single(type => type.Kind == ReviewKind.WorkReview).Id;
        await _cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { TypeId = typeId, ReviewerIds = [_cast.Mona.Id] }] }, Ct);
        Assert.False((await DetailAsync()).HasReviewTypeLeft);
    }

    [Fact]
    public async Task Approving_a_typed_review_along_the_chain_closes_the_link_and_returns_the_task()
    {
        ReviewTypeForm form = Form("Art check");
        form.ApproveName = "Ship it";
        form.IsRejectHidden = true;
        await DefineAsync(form);
        await HandToOmarAsync();

        await AskAsync(_cast.Omar, _cast.Mona.Id);

        TaskDetail pending = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, "Art check"), (pending.Status, pending.StatusName));
        DeliverableView deliverable = Assert.Single(pending.Review!.Deliverables);
        Assert.Equal(("Art check", "Ship it"), (deliverable.Name, deliverable.Verdicts!.Approve));
        Assert.False((await ReadAsAgentAsync()).Review[0].IsRejectOffered);
        await TestWorkspace.AssertRefusedAsync(Refusal.RejectNotOffered, () => VerdictAsync(_cast.Mona, Verdict.Reject));

        await VerdictAsync(_cast.Mona, Verdict.Approve);

        TaskDetail returned = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Mona Al-Saud", "Art", null), (returned.Status, returned.Assignee?.Name, returned.AssigneeTeam?.Name, returned.StatusName));
        Assert.Null(returned.RequestChain);
    }

    [Fact]
    public async Task A_teammates_approval_returns_the_task_to_the_person_who_handed_it_off()
    {
        await HandToOmarAsync();
        await AskPlainAsync(_cast.Lina, _cast.Huda.Id);

        await VerdictAsync(_cast.Huda, Verdict.Approve);

        Assert.Equal("Mona Al-Saud", (await DetailAsync()).Assignee?.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_task_returns_to_the_teams_Intake_when_that_person_cannot_hold_it(bool isDeactivated)
    {
        await HandToOmarAsync();
        await AskPlainAsync(_cast.Lina, _cast.Huda.Id);
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            if (isDeactivated)
                await db.People.Where(row => row.Id == _cast.Mona.Id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeactivatedAt, HasanaServer.START), Ct);
            else
                await db.TeamMemberships.Where(row => row.PersonId == _cast.Mona.Id).ExecuteDeleteAsync(Ct);
        }

        await VerdictAsync(_cast.Huda, Verdict.Approve);

        TaskDetail detail = await _cast.Huda.Tasks.GetTaskAsync(_cast.TaskId, Ct);
        Assert.Equal((null, "Art"), (detail.Assignee?.Name, detail.AssigneeTeam?.Name));
    }

    [Fact]
    public async Task A_task_nobody_handed_off_completes_on_approval()
    {
        await DefineAsync(Form("Art check"));
        await AskForOmarAsync();
        await AskAsync(_cast.Omar, _cast.Mona.Id);

        await VerdictAsync(_cast.Mona, Verdict.Approve);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_keeps_what_it_was_asked_with_when_its_type_changes_or_goes()
    {
        ReviewTypeForm form = Form("Art check");
        form.ApproveName = "Ship it";
        await DefineAsync(form);
        await AskForOmarAsync();
        await AskAsync(_cast.Omar, _cast.Mona.Id);
        long typeId = (await OfferedAsync(_cast.Omar)).Id;

        await _cast.Lina.Teams.RemoveReviewTypeAsync(_cast.ArtId, typeId, Ct);
        await VerdictAsync(_cast.Mona, Verdict.RequestChanges);
        await _cast.Omar.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = Assert.Single((await DetailAsync()).Review!.Deliverables).Id }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal("Art check", detail.StatusName);
        Assert.Equal("Ship it", Assert.Single(detail.Review!.Deliverables).Verdicts!.Approve);
        Assert.Empty(await OfferedNamesAsync(_cast.Omar));
    }

    [Fact]
    public async Task A_typed_Decision_request_shows_its_type_and_answering_it_returns_nothing()
    {
        ReviewTypeForm form = Form("Budget call");
        form.Kind = ReviewKind.DecisionRequest;
        form.IsRequired = true;
        await DefineAsync(form);
        await HandToOmarAsync();
        OfferedReviewType offered = await OfferedAsync(_cast.Omar);
        Assert.True(offered.IsRequired);

        await _cast.Omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, TypeId = offered.Id, Question = "Spend it?", DeciderId = _cast.Mona.Id, IsRequired = true }, Ct);

        TaskDetail waiting = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, "Budget call"), (waiting.Status, waiting.StatusName));
        DecisionRequestView request = Assert.Single(waiting.DecisionRequests!);
        await _cast.Mona.DecisionRequests.DecideAsync(new DecideForm { TaskId = _cast.TaskId, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Yes" }, Ct);
        Assert.Equal("Omar Salem", (await DetailAsync()).Assignee?.Name);
    }

    [Fact]
    public async Task A_type_may_ask_the_team_of_the_person_before_and_a_typed_round_is_asked_again()
    {
        ReviewTypeForm form = Form("Art check");
        form.DefaultReviewer = DefaultReviewer.Team;
        await DefineAsync(form);
        await AskForOmarAsync();
        OfferedReviewType offered = await OfferedAsync(_cast.Omar);
        Assert.Equal((null, _cast.ArtId), (offered.ReviewerId, offered.TeamId));

        await AskAsync(_cast.Omar, _cast.Mona.Id);
        await VerdictAsync(_cast.Mona, Verdict.RequestChanges);
        await AskAsync(_cast.Omar, _cast.Mona.Id);

        DeliverableView deliverable = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(2, deliverable.Rounds.Count);
    }

    [Fact]
    public async Task A_returned_task_is_not_completed_by_what_is_decided_after_it()
    {
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.Projects.Where(row => row.Id == _cast.ProjectId).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ShouldCompleteOnApproval, false), Ct);
        await HandToOmarAsync();
        await _cast.Omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, Question = "Spend it?", DeciderId = _cast.Mona.Id, IsRequired = true }, Ct);
        await AskPlainAsync(_cast.Omar, _cast.Mona.Id);

        await VerdictAsync(_cast.Mona, Verdict.Approve);
        TaskDetail returned = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, "Mona Al-Saud"), (returned.Status, returned.Assignee?.Name));

        DecisionRequestView request = Assert.Single(returned.DecisionRequests!);
        await _cast.Mona.DecisionRequests.DecideAsync(new DecideForm { TaskId = _cast.TaskId, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Yes" }, Ct);

        TaskDetail decided = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Mona Al-Saud"), (decided.Status, decided.Assignee?.Name));
    }

    [Fact]
    public async Task A_Decision_request_keeps_its_types_words_and_refuses_a_hidden_decline()
    {
        ReviewTypeForm form = Form("Budget call");
        form.Kind = ReviewKind.DecisionRequest;
        form.RevisionName = " Rework the budget ";
        form.DeclineName = "Never";
        form.IsDeclineHidden = true;
        await DefineAsync(form);
        await HandToOmarAsync();
        OfferedReviewType offered = await OfferedAsync(_cast.Omar);
        await _cast.Omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, TypeId = offered.Id, Question = "Spend it?", DeciderId = _cast.Mona.Id }, Ct);
        await _cast.Lina.Teams.RemoveReviewTypeAsync(_cast.ArtId, offered.Id, Ct);

        DecisionRequestView request = Assert.Single((await DetailAsync()).DecisionRequests!);
        DecisionNames names = request.Rounds[^1].Names!;
        Assert.Equal(("Rework the budget", string.Empty, true), (names.RevisionAsked, names.Declined, names.IsDeclineHidden));
        Assert.False((await ReadAsAgentAsync()).DecisionRequests![0].IsDeclineOffered);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeclineNotOffered, () => _cast.Mona.DecisionRequests.DecideAsync(
            new DecideForm { TaskId = _cast.TaskId, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Declined, Answer = "No" }, Ct));
    }

    [Fact]
    public async Task An_optional_typed_deliverable_holds_nothing_up_and_names_no_status()
    {
        await DefineAsync(Form("Art check"));
        await HandToOmarAsync();
        await AskPlainAsync(_cast.Omar, _cast.Mona.Id);
        OfferedReviewType offered = await OfferedAsync(_cast.Omar);

        await _cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _cast.TaskId,
            Deliverables = [new DeliverableForm { TypeId = offered.Id, ReviewerIds = [_cast.Mona.Id], IsOptional = true }],
        }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, null, 2), (detail.Status, detail.StatusName, detail.Review!.Deliverables.Count));
    }

    [Fact]
    public async Task Each_approval_returns_the_task_one_link_of_a_longer_chain()
    {
        long sound = await _cast.Workspace.CreateTeamAsync("Sound");
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (sound, TeamRole.Lead));
        ReviewTypeForm form = Form("Art check");
        await DefineAsync(form);
        ReviewTypeForm engineering = Form("Code check");
        engineering.TeamId = _cast.EngineeringId;
        await _cast.Rami.Teams.SaveReviewTypeAsync(engineering, Ct);
        await HandToOmarAsync();
        await _cast.Omar.HandOffAsync(_cast.TaskId, sound);
        await sara.AssignAsync(_cast.TaskId, sara.Id);
        await AskAsync(sara, _cast.Omar.Id);

        await VerdictAsync(_cast.Omar, Verdict.Approve);

        TaskDetail first = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Omar Salem"), (first.Status, first.Assignee?.Name));
        await AskAsync(_cast.Omar, _cast.Mona.Id);
        DeliverableView art = (await DetailAsync()).Review!.Deliverables[^1];
        await _cast.Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, DeliverableId = art.Id, Round = 1, Verdict = Verdict.Approve }, Ct);

        TaskDetail second = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Mona Al-Saud"), (second.Status, second.Assignee?.Name));
        Assert.Null(second.RequestChain);
    }

    [Fact]
    public async Task Leads_who_change_and_remove_one_type_at_once_leave_it_whole_and_listed()
    {
        TestWorkspace.Member head = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_cast.StudioId, TeamRole.Lead));
        await DefineAsync(Form("Art check"));
        long id = Assert.Single((await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).ReviewTypes).Id;
        ReviewTypeForm changed = Form("Art pass");
        changed.Id = id;

        Task change = _cast.Lina.Teams.SaveReviewTypeAsync(changed, Ct);
        Task removal = head.Teams.RemoveReviewTypeAsync(_cast.ArtId, id, Ct);
        Exception? changeFailure = await Record.ExceptionAsync(() => change);
        await removal;

        TeamPolicies policies = await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct);
        Assert.Empty(policies.ReviewTypes);
        Assert.Equal(changeFailure is null ? 3 : 2, policies.Changes.Count(entry => entry.Policy == TeamPolicy.ReviewTypes));
    }

    [Fact]
    public async Task Two_adds_of_one_name_at_once_make_one_type()
    {
        Task first = DefineAsync(Form("Art check"));
        Task second = DefineAsync(Form("Art check"));
        Exception?[] failures = [await Record.ExceptionAsync(() => first), await Record.ExceptionAsync(() => second)];

        Assert.Single(failures, failure => failure is null);
        Assert.Single((await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).ReviewTypes);
    }

    [Fact]
    public async Task Asking_while_the_type_is_removed_either_keeps_its_name_or_is_refused()
    {
        await DefineAsync(Form("Art check"));
        await AskForOmarAsync();
        long id = (await OfferedAsync(_cast.Omar)).Id;

        Task ask = _cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { TypeId = id, ReviewerIds = [_cast.Mona.Id] }] }, Ct);
        Task removal = _cast.Lina.Teams.RemoveReviewTypeAsync(_cast.ArtId, id, Ct);
        Exception? failure = await Record.ExceptionAsync(() => ask);
        await removal;

        TaskDetail detail = await DetailAsync();
        Assert.Equal(failure is null ? "Art check" : null, detail.StatusName);
    }

    [Fact]
    public async Task Asking_a_type_again_cannot_let_go_of_what_holds_the_review_up()
    {
        await DefineAsync(Form("Art check"));
        await HandToOmarAsync();
        await AskAsync(_cast.Omar, _cast.Mona.Id);
        long id = (await OfferedAsync(_cast.Omar)).Id;
        RequestApprovalForm optional = new() { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { TypeId = id, ReviewerIds = [_cast.Mona.Id], IsOptional = true }] };

        await _cast.Omar.Reviews.CancelRequestAsync(_cast.TaskId, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequiredDeliverable, () => _cast.Omar.Reviews.RequestApprovalAsync(optional, Ct));
        await AskAsync(_cast.Omar, _cast.Mona.Id);
        await VerdictAsync(_cast.Mona, Verdict.RequestChanges);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableSentBack, () => _cast.Omar.Reviews.RequestApprovalAsync(optional, Ct));
    }

    [Fact]
    public async Task Asking_a_type_again_keeps_the_days_it_was_first_asked_with()
    {
        ReviewTypeForm form = Form("Art check");
        form.DueWorkingDays = 5;
        await DefineAsync(form);
        await HandToOmarAsync();
        await _cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _cast.TaskId,
            Deliverables = [new DeliverableForm { TypeId = (await OfferedAsync(_cast.Omar)).Id, ReviewerIds = [_cast.Mona.Id], DueDate = (await OfferedAsync(_cast.Omar)).DueDate }],
        }, Ct);
        DateOnly first = (await OfferedAsync(_cast.Omar)).DueDate;
        form.Id = (await OfferedAsync(_cast.Omar)).Id;
        form.DueWorkingDays = 1;
        await DefineAsync(form);

        Assert.Equal(first, (await OfferedAsync(_cast.Omar)).DueDate);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_person_the_task_returned_to_asks_the_type_again_or_changes_the_request(bool isChanging)
    {
        TestWorkspace.Member head = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_cast.StudioId, TeamRole.Lead));
        long design = await _cast.Workspace.CreateTeamAsync("Design", _cast.StudioId);
        long sound = await _cast.Workspace.CreateTeamAsync("Sound");
        TestWorkspace.Member nadia = await _cast.Workspace.AddPersonToAsync("Nadia Fahd", (design, TeamRole.Lead));
        TestWorkspace.Member yara = await _cast.Workspace.AddPersonToAsync("Yara Saleh", (design, TeamRole.Member));
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (sound, TeamRole.Lead));
        ReviewTypeForm form = Form("Brand check");
        form.TeamId = _cast.StudioId;
        await head.Teams.SaveReviewTypeAsync(form, Ct);
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Mona.Id);
        await _cast.Mona.HandOffAsync(_cast.TaskId, design);
        await nadia.AcceptAsync(_cast.TaskId, yara.Id);
        await yara.HandOffAsync(_cast.TaskId, sound);
        await sara.AssignAsync(_cast.TaskId, sara.Id);
        await AskAsync(sara, yara.Id);
        await VerdictAsync(yara, Verdict.Approve);

        TaskDetail returned = await yara.Tasks.GetTaskAsync(_cast.TaskId, Ct);
        DeliverableView asked = Assert.Single(returned.Review!.Deliverables);
        Assert.Equal((yara.Id, true, false), (returned.Assignee?.Id, returned.Review.CanChange, asked.CanResubmit));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => yara.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = asked.Id }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => AskAsync(yara, yara.Id));
        RequestApprovalForm change = new() { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { Id = asked.Id, TypeId = asked.TypeId, ReviewerIds = [yara.Id] }] };
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => yara.Reviews.ChangeRequestAsync(change, Ct));
        change.Deliverables[0].ReviewerIds = [_cast.Mona.Id];
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        if (isChanging)
            await yara.Reviews.ChangeRequestAsync(change, Ct);
        else
            await AskAsync(yara, _cast.Mona.Id);

        DeliverableView again = Assert.Single((await yara.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!.Deliverables);
        Assert.Equal((isChanging ? 1 : 2, _cast.Mona.Id), (again.Rounds.Count, Assert.Single(again.Reviewers).Person.Id));
        Assert.Equal((WorkStatus.InReview, yara.Id), ((await DetailAsync()).Status, (await DetailAsync()).Assignee?.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_approval_given_before_a_return_counts_in_no_later_round(bool isCompletedByApproval)
    {
        await KeepStaleApprovalsAsync(isCompletedByApproval);
        await HandToOmarAsync();
        await AskPlainAsync(_cast.Lina, _cast.Huda.Id);
        await VerdictAsync(_cast.Huda, Verdict.Approve);
        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);

        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = asked.Id }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, _cast.Mona.Id), (detail.Status, detail.Assignee?.Id));
        Assert.Equal(_cast.Huda.Id, Assert.Single(Assert.Single(detail.Review!.Deliverables).WaitingOn).Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_round_approved_as_it_is_submitted_returns_the_task(bool isCompletedByApproval)
    {
        await KeepStaleApprovalsAsync(isCompletedByApproval);
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Mona.Id);
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, Question = "Spend it?", DeciderId = _cast.Lina.Id, IsRequired = true }, Ct);
        await AskPlainAsync(_cast.Mona, _cast.Huda.Id);
        await VerdictAsync(_cast.Huda, Verdict.Approve);
        await _cast.Mona.HandOffAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AcceptAsync(_cast.TaskId, _cast.Omar.Id);
        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);

        await _cast.Omar.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = asked.Id }, Ct);

        Assert.Equal(_cast.Mona.Id, (await DetailAsync()).Assignee?.Id);
    }

    [Fact]
    public async Task A_Decision_type_may_ask_the_person_just_before_the_assignee_who_was_there_before()
    {
        ReviewTypeForm form = Form("Budget call");
        form.Kind = ReviewKind.DecisionRequest;
        await DefineAsync(form);
        await _cast.Lina.AssignTeamAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AcceptAsync(_cast.TaskId, _cast.Omar.Id);
        await _cast.Omar.HandOffAsync(_cast.TaskId, _cast.ArtId);
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Mona.Id);
        await _cast.Mona.HandOffAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AssignAsync(_cast.TaskId, _cast.Omar.Id);
        OfferedReviewType offered = await OfferedAsync(_cast.Omar);
        Assert.Equal(_cast.Mona.Id, offered.ReviewerId);

        await _cast.Omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, TypeId = offered.Id, Question = "Spend it?", DeciderId = _cast.Mona.Id }, Ct);

        Assert.Equal(WorkStatus.AwaitingDecision, (await DetailAsync()).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_approval_that_gave_the_task_back_cannot_be_changed(bool isCompletedByApproval)
    {
        await KeepStaleApprovalsAsync(isCompletedByApproval);
        await HandToOmarAsync();
        await AskPlainAsync(_cast.Omar, _cast.Mona.Id);
        await VerdictAsync(_cast.Mona, Verdict.Approve);
        Assert.Equal(_cast.Mona.Id, (await DetailAsync()).Assignee?.Id);

        DeliverableView deliverable = Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!.Deliverables);
        Assert.False(deliverable.CanChangeVerdict);
        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictChangeAfterReturn, () => _cast.Mona.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _cast.TaskId, DeliverableId = deliverable.Id, Round = 1, Verdict = Verdict.Reject, Comment = "Off brief", IsChange = true }, Ct));
    }

    [Fact]
    public async Task A_return_closes_the_returning_persons_link_and_every_later_one()
    {
        long sound = await _cast.Workspace.CreateTeamAsync("Sound");
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (sound, TeamRole.Lead));
        await HandToOmarAsync();
        await _cast.Omar.HandOffAsync(_cast.TaskId, sound);
        await _cast.Workspace.Server.Api<IIntakeService>(sara.Browser).ForwardAsync(new SendToTeamForm { TaskId = _cast.TaskId, TeamId = _cast.EngineeringId }, Ct);
        await _cast.Rami.AssignAsync(_cast.TaskId, _cast.Omar.Id);
        await AskPlainAsync(_cast.Omar, _cast.Mona.Id);

        await VerdictAsync(_cast.Mona, Verdict.Approve);

        TaskDetail detail = await DetailAsync();
        Assert.Equal(_cast.Mona.Id, detail.Assignee?.Id);
        Assert.Null(detail.RequestChain);
    }

    [Fact]
    public async Task A_typed_request_sent_without_a_date_gets_its_types_working_days()
    {
        ReviewTypeForm work = Form("Art check");
        work.DueWorkingDays = 5;
        await DefineAsync(work);
        ReviewTypeForm call = Form("Budget call");
        call.Kind = ReviewKind.DecisionRequest;
        call.DueWorkingDays = 5;
        await DefineAsync(call);
        await HandToOmarAsync();
        IReadOnlyList<OfferedReviewType> offered = (await _cast.Omar.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Types;
        OfferedReviewType art = offered.Single(type => type.Name == "Art check");
        OfferedReviewType budget = offered.Single(type => type.Name == "Budget call");

        await _cast.Omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _cast.TaskId, TypeId = budget.Id, Question = "Spend it?", DeciderId = _cast.Mona.Id }, Ct);
        await _cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { TypeId = art.Id, ReviewerIds = [_cast.Mona.Id] }] }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal(art.DueDate, Assert.Single(detail.Review!.Deliverables).DueDate);
        Assert.Equal(budget.DueDate, Assert.Single(detail.DecisionRequests!).Rounds[^1].AnswerDue.Date);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_returned_task_does_not_let_a_reviewer_still_needed_change_the_request(bool isRequired)
    {
        if (isRequired)
        {
            await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
            db.ProjectRequiredReviewers.Add(new ProjectRequiredReviewer { ProjectId = _cast.ProjectId, PersonId = _cast.Mona.Id });
            await db.SaveChangesAsync(Ct);
        }

        await HandToOmarAsync();
        List<DeliverableForm> asked = [new DeliverableForm { Name = "code", ReviewerIds = [_cast.Mona.Id] }];
        if (!isRequired)
            asked.Add(new DeliverableForm { Name = "notes", ReviewerIds = [_cast.Mona.Id], IsOptional = true });

        await _cast.Lina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = asked }, Ct);
        DeliverableView code = (await DetailAsync()).Review!.Deliverables[0];
        await _cast.Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _cast.TaskId, DeliverableId = code.Id, Round = 1, Verdict = Verdict.Approve }, Ct);

        TaskDetail returned = await _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct);
        Assert.Equal((_cast.Mona.Id, false), (returned.Assignee?.Id, returned.Review!.CanChange));
    }

    private async Task KeepStaleApprovalsAsync(bool isCompletedByApproval)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Projects.Where(row => row.Id == _cast.ProjectId).ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.ShouldCountStaleApprovals, true)
            .SetProperty(row => row.ShouldCompleteOnApproval, isCompletedByApproval), Ct);
    }

    private ReviewTypeForm Form(string name) => new() { TeamId = _cast.ArtId, Name = name };

    private Task DefineAsync(ReviewTypeForm form) => _cast.Lina.Teams.SaveReviewTypeAsync(form, Ct);

    private async Task AskForOmarAsync()
    {
        await _cast.Mona.AssignTeamAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AcceptAsync(_cast.TaskId, _cast.Omar.Id);
    }

    private async Task HandToOmarAsync()
    {
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Mona.Id);
        await _cast.Mona.HandOffAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AcceptAsync(_cast.TaskId, _cast.Omar.Id);
    }

    private async Task<OfferedReviewType> OfferedAsync(TestWorkspace.Member asker) =>
        Assert.Single((await asker.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Types);

    private async Task<string[]> OfferedNamesAsync(TestWorkspace.Member asker) =>
        (await asker.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Types.Select(type => type.Name).ToArray();

    private async Task AskAsync(TestWorkspace.Member asker, long reviewerId) =>
        await asker.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _cast.TaskId,
            Deliverables = [new DeliverableForm { TypeId = (await OfferedAsync(asker)).Id, ReviewerIds = [reviewerId] }],
        }, Ct);

    private Task AskPlainAsync(TestWorkspace.Member asker, long reviewerId) =>
        asker.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [new DeliverableForm { ReviewerIds = [reviewerId] }] }, Ct);

    private Task<TaskDetail> DetailAsync() => _cast.Omar.Tasks.GetTaskAsync(_cast.TaskId, Ct);

    /// <summary>The task as Mona's agent reads it.</summary>
    private async Task<AgentTask> ReadAsAgentAsync()
    {
        AgentClientCalls agents = _cast.Workspace.Server.Agents;
        await using McpClient agent = await agents.OpenMcpAsync((await agents.ConnectAsync(_cast.Mona.Browser, AgentAccess.ReadOnly)).AccessToken);
        return await agent.ReadAsync<AgentTask>("get_task", new { taskId = _cast.TaskId });
    }

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict)
    {
        DeliverableView deliverable = Assert.Single((await reviewer.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!.Deliverables);
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = _cast.TaskId,
            DeliverableId = deliverable.Id,
            Round = deliverable.Rounds.Count,
            Verdict = verdict,
            Comment = verdict == Verdict.Approve ? string.Empty : "Redo the sky",
        }, Ct);
    }
}
