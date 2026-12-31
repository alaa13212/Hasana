using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the review of a task does without the Deliverable of an Expected deliverable that lets go of it.</summary>
public sealed class ExpectedLetGoTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    [Theory]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested, ExpectedState.SentBack)]
    [InlineData(Verdict.Reject, WorkStatus.ReviewRejected, ExpectedState.Missing)]
    public async Task An_item_not_approved_that_is_Not_needed_no_longer_holds_up_the_task_until_it_is_put_back(Verdict verdict, WorkStatus status, ExpectedState state)
    {
        long hero = await ExpectLinkAsync("Hero");
        await AskAsync(Asked(hero));
        await AnswerAsync(hero, verdict);
        Assert.Equal(status, (await DetailAsync()).Status);

        await DismissAsync(hero);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        long deliverable = (await ItemAsync(hero)).DeliverableId!.Value;
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableNotNeeded, () => Cast.Huda.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = deliverable }, Ct));

        await Expected(Cast.Mona).PutBackAsync(KeyOf(hero), Ct);
        Assert.Equal((status, state), ((await DetailAsync()).Status, (await ItemAsync(hero)).State));

        await DismissAsync(hero);
        await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done }, Ct);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_request_is_changed_beside_the_Deliverable_of_an_item_marked_Not_needed_which_stays()
    {
        long hero = await ExpectLinkAsync("Hero");
        long logo = await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero), Asked(logo));
        await AnswerAsync(hero, Verdict.RequestChanges);
        await DismissAsync(hero);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        long standing = (await ItemAsync(logo)).DeliverableId!.Value;

        await Cast.Huda.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { Id = standing, Link = HERO, ReviewerIds = [Cast.Mona.Id] }] }, Ct);

        IReadOnlyList<DeliverableView> after = (await DetailAsync()).Review!.Deliverables;
        Assert.Equal(["Hero", "Logo"], after.Select(deliverable => deliverable.Name));
        Assert.Equal([Cast.Mona.Id], after[1].Reviewers.Select(reviewer => reviewer.Person.Id));
        await Expected(Cast.Mona).PutBackAsync(KeyOf(hero), Ct);
        Assert.Equal([ExpectedState.SentBack, ExpectedState.InReview], await StatesAsync());
    }

    [Fact]
    public async Task A_sent_back_item_given_a_kind_its_Deliverable_does_not_suit_is_missing_and_the_history_says_so()
    {
        long hero = await SentBackAsync();
        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(await ItemAsync(hero), Cast.TaskId);
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = "Print file", Carries = DeliverableCarries.File }, Ct);
        change.KindId = (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Print file").Id;
        await Expected(Cast.Mona).SaveAsync(change, Ct);

        Assert.Equal((ExpectedState.Missing, null), ((await ItemAsync(hero)).State, (await ItemAsync(hero)).DeliverableId));
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        Assert.Equal([ActivityKind.ExpectedDeliverableMissing, ActivityKind.ExpectedDeliverableChanged], (await HistoryAsync()).Select(entry => entry.Kind).Where(kind => kind is ActivityKind.ExpectedDeliverableMissing or ActivityKind.ExpectedDeliverableChanged));
    }

    [Fact]
    public async Task A_sent_back_item_taken_off_the_list_leaves_its_Deliverable_without_holding_up_the_task()
    {
        long hero = await SentBackAsync();

        await Expected(Cast.Mona).RemoveAsync(KeyOf(hero), Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, "Hero", true), (detail.Status, Assert.Single(detail.Review!.Deliverables).Name, detail.Review.Deliverables[0].IsOptional));
        Assert.True(detail.Review.Deliverables[0].IsSetAside);
        Assert.Equal(Verdict.RequestChanges, Assert.Single(detail.Review.Deliverables[0].Rounds[^1].Verdicts).Verdict);
    }

    [Fact]
    public async Task Deliverables_let_go_of_leave_their_name_to_later_requests()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await ExpectLinkAsync("Banner");
        long hero = await ExpectLinkAsync("Hero");
        for (int time = 0; time < 2; time++)
        {
            await AskAsync(Asked(hero));
            await AnswerAsync(hero, Verdict.Approve);
            await Expected(Cast.Huda).TakeBackAsync(KeyOf(hero), Ct);
        }

        for (int time = 0; time < 2; time++)
        {
            long logo = await ExpectLinkAsync("Logo");
            await AskAsync(Asked(logo));
            await AnswerAsync(logo, Verdict.RequestChanges);
            await Expected(Cast.Mona).RemoveAsync(KeyOf(logo), Ct);
        }

        await AskAsync(new DeliverableForm { Name = "Hero" }, new DeliverableForm { Name = "Logo" });
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableName, () => AskAsync(new DeliverableForm { Name = "Logo" }));

        IReadOnlyList<DeliverableView> before = (await DetailAsync()).Review!.Deliverables;
        await Cast.Huda.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = Cast.TaskId,
            Deliverables = before.Where(deliverable => !deliverable.IsSetAside)
                .Select(deliverable => new DeliverableForm { Id = deliverable.Id, Name = deliverable.Name, Link = deliverable.Link, ReviewerIds = [Cast.Lina.Id] }).ToList(),
        }, Ct);
        Assert.Equal(before.Select(deliverable => deliverable.Id), (await DetailAsync()).Review!.Deliverables.Select(deliverable => deliverable.Id));
        Assert.Equal(["Hero", "Hero", "Logo", "Logo", "Hero", "Logo"], before.Select(deliverable => deliverable.Name));
    }

    private Task DismissAsync(long id) => Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(id), Reason = "Gone" }, Ct);
}
