using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whom the review of an Expected deliverable is asked of, the next time and as the request is changed.</summary>
public sealed class ExpectedAskAgainTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    [Fact]
    public async Task An_approver_who_became_the_assignee_is_not_asked_again_and_somebody_else_is_named()
    {
        long hero = await SentBackAsync();
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Lina.Id);

        Assert.True((await ItemAsync(Cast.Lina, hero)).Rights.CanAsk);
        Assert.True((await ItemAsync(Cast.Huda, hero)).Rights.CanAsk);
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => AskAgainAsync(Cast.Huda, hero));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => RequestAsync(Cast.Huda, Asked(hero, Cast.Lina.Id)));

        await RequestAsync(Cast.Lina, Asked(hero, Cast.Mona.Id));

        DeliverableView again = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((ExpectedState.InReview, 2), ((await ItemAsync(hero)).State, again.Rounds.Count));
        Assert.Equal([Cast.Mona.Id], again.Reviewers.Select(reviewer => reviewer.Person.Id));

        await AnswerAsync(Cast.Mona, (hero, Verdict.RequestChanges));
        await RequestAsync(Cast.Huda, Asked(hero, Cast.Mona.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => ChangeAsync(Cast.Huda, new DeliverableForm { Id = again.Id, Link = HERO, ReviewerIds = [Cast.Mona.Id, Cast.Lina.Id] }));
    }

    [Fact]
    public async Task The_assignee_is_no_new_reviewer_of_an_approved_item_and_stays_one_they_were()
    {
        long hero = await ExpectLinkAsync("Hero");
        await ExpectLinkAsync("Logo");
        await RequestAsync(Cast.Mona, Asked(hero, Cast.Lina.Id), new DeliverableForm { Name = "Notes", ReviewerIds = [Cast.Lina.Id] });
        await AnswerAsync(hero, Verdict.Approve);
        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;

        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover,
            () => ChangeAsync(Cast.Mona, new DeliverableForm { Id = asked[0].Id, Link = HERO, ReviewerIds = [Cast.Lina.Id, Cast.Huda.Id] }, Part(asked[1], Cast.Lina.Id)));

        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Lina.Id);
        await ChangeAsync(Cast.Mona, Part(asked[0], Cast.Lina.Id), Part(asked[1], Cast.Lina.Id));
        Assert.Equal([Cast.Lina.Id], (await DetailAsync()).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Fact]
    public async Task A_round_that_asked_the_approver_is_asked_again_as_it_was()
    {
        long hero = await SentBackAsync();

        Assert.False((await ItemAsync(Cast.Huda, hero)).Rights.CanAsk);
        await AskAgainAsync(Cast.Huda, hero);

        Assert.Equal([Cast.Lina.Id], (await DetailAsync()).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Fact]
    public async Task An_approver_named_on_a_sent_back_item_is_asked_the_next_time()
    {
        long hero = await SentBackAsync();
        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(await ItemAsync(hero), Cast.TaskId);
        change.Approver = ExpectedApprover.Person(Cast.Mona.Id);
        await Expected(Cast.Mona).SaveAsync(change, Ct);

        Assert.True((await ItemAsync(Cast.Huda, hero)).Rights.CanAsk);
        await AskAgainAsync(Cast.Huda, hero);
        Assert.Equal([Cast.Mona.Id], (await DetailAsync()).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id));
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedApproverReplaced);

        await AnswerAsync(Cast.Mona, (hero, Verdict.RequestChanges));
        await RequestAsync(Cast.Huda, Asked(hero, Cast.Lina.Id));
        Assert.Equal("Mona Al-Saud", Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedApproverReplaced).Reason);
    }

    [Fact]
    public async Task A_team_named_on_a_sent_back_item_is_asked_the_next_time_and_once_it_routed_that_as_it_was()
    {
        long hero = await SentBackAsync();
        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(await ItemAsync(hero), Cast.TaskId);
        change.Approver = ExpectedApprover.Team(Cast.EngineeringId);
        await Expected(Cast.Mona).SaveAsync(change, Ct);

        await AskAgainAsync(Cast.Huda, hero);
        DeliverableView asked = (await DetailAsync()).Review!.Deliverables[0];
        Assert.Equal((Cast.EngineeringId, 0), (asked.Team!.Id, asked.Reviewers.Count));

        await Cast.Rami.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = asked.Id, TargetId = Cast.Omar.Id }, Ct);
        await AnswerAsync(Cast.Omar, (hero, Verdict.RequestChanges));
        Assert.False((await ItemAsync(Cast.Huda, hero)).Rights.CanAsk);
        await AskAgainAsync(Cast.Huda, hero);
        Assert.Equal([Cast.Omar.Id], (await DetailAsync()).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Fact]
    public async Task Changing_a_request_names_the_approver_of_an_item_for_that_item_alone()
    {
        long hero = await ExpectLinkAsync("Hero");
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);
        await RequestAsync(Cast.Omar, Asked(hero, Cast.Rami.Id), new DeliverableForm { Name = "Notes", ReviewerIds = [Cast.Rami.Id] });
        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, () => ChangeAsync(Cast.Omar, Part(asked[0], Cast.Lina.Id), Part(asked[1], Cast.Lina.Id)));
        await ChangeAsync(Cast.Omar, Part(asked[0], Cast.Lina.Id), Part(asked[1], Cast.Rami.Id));

        Assert.Equal([Cast.Lina.Id], (await DetailAsync()).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Fact]
    public async Task A_Required_reviewer_who_is_the_assignee_is_not_seated_on_an_item()
    {
        long hero = await ExpectLinkAsync("Hero");
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, RequiredReviewerIds = [Cast.Huda.Id] }, Ct);

        await RequestAsync(Cast.Lina, Asked(hero, Cast.Mona.Id), new DeliverableForm { Name = "Notes", ReviewerIds = [Cast.Mona.Id] });

        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;
        Assert.Equal([Cast.Mona.Id], asked[0].Reviewers.Select(reviewer => reviewer.Person.Id));
        Assert.Equal([Cast.Huda.Id, Cast.Mona.Id], asked[1].Reviewers.Select(reviewer => reviewer.Person.Id).Order(Comparer<long>.Create((one, other) => (one == Cast.Mona.Id).CompareTo(other == Cast.Mona.Id))));

        await AnswerAsync(Cast.Mona, (hero, Verdict.RequestChanges));
        await AskAgainAsync(Cast.Huda, hero);
        Assert.Equal([Cast.Lina.Id], (await DetailAsync()).Review!.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    private static DeliverableForm Part(DeliverableView deliverable, long reviewerId) => new() { Id = deliverable.Id, Name = deliverable.Name, Link = deliverable.Link, ReviewerIds = [reviewerId] };

    private async Task AskAgainAsync(TestWorkspace.Member member, long id) =>
        await member.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = (await ItemAsync(id)).DeliverableId!.Value }, Ct);

    private Task ChangeAsync(TestWorkspace.Member member, params DeliverableForm[] deliverables) =>
        member.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [.. deliverables] }, Ct);

    private async Task<ExpectedDeliverableView> ItemAsync(TestWorkspace.Member member, long id) => (await member.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Expected.Items.Single(item => item.Id == id);
}
