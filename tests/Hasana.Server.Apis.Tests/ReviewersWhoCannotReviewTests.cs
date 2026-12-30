using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.People;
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
using Hasana.Infrastructure.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who is asked when a reviewer or decider can no longer answer, or handed their review on.</summary>
public sealed class ReviewersWhoCannotReviewTests(PostgresContainer postgres) : ReorganisationTestsBase(postgres)
{
    [Fact]
    public async Task A_teammate_who_took_a_required_review_over_is_asked_again_in_place_of_the_Required_reviewer()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);

        ReviewerView standing = Assert.Single((await DeliverableAsync()).Reviewers, reviewer => reviewer.IsRequired);
        Assert.Equal(("Lina Haddad", "Sara Nasser"), (standing.Person.Name, standing.StandsInFor?.Name));
        await VerdictAsync(Cast.Lina, Verdict.RequestChanges);
        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal(["Huda Karim", "Lina Haddad"], again.Reviewers.Select(reviewer => reviewer.Person.Name));
        Assert.Equal(("Lina Haddad", "Sara Nasser"), (again.Reviewers[1].Person.Name, again.Reviewers[1].StandsInFor?.Name));

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);
        Assert.Equal([Cast.Lina.Id], options.RequiredOn(again.Id, Cast.Mona.Id));
        Assert.Equal([Cast.Sara.Id], options.RequiredOn(null, Cast.Mona.Id));
        await ChangeAsync(again, Cast.Huda);
        Assert.Equal(["Huda Karim", "Lina Haddad"], (await DeliverableAsync()).Reviewers.Select(reviewer => reviewer.Person.Name));
    }

    [Fact]
    public async Task A_stand_in_who_can_no_longer_review_leaves_the_next_round_to_the_Required_reviewer()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);
        await VerdictAsync(Cast.Huda, Verdict.RequestChanges);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Lina.Id, Ct);

        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal([("Huda Karim", false), ("Sara Nasser", true)], again.Reviewers.Select(reviewer => (reviewer.Person.Name, reviewer.IsRequired)));
    }

    [Fact]
    public async Task A_stand_in_is_not_required_once_the_project_requires_nobody()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);
        await RequireAsync();
        await VerdictAsync(Cast.Huda, Verdict.RequestChanges);

        await ResubmitAsync();

        Assert.All((await DeliverableAsync()).Reviewers, reviewer => Assert.Equal((false, null), (reviewer.IsRequired, reviewer.StandsInFor)));
    }

    [Fact]
    public async Task Another_round_asks_the_unrouted_team_again_and_tells_its_leads()
    {
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { TeamId = Cast.EngineeringId }] }, Ct);
        int told = await Cast.Workspace.ToldAsync(Cast.EngLead, NoticeKind.TeamReviewRequested);
        await Cast.Mona.Reviews.CancelRequestAsync(Cast.TaskId, Ct);

        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal((2, "Engineering", true), (again.Rounds.Count, again.Team?.Name, again.IsPending));
        Assert.Equal(told + 1, await Cast.Workspace.ToldAsync(Cast.EngLead, NoticeKind.TeamReviewRequested));
        await Cast.EngLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = again.Id, TargetId = Cast.Omar.Id }, Ct);
        await VerdictAsync(Cast.Omar, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_that_needs_a_deactivated_person_goes_to_its_Author_until_they_are_back()
    {
        await RequestAsync(Asked(Cast.Sara, Cast.Huda));

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilAsync(async () => await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated) == 1);

        TaskDetail stalled = await DetailAsync();
        DeliverableView waiting = stalled.Review!.Deliverables[0];
        Assert.Equal((WorkStatus.InReview, true, null), (stalled.Status, waiting.IsStalled, stalled.Pause));
        Assert.Equal([("Huda Karim", false), ("Sara Nasser", true)], waiting.Reviewers.Select(reviewer => (reviewer.Person.Name, reviewer.IsDeactivated)));
        Assert.Equal(["Huda Karim"], waiting.WaitingOn.Select(person => person.Name));
        Assert.True((await DeliverableAsync(Cast.Huda)).CanAnswer);
        InboxItemView item = Assert.Single(await InboxOf(Cast.Mona).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.AskedPersonDeactivated);
        Assert.Equal("⁨Sara Nasser⁩ was deactivated; ask somebody else about ⁨Sketch the hero⁩", item.Text);

        await PeopleOf(Cast.Workspace.Admin).ReactivateAsync(Cast.Sara.Id, Ct);
        await UntilAsync(async () => (await DetailAsync()).Pause is not null);
        DeliverableView back = await DeliverableAsync();
        Assert.Equal((false, 2), (back.IsStalled, back.WaitingOn.Count));
        Assert.All(back.Reviewers, reviewer => Assert.False(reviewer.IsDeactivated));
        Assert.Equal(1, await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated));
    }

    [Fact]
    public async Task A_review_others_can_approve_only_marks_the_deactivated_person()
    {
        DeliverableForm either = Asked(Cast.Sara, Cast.Huda);
        either.Rule = ApprovalRule.AnyOne;
        await RequestAsync(either);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Omar.Id, Ct);

        DeliverableView waiting = await DeliverableAsync();
        Assert.False(waiting.IsStalled);
        Assert.Equal(["Huda Karim"], waiting.WaitingOn.Select(person => person.Name));
        Assert.True(waiting.Reviewers[1].IsDeactivated);
        await VerdictAsync(Cast.Huda, Verdict.Approve);
        Assert.Equal((WorkStatus.Approved, 0), ((await DetailAsync()).Status, await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated)));
    }

    [Fact]
    public async Task A_decision_asked_of_a_deactivated_person_goes_to_its_Author()
    {
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Cast.TaskId, Question = "Which style?", DeciderId = Cast.Sara.Id }, Ct);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilAsync(async () => await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated) == 1);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView stalled = Assert.Single(detail.DecisionRequests!);
        Assert.Equal((WorkStatus.AwaitingDecision, true, null), (detail.Status, stalled.IsStalled, detail.Pause));
        DecisionRequestForm form = new() { TaskId = Cast.TaskId, DecisionRequestId = stalled.Id, Question = "Which style?", DeciderId = Cast.Sara.Id };
        PeopleRefusedException refused = await Assert.ThrowsAsync<PeopleRefusedException>(() => Cast.Mona.DecisionRequests.ChangeAsync(form, Ct));
        Assert.Equal((Refusal.AskedPersonDeactivated, "Sara Nasser"), (refused.Reason, Assert.Single(refused.Refusal.Names)));

        form.DeciderId = Cast.Huda.Id;
        await Cast.Mona.DecisionRequests.ChangeAsync(form, Ct);
        detail = await DetailAsync();
        Assert.False(Assert.Single(detail.DecisionRequests!).IsStalled);
        Assert.NotNull(detail.Pause);
    }

    [Fact]
    public async Task Naming_a_deactivated_person_or_a_Guest_is_refused_with_their_name()
    {
        await RequestAsync(Asked(Cast.Sara));
        await VerdictAsync(Cast.Sara, Verdict.RequestChanges);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await MakeGuestAsync(Cast.Huda);

        PeopleRefusedException again = await Assert.ThrowsAsync<PeopleRefusedException>(ResubmitAsync);
        Assert.Equal((Refusal.AskedPersonDeactivated, "Sara Nasser"), (again.Reason, Assert.Single(again.Refusal.Names)));
        DeliverableView deliverable = await DeliverableAsync();
        PeopleRefusedException guest = await Assert.ThrowsAsync<PeopleRefusedException>(() => ChangeAsync(deliverable, Cast.Huda));
        Assert.Equal((Refusal.GuestCannotReview, "Huda Karim"), (guest.Reason, Assert.Single(guest.Refusal.Names)));
    }

    [Fact]
    public async Task Required_reviewers_are_picked_among_those_who_may_review_and_stay_marked_once_they_may_not()
    {
        TestWorkspace.Member nora = await Cast.Workspace.AddPersonToAsync("Nora Aziz", (Cast.ArtId, TeamRole.Guest));
        IReadOnlyList<PersonSummary> candidates = await Cast.Lina.Projects.GetReviewerCandidatesAsync(Cast.ProjectId, Ct);
        Assert.DoesNotContain(candidates, person => person.Id == nora.Id);
        Assert.Contains(candidates, person => person.Id == Cast.Sara.Id);
        Assert.Empty(await Cast.Mona.Projects.GetReviewerCandidatesAsync(Cast.ProjectId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => RequireAsync(nora));

        await RequireAsync(Cast.Sara);
        await Cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = Cast.Sara.Id }, Ct);
        await MakeGuestAsync(Cast.Sara);
        ProjectReviewRules rules = await Cast.Lina.Projects.GetReviewRulesAsync(Cast.ProjectId, Ct);
        Assert.Equal(["Sara Nasser"], rules.RequiredReviewers.Select(person => person.Name));
        Assert.Equal([Cast.Sara.Id], rules.UnableReviewerIds);
        await RequireAsync(Cast.Sara, Cast.Huda);

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);
        Assert.Equal(["Sara Nasser"], options.UnableRequired.Select(person => person.Name));
        await RequestAsync(Asked(Cast.Lina));
        WorkReviewView review = (await DetailAsync()).Review!;
        Assert.Equal(["Sara Nasser"], review.UnableRequired.Select(person => person.Name));
        Assert.Equal(["Huda Karim", "Lina Haddad"], review.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Name));
    }

    [Fact]
    public async Task Only_people_who_can_read_the_task_are_suggested()
    {
        long task = await Cast.Lina.QuickAddAsync(Cast.ProjectId, "Ink the hero");
        TestWorkspace.Member nora = await Cast.Workspace.AddPersonToAsync("Nora Aziz", (Cast.EngineeringId, TeamRole.Lead));
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.EngineeringId, PersonId = Cast.Lina.Id, Role = TeamRole.Member }, Ct);
        long shared = await Cast.Lina.CreateProjectAsync("Own", (Cast.EngineeringId, ItemVisibility.Private));
        long own = await Cast.Lina.QuickAddAsync(shared, "Paint the hero");

        ReviewRequestOptions ofArt = await Cast.Lina.Reviews.GetRequestOptionsAsync(task, Ct);
        Assert.Contains(nora.Id, ofArt.Candidates.Select(person => person.Id));
        Assert.Contains(nora.Id, ofArt.OutsiderIds);
        Assert.DoesNotContain(Cast.Sara.Id, ofArt.OutsiderIds);
        Assert.DoesNotContain(ofArt.SuggestedId ?? 0, ofArt.OutsiderIds);

        await Cast.Lina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = own, Deliverables = [Asked(Cast.Sara)] }, Ct);
        long next = await Cast.Lina.QuickAddAsync(shared, "Frame the hero");
        ReviewRequestOptions after = await Cast.Lina.Reviews.GetRequestOptionsAsync(next, Ct);
        Assert.Contains(Cast.Sara.Id, after.OutsiderIds);
        Assert.NotEqual(Cast.Sara.Id, after.SuggestedId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_review_says_whether_earlier_approvals_count_in_the_next_round(bool shouldCount)
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = true, ShouldCountStaleApprovals = shouldCount }, Ct);
        await RequestAsync(Asked(Cast.Sara));

        Assert.Equal(shouldCount, (await DetailAsync()).Review!.ShouldCountEarlierApprovals);
    }

    private static DeliverableForm Asked(params TestWorkspace.Member[] reviewers) => new() { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() };

    /// <summary>Runs the queued rechecks of open reviews until <paramref name="isDone" /> holds.</summary>
    private async Task UntilAsync(Func<Task<bool>> isDone)
    {
        using DueJobs jobs = new(Cast.Workspace.Server, JobRunner<RecheckReviews>.Type);
        await jobs.RunUntilAsync(isDone, "The recheck did not run.");
    }

    private IPersonService PeopleOf(TestWorkspace.Member admin) => Cast.Workspace.Server.Api<IPersonService>(admin.Browser);

    private IInboxService InboxOf(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IInboxService>(member.Browser);

    private Task RequireAsync(params TestWorkspace.Member[] reviewers) => Cast.Lina.Projects.SetReviewRulesAsync(
        new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = true, RequiredReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }, Ct);

    private Task MakeGuestAsync(TestWorkspace.Member person) =>
        Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = person.Id, Role = TeamRole.Guest }, Ct);

    private Task RequestAsync(DeliverableForm asked) => Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [asked] }, Ct);

    private Task ChangeAsync(DeliverableView deliverable, TestWorkspace.Member reviewer) =>
        Cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { Id = deliverable.Id, ReviewerIds = [reviewer.Id] }] }, Ct);

    private async Task HandAsync(TestWorkspace.Member from, TestWorkspace.Member to) =>
        await from.Reviews.HandAsync(new HandReviewForm { TaskId = Cast.TaskId, DeliverableId = (await DeliverableAsync()).Id, TargetId = to.Id }, Ct);

    private async Task ResubmitAsync() => await Cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = (await DeliverableAsync()).Id }, Ct);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict)
    {
        DeliverableView deliverable = await DeliverableAsync();
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = verdict, Comment = "Noted." }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct);

    private async Task<DeliverableView> DeliverableAsync(TestWorkspace.Member? reader = null) => Assert.Single((await (reader ?? Cast.Mona).Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!.Deliverables);
}
