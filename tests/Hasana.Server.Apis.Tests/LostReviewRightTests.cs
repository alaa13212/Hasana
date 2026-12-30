using Hasana.Application.Decisions;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a reviewer or decider who may no longer review a task can still do on it.</summary>
public sealed class LostReviewRightTests(PostgresContainer postgres) : ReorganisationTestsBase(postgres)
{
    private const string QUESTION = "Which style?";

    [Theory]
    [InlineData(Verdict.Approve)]
    [InlineData(Verdict.RequestChanges)]
    [InlineData(Verdict.Reject)]
    [InlineData(Verdict.Comment)]
    public async Task A_reviewer_made_a_Guest_gives_no_verdict_and_the_Author_names_another(Verdict verdict)
    {
        await Cast.RequestApprovalAsync(Asked(Cast.Sara));
        await MakeGuestAsync(Cast.Sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => VerdictAsync(Cast.Sara, verdict));

        DeliverableView own = await DeliverableAsync(Cast.Sara);
        Assert.Equal((false, true, true), (own.CanAnswer, own.CanHand, own.CanDecline));
        TaskDetail detail = await DetailAsync();
        DeliverableView waiting = Assert.Single(detail.Review!.Deliverables);
        Assert.Equal(WorkStatus.InReview, detail.Status);
        Assert.Empty(waiting.Rounds[0].Verdicts);
        Assert.Equal(["Sara Nasser"], waiting.WaitingOn.Select(person => person.Name));

        await NameInsteadAsync(waiting, Cast.Huda);
        await VerdictAsync(Cast.Huda, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_Required_reviewer_made_a_Guest_is_refused_and_no_longer_required_once_the_request_is_changed()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = true, RequiredReviewerIds = [Cast.Sara.Id] }, Ct);
        await Cast.RequestApprovalAsync(Asked(Cast.Huda));
        await VerdictAsync(Cast.Huda, Verdict.Approve);
        await MakeGuestAsync(Cast.Sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => VerdictAsync(Cast.Sara, Verdict.Approve));
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);

        await NameInsteadAsync(await DeliverableAsync(Cast.Mona), Cast.Huda);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_verdict_given_before_the_reviewer_became_a_Guest_still_counts()
    {
        await Cast.RequestApprovalAsync(Asked(Cast.Sara, Cast.Huda));
        await VerdictAsync(Cast.Sara, Verdict.Approve);
        await MakeGuestAsync(Cast.Sara);

        await VerdictAsync(Cast.Huda, Verdict.Approve);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, 2), (detail.Status, detail.Review!.Deliverables[0].Approvals));
    }

    [Fact]
    public async Task A_reviewer_made_a_Guest_does_not_change_the_verdict_they_gave()
    {
        await Cast.RequestApprovalAsync(Asked(Cast.Sara));
        await VerdictAsync(Cast.Sara, Verdict.Approve);
        Assert.True((await DeliverableAsync(Cast.Sara)).CanChangeVerdict);
        await MakeGuestAsync(Cast.Sara);
        VerdictForm change = await FormAsync(Verdict.Reject);
        change.IsChange = true;

        Assert.False((await DeliverableAsync(Cast.Sara)).CanChangeVerdict);
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => Cast.Sara.Reviews.GiveVerdictAsync(change, Ct));

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_Guest_who_leads_the_team_from_above_still_gives_a_verdict()
    {
        long studio = await Cast.Workspace.CreateTeamAsync("Studio");
        await Cast.Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = Cast.ArtId, ParentId = studio }, Ct);
        TestWorkspace.Member nora = await Cast.Workspace.AddPersonToAsync("Nora Aziz", (studio, TeamRole.Lead));
        await Cast.RequestApprovalAsync(Asked(nora));
        await MakeGuestAsync(nora);

        Assert.True((await DeliverableAsync(nora)).CanAnswer);
        await VerdictAsync(nora, Verdict.Approve);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_verdict_that_waits_for_the_task_while_its_reviewer_is_made_a_Guest_is_refused()
    {
        await Cast.RequestApprovalAsync(Asked(Cast.Sara));
        VerdictForm approval = await FormAsync(Verdict.Approve);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await using IDbContextTransaction rival = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {Cast.TaskId} FOR UPDATE", Ct);

        Task approve = Cast.Sara.Reviews.GiveVerdictAsync(approval, Ct);
        await Cast.Workspace.WaitForBlockedAsync(1);
        await db.TeamMemberships.Where(seat => seat.TeamId == Cast.ArtId && seat.PersonId == Cast.Sara.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(seat => seat.Role, TeamRole.Guest), Ct);
        await rival.CommitAsync(Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => approve);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_verdict_and_a_decision_that_wait_while_their_person_is_made_a_Guest_are_refused()
    {
        await Cast.RequestApprovalAsync(Asked(Cast.Sara));
        await AskAsync(Cast.Huda);

        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => BeingMadeAGuest(Cast.Sara).GoFirstAsync(Cast.Workspace.Server, () => VerdictAsync(Cast.Sara, Verdict.Approve)));
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotDecide, () => BeingMadeAGuest(Cast.Huda).GoFirstAsync(Cast.Workspace.Server, () => DecideAsync(Cast.Huda)));

        TaskDetail detail = await DetailAsync();
        Assert.Empty(detail.Review!.Deliverables[0].Rounds[0].Verdicts);
        Assert.True(Assert.Single(detail.DecisionRequests!).IsWaiting);
    }

    [Fact]
    public async Task A_deactivated_person_whose_session_is_still_open_gives_no_verdict_and_no_decision()
    {
        await Cast.RequestApprovalAsync(Asked(Cast.Sara));
        await AskAsync(Cast.Huda);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await db.People.Where(person => person.Id == Cast.Sara.Id || person.Id == Cast.Huda.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => VerdictAsync(Cast.Sara, Verdict.Approve));
        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => DecideAsync(Cast.Huda));

        TaskDetail detail = await DetailAsync();
        Assert.Empty(detail.Review!.Deliverables[0].Rounds[0].Verdicts);
        Assert.True(Assert.Single(detail.DecisionRequests!).IsWaiting);
    }

    [Fact]
    public async Task A_decider_made_a_Guest_decides_nothing_and_the_Author_asks_another()
    {
        await AskAsync(Cast.Sara);
        await MakeGuestAsync(Cast.Sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotDecide, () => DecideAsync(Cast.Sara));

        Assert.False(Assert.Single((await Cast.Sara.Tasks.GetTaskAsync(Cast.TaskId, Ct)).DecisionRequests!).CanAnswer);
        TaskDetail detail = await DetailAsync();
        DecisionRequestView waiting = Assert.Single(detail.DecisionRequests!);
        Assert.Equal((WorkStatus.AwaitingDecision, true, true, "Sara Nasser"), (detail.Status, waiting.IsWaiting, waiting.CanChange, waiting.Rounds[0].Decider!.Name));

        await Cast.Mona.DecisionRequests.ChangeAsync(new DecisionRequestForm { TaskId = Cast.TaskId, DecisionRequestId = waiting.Id, Question = QUESTION, DeciderId = Cast.Huda.Id }, Ct);
        Assert.True(Assert.Single((await Cast.Huda.Tasks.GetTaskAsync(Cast.TaskId, Ct)).DecisionRequests!).CanAnswer);
        await DecideAsync(Cast.Huda);
        Assert.True(Assert.Single((await DetailAsync()).DecisionRequests!).IsDecided);
    }

    private static DeliverableForm Asked(params TestWorkspace.Member[] reviewers) => new() { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() };

    /// <summary>The change of a lead who holds the person's row and then makes them a Guest of Art.</summary>
    private RivalChange BeingMadeAGuest(TestWorkspace.Member person) => new(
        $"SELECT 1 FROM people WHERE id = {person.Id} FOR NO KEY UPDATE",
        db => db.TeamMemberships.Where(seat => seat.TeamId == Cast.ArtId && seat.PersonId == person.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(seat => seat.Role, TeamRole.Guest), Ct));

    /// <summary>Makes the person a Guest of Art, the team that owns the task.</summary>
    private Task MakeGuestAsync(TestWorkspace.Member person) =>
        Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = person.Id, Role = TeamRole.Guest }, Ct);

    /// <summary>Changes the request to ask <paramref name="reviewer" /> alone for <paramref name="deliverable" />.</summary>
    private Task NameInsteadAsync(DeliverableView deliverable, TestWorkspace.Member reviewer) =>
        Cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { Id = deliverable.Id, ReviewerIds = [reviewer.Id] }] }, Ct);

    private Task AskAsync(TestWorkspace.Member decider) =>
        Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Cast.TaskId, Question = QUESTION, DeciderId = decider.Id }, Ct);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict) => await reviewer.Reviews.GiveVerdictAsync(await FormAsync(verdict), Ct);

    /// <summary>The form a screen showing the task now would send.</summary>
    private async Task<VerdictForm> FormAsync(Verdict verdict)
    {
        DeliverableView deliverable = await DeliverableAsync(Cast.Mona);
        return new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = verdict, Comment = "Noted." };
    }

    private async Task DecideAsync(TestWorkspace.Member decider)
    {
        DecisionRequestView decision = Assert.Single((await DetailAsync()).DecisionRequests!);
        await decider.DecisionRequests.DecideAsync(
            new DecideForm { TaskId = Cast.TaskId, DecisionRequestId = decision.Id, Version = decision.Version, Outcome = DecisionOutcome.Answered, Answer = "Go on." }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct);

    private async Task<DeliverableView> DeliverableAsync(TestWorkspace.Member member) => Assert.Single((await member.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!.Deliverables);
}
