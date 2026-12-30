using Hasana.Application.Activity;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class ReviewerRoutingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _parentLead = null!;
    private TestWorkspace.Member _artLead = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _engLead = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _tariq = null!;
    private TestWorkspace.Member _guest = null!;
    private long _parent;
    private long _art;
    private long _engineering;
    private long _design;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _parent = await _workspace.CreateTeamAsync("Product");
        _art = await _workspace.CreateTeamAsync("Art", _parent);
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _design = await _workspace.CreateTeamAsync("Design", _engineering);
        _parentLead = await _workspace.AddPersonToAsync("Nadia Mansour", (_parent, TeamRole.Lead));
        _artLead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Zaid Faris", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);
        _tariq = await _workspace.AddPersonToAsync("Tariq Aziz", (_engineering, TeamRole.Member));
        _guest = await _workspace.AddPersonToAsync("Gus Farouk", (_engineering, TeamRole.Guest));
        _project = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public ValueTask DisposeAsync() => _workspace.DisposeAsync();

    [Fact]
    public async Task Cross_team_reviewers_and_deciders_are_refused_unless_an_exception_applies()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () =>
            _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_omar.Id] }] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () =>
            _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which way?", DeciderId = _omar.Id }, Ct));

        ReviewRequestOptions options = await _mona.Reviews.GetRequestOptionsAsync(_task, Ct);
        Assert.DoesNotContain(options.Candidates, person => person.Id == _omar.Id);
        Assert.Contains(options.Candidates, person => person.Id == _sara.Id);
        Assert.Contains(options.Candidates, person => person.Id == _parentLead.Id);

        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_parentLead.Id] }] }, Ct);
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { Id = (await DetailAsync()).Review!.Deliverables[0].Id, ReviewerIds = [_sara.Id] }] }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () =>
            _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { Id = (DetailAsync().Result).Review!.Deliverables[0].Id, ReviewerIds = [_omar.Id] }] }, Ct));
    }

    [Fact]
    public async Task The_team_lead_is_suggested_until_the_person_asked_someone_and_the_requester_always()
    {
        Assert.Equal(_artLead.Id, (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).SuggestedId);

        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_sara.Id] }] }, Ct);
        long next = await _mona.QuickAddAsync(_project, "Ink the hero");
        Assert.Equal(_sara.Id, (await _mona.Reviews.GetRequestOptionsAsync(next, Ct)).SuggestedId);

        long engProject = await _engLead.CreateProjectAsync("Eng Work", (_engineering, ItemVisibility.Public));
        long requested = await _omar.QuickAddAsync(engProject, "For Art");
        await _omar.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = requested, TeamId = _art }, Ct);
        await _artLead.AcceptAsync(requested, _mona.Id);
        Assert.Equal(_omar.Id, (await _mona.Reviews.GetRequestOptionsAsync(requested, Ct)).SuggestedId);
    }

    [Fact]
    public async Task Requester_request_chain_predecessor_and_required_reviewer_are_allowed_directly()
    {
        long engProject = await _engLead.CreateProjectAsync("Eng Work", (_engineering, ItemVisibility.Public));
        long requestedTask = await _omar.QuickAddAsync(engProject, "For Art");
        await _omar.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = requestedTask, TeamId = _art }, Ct);
        await _artLead.AcceptAsync(requestedTask, _mona.Id);

        long engChained = await _engLead.QuickAddAsync(engProject, "Handed off");
        await _engLead.AssignAsync(engChained, _tariq.Id);
        await _tariq.Tasks.HandOffAsync(new SendToTeamForm { TaskId = engChained, TeamId = _art }, Ct);
        await _artLead.AcceptAsync(engChained, _mona.Id);

        await _artLead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_engLead.Id] }, Ct);
        await _engLead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = engProject, RequiredReviewerIds = [_engLead.Id] }, Ct);

        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = engChained, Deliverables = [new DeliverableForm { ReviewerIds = [_tariq.Id, _engLead.Id] }] }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = engChained, Question = "Approve hand-off?", DeciderId = _tariq.Id }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = requestedTask, Question = "Requester check?", DeciderId = _omar.Id }, Ct);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(engChained, Ct);
        Assert.Equal(WorkStatus.AwaitingDecision, detail.Status);
        Assert.NotNull(detail.Review);
    }

    [Fact]
    public async Task Team_review_lands_in_Team_intake_grants_visibility_and_keeps_routed_reviewer_across_rounds()
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { TeamId = _design }] }, Ct);

        InboxItemView intakeItem = Assert.Single(await Inbox(_engLead).GetItemsAsync(InboxQueue.TeamIntake, Ct));
        Assert.Equal((NoticeKind.TeamReviewRequested, _task), (intakeItem.Kind, intakeItem.TaskId));
        DeliverableView unrouted = Assert.Single((await _engLead.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);
        Assert.Equal((true, "Design"), (unrouted.CanRoute, unrouted.Team?.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));

        IReadOnlyList<PersonSummary> candidates = await _engLead.Reviews.GetRouteCandidatesAsync(_task, unrouted.Id, Ct);
        Assert.Equal([_omar.Id], candidates.Select(person => person.Id));

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRouteNotAllowed, () =>
            _mona.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = unrouted.Id, TargetId = _omar.Id }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () =>
            _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = unrouted.Id, TargetId = _tariq.Id }, Ct));

        await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = unrouted.Id, TargetId = _omar.Id }, Ct);

        Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await _omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = unrouted.Id, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Revise" }, Ct);
        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = unrouted.Id }, Ct);

        DeliverableView roundTwo = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Null(roundTwo.Team);
        Assert.Equal([_omar.Id], roundTwo.Reviewers.Select(reviewer => reviewer.Person.Id));
        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.ReviewRouted && entry.Target?.Id == _omar.Id);
    }

    [Fact]
    public async Task Team_decision_request_lands_in_Team_intake_and_routes_to_teammate()
    {
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which API?", TeamId = _engineering }, Ct);

        InboxItemView intakeItem = Assert.Single(await Inbox(_engLead).GetItemsAsync(InboxQueue.TeamIntake, Ct));
        Assert.Equal((NoticeKind.TeamDecisionRequested, _task), (intakeItem.Kind, intakeItem.TaskId));
        DecisionRequestView decision = Assert.Single((await _engLead.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);
        Assert.True(decision.CanRoute);
        Assert.Equal("Engineering", decision.Rounds[^1].Team?.Name);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () =>
            _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = decision.Id, TargetId = _guest.Id }, Ct));

        await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = decision.Id, TargetId = _omar.Id }, Ct);

        Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await _omar.DecisionRequests.DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = decision.Id, Version = (await _omar.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests![0].Version, Outcome = DecisionOutcome.Answered, Answer = "Use REST" }, Ct);
        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.DecisionRouted && entry.Target?.Id == _omar.Id);
    }

    [Fact]
    public async Task Declining_requires_comment_removes_reviewer_notifies_author_and_never_auto_approves()
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_sara.Id] }] }, Ct);
        long deliverableId = (await DetailAsync()).Review!.Deliverables[0].Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingVerdictComment, () =>
            _sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = deliverableId, Comment = "  " }, Ct));

        await _sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = deliverableId, Comment = "Out of office" }, Ct);

        TaskDetail detail = await DetailAsync();
        DeliverableView deliverable = Assert.Single(detail.Review!.Deliverables);
        Assert.Equal((WorkStatus.InReview, ReviewOutcome.Pending), (detail.Status, deliverable.Outcome));
        Assert.Empty(deliverable.Reviewers);
        Assert.Equal([(_sara.Id, "Out of office")], deliverable.Declines.Select(decline => (decline.Person.Id, decline.Reason)));
        InboxItemView told = Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.ReviewDeclined);
        Assert.Equal(("Out of office", false), (told.Note, told.Standing.IsSettled));
        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.ReviewDeclined && entry.To == "Out of office");
    }

    [Fact]
    public async Task A_decline_is_told_with_its_deliverable_and_shows_on_it_alone_until_the_person_is_asked_again()
    {
        DeliverableForm sketch = new() { Name = "Sketch", ReviewerIds = [_sara.Id, _artLead.Id] };
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Note = "Please hurry", Deliverables = [sketch, new DeliverableForm { Name = "Budget", ReviewerIds = [_sara.Id] }] }, Ct);
        DeliverableView asked = await NamedAsync("Sketch");

        await _sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = asked.Id, Comment = "Out of office" }, Ct);

        InboxItemView told = Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.ReviewDeclined);
        Assert.Equal(("Sketch", "Out of office"), (told.Asked, told.Note));
        DeliverableView declined = await NamedAsync("Sketch");
        Assert.Equal("Out of office", Assert.Single(declined.Declines).Reason);
        Assert.False(declined.IsUnasked);
        Assert.Empty((await NamedAsync("Budget")).Declines);

        sketch.Id = asked.Id;
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [sketch, new DeliverableForm { Id = (await NamedAsync("Budget")).Id, Name = "Budget", ReviewerIds = [_sara.Id] }] }, Ct);
        Assert.Empty((await NamedAsync("Sketch")).Declines);

        async Task<DeliverableView> NamedAsync(string name) => (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == name);
    }

    [Fact]
    public async Task Someone_who_declines_a_round_again_shows_the_reason_they_gave_last()
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_sara.Id, _artLead.Id] }] }, Ct);
        long deliverableId = Assert.Single((await DetailAsync()).Review!.Deliverables).Id;
        await _sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = deliverableId, Comment = "Out of office" }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { Id = deliverableId, ReviewerIds = [_sara.Id, _artLead.Id] }] }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));

        await _sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = deliverableId, Comment = "Too close to the work" }, Ct);

        DeliverableView deliverable = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Single(deliverable.Rounds);
        Assert.Equal("Too close to the work", Assert.Single(deliverable.Declines).Reason);
    }

    [Fact]
    public async Task Required_reviewer_cannot_decline_but_can_hand_off_required_slot_and_team_routed_hand_stays_in_routed_team()
    {
        await _artLead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_artLead.Id] }, Ct);
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { TeamId = _design }] }, Ct);
        long deliverableId = (await DetailAsync()).Review!.Deliverables[0].Id;
        await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = deliverableId, TargetId = _omar.Id }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.RequiredReviewerCannotDecline, () =>
            _artLead.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = deliverableId, Comment = "Busy" }, Ct));

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () =>
            _omar.Reviews.HandAsync(new HandReviewForm { TaskId = _task, DeliverableId = deliverableId, TargetId = _tariq.Id }, Ct));

        await _artLead.Reviews.HandAsync(new HandReviewForm { TaskId = _task, DeliverableId = deliverableId, TargetId = _sara.Id }, Ct);

        DeliverableView updated = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.True(updated.Reviewers.Single(reviewer => reviewer.Person.Id == _sara.Id).IsRequired);
        Assert.Single(await Inbox(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.ReviewHanded);
        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.ReviewHanded && entry.Target?.Id == _sara.Id);
    }

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync() => _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);
}
