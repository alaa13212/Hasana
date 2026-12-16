using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class ReviewTypeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _rami = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _rami = await _workspace.AddPersonToAsync("Rami Aziz", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_lead_defines_changes_and_removes_a_type_and_each_is_in_the_policy_change_list()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => _mona.Teams.SaveReviewTypeAsync(Form("Art check"), Ct));

        await _lina.Teams.SaveReviewTypeAsync(Form("Art check"), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateReviewTypeName, () => _lina.Teams.SaveReviewTypeAsync(Form("art CHECK"), Ct));
        ReviewTypeView made = Assert.Single((await _lina.Teams.GetPoliciesAsync(_art, Ct)).ReviewTypes);
        ReviewTypeForm changed = Form("Art pass");
        changed.Id = made.Id;
        await _lina.Teams.SaveReviewTypeAsync(changed, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => _mona.Teams.RemoveReviewTypeAsync(_art, made.Id, Ct));
        await _lina.Teams.RemoveReviewTypeAsync(_art, made.Id, Ct);

        TeamPolicies policies = await _lina.Teams.GetPoliciesAsync(_art, Ct);
        Assert.Empty(policies.ReviewTypes);
        Assert.Equal(3, policies.Changes.Count(change => change.Policy == TeamPolicy.ReviewTypes));
    }

    [Fact]
    public async Task Teams_below_inherit_types_and_change_them_only_on_the_owning_team()
    {
        TestWorkspace.Member head = await _workspace.AddPersonToAsync("Dana Omar", (_studio, TeamRole.Lead));
        ReviewTypeForm form = Form("Brand check");
        form.TeamId = _studio;
        await head.Teams.SaveReviewTypeAsync(form, Ct);

        ReviewTypeView inherited = Assert.Single((await _lina.Teams.GetPoliciesAsync(_art, Ct)).ReviewTypes);

        Assert.Equal((_studio, "Studio", "Brand check"), (inherited.TeamId, inherited.TeamName, inherited.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownReviewType, () => _lina.Teams.RemoveReviewTypeAsync(_art, inherited.Id, Ct));
        await AskForOmarAsync();
        Assert.Equal(["Brand check"], await OfferedNamesAsync(_omar));
    }

    [Fact]
    public async Task A_task_offers_the_types_of_the_team_of_the_person_just_before_the_assignee()
    {
        await DefineAsync(Form("Art check"));
        ReviewTypeForm engineering = Form("Code check");
        engineering.TeamId = _engineering;
        await _rami.Teams.SaveReviewTypeAsync(engineering, Ct);
        await AskForOmarAsync();

        Assert.Equal(["Art check"], await OfferedNamesAsync(_omar));
        Assert.Equal(_mona.Id, (await OfferedAsync(_omar)).ReviewerId);

        await _omar.HandOffAsync(_task, _art);
        await _lina.AssignAsync(_task, _huda.Id);

        Assert.Equal(["Code check"], await OfferedNamesAsync(_huda));
    }

    [Fact]
    public async Task Approving_a_typed_review_along_the_chain_closes_the_link_and_returns_the_task()
    {
        ReviewTypeForm form = Form("Art check");
        form.ApproveName = "Ship it";
        form.IsRejectHidden = true;
        await DefineAsync(form);
        await HandToOmarAsync();

        await AskAsync(_omar, _mona.Id);

        TaskDetail pending = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, "Art check"), (pending.Status, pending.StatusName));
        DeliverableView deliverable = Assert.Single(pending.Review!.Deliverables);
        Assert.Equal(("Art check", "Ship it"), (deliverable.Name, deliverable.Verdicts!.Approve));
        await TestWorkspace.AssertRefusedAsync(Refusal.RejectNotOffered, () => VerdictAsync(_mona, Verdict.Reject));

        await VerdictAsync(_mona, Verdict.Approve);

        TaskDetail returned = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Mona Al-Saud", "Art", null), (returned.Status, returned.Assignee?.Name, returned.AssigneeTeam?.Name, returned.StatusName));
        Assert.Null(returned.RequestChain);
    }

    [Fact]
    public async Task A_teammates_approval_returns_the_task_to_the_person_who_handed_it_off()
    {
        await HandToOmarAsync();
        await AskPlainAsync(_lina, _huda.Id);

        await VerdictAsync(_huda, Verdict.Approve);

        Assert.Equal("Mona Al-Saud", (await DetailAsync()).Assignee?.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_task_returns_to_the_teams_Intake_when_that_person_cannot_hold_it(bool isDeactivated)
    {
        await HandToOmarAsync();
        await AskPlainAsync(_lina, _huda.Id);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            if (isDeactivated)
                await db.People.Where(row => row.Id == _mona.Id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeactivatedAt, HasanaServer.START), Ct);
            else
                await db.TeamMemberships.Where(row => row.PersonId == _mona.Id).ExecuteDeleteAsync(Ct);
        }

        await VerdictAsync(_huda, Verdict.Approve);

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Art"), (detail.Assignee?.Name, detail.AssigneeTeam?.Name));
    }

    [Fact]
    public async Task A_task_nobody_handed_off_completes_on_approval()
    {
        await DefineAsync(Form("Art check"));
        await AskForOmarAsync();
        await AskAsync(_omar, _mona.Id);

        await VerdictAsync(_mona, Verdict.Approve);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_keeps_what_it_was_asked_with_when_its_type_changes_or_goes()
    {
        ReviewTypeForm form = Form("Art check");
        form.ApproveName = "Ship it";
        await DefineAsync(form);
        await AskForOmarAsync();
        await AskAsync(_omar, _mona.Id);
        long typeId = (await OfferedAsync(_omar)).Id;

        await _lina.Teams.RemoveReviewTypeAsync(_art, typeId, Ct);
        await VerdictAsync(_mona, Verdict.RequestChanges);
        await _omar.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = Assert.Single((await DetailAsync()).Review!.Deliverables).Id }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal("Art check", detail.StatusName);
        Assert.Equal("Ship it", Assert.Single(detail.Review!.Deliverables).Verdicts!.Approve);
        Assert.Empty(await OfferedNamesAsync(_omar));
    }

    [Fact]
    public async Task A_typed_Decision_request_shows_its_type_and_answering_it_returns_nothing()
    {
        ReviewTypeForm form = Form("Budget call");
        form.Kind = ReviewKind.DecisionRequest;
        form.IsRequired = true;
        await DefineAsync(form);
        await HandToOmarAsync();
        OfferedReviewType offered = await OfferedAsync(_omar);
        Assert.True(offered.IsRequired);

        await _omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, TypeId = offered.Id, Question = "Spend it?", DeciderId = _mona.Id, IsRequired = true }, Ct);

        TaskDetail waiting = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, "Budget call"), (waiting.Status, waiting.StatusName));
        DecisionRequestView request = Assert.Single(waiting.DecisionRequests!);
        await _mona.DecisionRequests.DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Yes" }, Ct);
        Assert.Equal("Omar Salem", (await DetailAsync()).Assignee?.Name);
    }

    [Fact]
    public async Task A_type_may_ask_the_team_of_the_person_before_and_a_typed_round_is_asked_again()
    {
        ReviewTypeForm form = Form("Art check");
        form.DefaultReviewer = DefaultReviewer.Team;
        await DefineAsync(form);
        await AskForOmarAsync();
        OfferedReviewType offered = await OfferedAsync(_omar);
        Assert.Equal((null, _art), (offered.ReviewerId, offered.TeamId));

        await AskAsync(_omar, _mona.Id);
        await VerdictAsync(_mona, Verdict.RequestChanges);
        await AskAsync(_omar, _mona.Id);

        DeliverableView deliverable = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(2, deliverable.Rounds.Count);
    }

    [Fact]
    public async Task A_returned_task_is_not_completed_by_what_is_decided_after_it()
    {
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.Projects.Where(row => row.Id == _project).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ShouldCompleteOnApproval, false), Ct);
        await HandToOmarAsync();
        await _omar.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Spend it?", DeciderId = _mona.Id, IsRequired = true }, Ct);
        await AskPlainAsync(_omar, _mona.Id);

        await VerdictAsync(_mona, Verdict.Approve);
        TaskDetail returned = await DetailAsync();
        Assert.Equal((WorkStatus.AwaitingDecision, "Mona Al-Saud"), (returned.Status, returned.Assignee?.Name));

        DecisionRequestView request = Assert.Single(returned.DecisionRequests!);
        await _mona.DecisionRequests.DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Yes" }, Ct);

        TaskDetail decided = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Mona Al-Saud"), (decided.Status, decided.Assignee?.Name));
    }

    private ReviewTypeForm Form(string name) => new() { TeamId = _art, Name = name };

    private Task DefineAsync(ReviewTypeForm form) => _lina.Teams.SaveReviewTypeAsync(form, Ct);

    private async Task AskForOmarAsync()
    {
        await _mona.AssignTeamAsync(_task, _engineering);
        await _rami.AssignAsync(_task, _omar.Id);
    }

    private async Task HandToOmarAsync()
    {
        await _lina.AssignAsync(_task, _mona.Id);
        await _mona.HandOffAsync(_task, _engineering);
        await _rami.AssignAsync(_task, _omar.Id);
    }

    private async Task<OfferedReviewType> OfferedAsync(TestWorkspace.Member asker) =>
        Assert.Single((await asker.Reviews.GetRequestOptionsAsync(_task, Ct)).Types!);

    private async Task<string[]> OfferedNamesAsync(TestWorkspace.Member asker) =>
        (await asker.Reviews.GetRequestOptionsAsync(_task, Ct)).Types!.Select(type => type.Name).ToArray();

    private async Task AskAsync(TestWorkspace.Member asker, long reviewerId) =>
        await asker.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { TypeId = (await OfferedAsync(asker)).Id, ReviewerIds = [reviewerId] }],
        }, Ct);

    private Task AskPlainAsync(TestWorkspace.Member asker, long reviewerId) =>
        asker.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [reviewerId] }] }, Ct);

    private Task<TaskDetail> DetailAsync() => _omar.Tasks.GetTaskAsync(_task, Ct);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict)
    {
        DeliverableView deliverable = Assert.Single((await reviewer.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = _task,
            DeliverableId = deliverable.Id,
            Round = deliverable.Rounds.Count,
            Verdict = verdict,
            Comment = verdict == Verdict.Approve ? string.Empty : "Redo the sky",
        }, Ct);
    }
}
