using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What becomes of a task whose other work is approved when an item somebody objected to is set aside.</summary>
public sealed class ExpectedObjectionTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    [Theory]
    [InlineData(Verdict.RequestChanges, Way.NotNeeded)]
    [InlineData(Verdict.RequestChanges, Way.Removed)]
    [InlineData(Verdict.RequestChanges, Way.OtherKind)]
    [InlineData(Verdict.RequestChanges, Way.OtherDeliverable)]
    [InlineData(Verdict.Reject, Way.NotNeeded)]
    [InlineData(Verdict.Reject, Way.Removed)]
    [InlineData(Verdict.Reject, Way.OtherKind)]
    [InlineData(Verdict.Reject, Way.OtherDeliverable)]
    public async Task Setting_aside_what_was_objected_to_stops_holding_the_task_up_and_never_approves_it(Verdict objection, Way way)
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long logo = await ObjectedBesideApprovedAsync(Cast.Lina, objection);

        await SetAsideAsync(logo, way);
        Assert.Equal((WorkStatus.InProgress, ReviewOutcome.Pending), await StandingAsync());

        long notes = await ExpectAsync(new ExpectedDeliverableForm { Name = "Notes" });
        await Expected(Cast.Mona).RemoveAsync(KeyOf(notes), Ct);
        Assert.Equal((WorkStatus.InProgress, ReviewOutcome.Pending), await StandingAsync());
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind == ActivityKind.StatusChanged && entry.To == nameof(WorkStatus.Approved));
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted));

        await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done }, Ct);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Theory]
    [InlineData(Verdict.RequestChanges, Way.NotNeeded)]
    [InlineData(Verdict.RequestChanges, Way.Removed)]
    [InlineData(Verdict.RequestChanges, Way.OtherKind)]
    [InlineData(Verdict.Reject, Way.OtherDeliverable)]
    public async Task Setting_aside_what_was_objected_to_returns_no_task_handed_off_until_it_is_approved(Verdict objection, Way way)
    {
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);
        await Cast.Omar.HandOffAsync(Cast.TaskId, Cast.ArtId);
        await Cast.Lina.AcceptAsync(Cast.TaskId, Cast.Huda.Id);
        long logo = await ObjectedBesideApprovedAsync(Cast.Omar, objection);

        await SetAsideAsync(logo, way);
        Assert.Equal((WorkStatus.InProgress, ReviewOutcome.Pending), await StandingAsync());
        Assert.Equal(Cast.Huda.Id, (await DetailAsync()).Assignee!.Id);
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind is ActivityKind.ReturnedOnApproval or ActivityKind.ReturnedOnApprovalToIntake);

        long banner = await ExpectAsync(new ExpectedDeliverableForm { Name = "Banner", KindId = await KindAsync(DeliverableCarries.Link), Approver = ExpectedApprover.Person(Cast.Omar.Id) });
        await RequestAsync(Cast.Huda, Asked(banner, Cast.Omar.Id));
        await AnswerAsync(Cast.Omar, (banner, Verdict.Approve));
        if (way == Way.OtherKind)
        {
            Assert.Equal((WorkStatus.InProgress, Cast.Huda.Id), ((await DetailAsync()).Status, (await DetailAsync()).Assignee!.Id));
            await SetAsideAsync(logo, Way.NotNeeded);
        }

        Assert.Equal(Cast.Omar.Id, (await DetailAsync()).Assignee!.Id);
    }

    [Fact]
    public async Task What_still_waits_keeps_the_task_in_review_and_its_approval_completes_the_task()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long banner = await ExpectLinkAsync("Banner");
        await AskAsync(Asked(banner));
        long logo = await ObjectedBesideApprovedAsync(Cast.Lina, Verdict.Reject);

        await SetAsideAsync(logo, Way.NotNeeded);
        Assert.Equal((WorkStatus.InReview, ReviewOutcome.Pending), await StandingAsync());

        await AnswerAsync(banner, Verdict.Approve);
        Assert.Equal((WorkStatus.Approved, ReviewOutcome.Approved), await StandingAsync());
    }

    [Fact]
    public async Task An_objection_put_back_holds_the_task_up_until_it_is_answered()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long logo = await ObjectedBesideApprovedAsync(Cast.Lina, Verdict.RequestChanges);
        await SetAsideAsync(logo, Way.NotNeeded);

        await Expected(Cast.Mona).PutBackAsync(KeyOf(logo), Ct);
        Assert.Equal((WorkStatus.ChangesRequested, ReviewOutcome.ChangesRequested), await StandingAsync());

        await Cast.Huda.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = (await ItemAsync(logo)).DeliverableId!.Value }, Ct);
        await AnswerAsync(logo, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task What_is_added_to_the_request_once_an_objection_is_set_aside_is_asked_about()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long logo = await ObjectedBesideApprovedAsync(Cast.Lina, Verdict.RequestChanges);
        await SetAsideAsync(logo, Way.NotNeeded);
        DeliverableView draft = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Draft");

        await Cast.Huda.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = Cast.TaskId,
            Deliverables = [new DeliverableForm { Id = draft.Id, Name = "Draft", Link = HERO, ReviewerIds = [Cast.Lina.Id] }, new DeliverableForm { Name = "Copy", ReviewerIds = [Cast.Lina.Id] }],
        }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, true), (detail.Status, detail.Review!.Deliverables.Single(deliverable => deliverable.Name == "Copy").IsPending));
    }

    /// <summary>Has Huda ask <paramref name="reviewer" /> about a plain Draft, which they approve, and an item called Logo, which they answer with <paramref name="objection" />, and gives the id of the item.</summary>
    private async Task<long> ObjectedBesideApprovedAsync(TestWorkspace.Member reviewer, Verdict objection)
    {
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo", KindId = await KindAsync(DeliverableCarries.Link), Approver = ExpectedApprover.Person(reviewer.Id) });
        await RequestAsync(Cast.Huda, new DeliverableForm { Name = "Draft", Link = HERO, KindId = await KindAsync(DeliverableCarries.Link), ReviewerIds = [reviewer.Id] }, Asked(logo, reviewer.Id));
        await AnswerAsync(reviewer, (logo, objection));
        DeliverableView draft = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Draft");
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = draft.Id, Round = 1, Revision = draft.Rounds[^1].Revision, Verdict = Verdict.Approve }, Ct);
        return logo;
    }

    private async Task SetAsideAsync(long id, Way way)
    {
        switch (way)
        {
            case Way.NotNeeded:
                await Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(id), Reason = "Gone" }, Ct);
                break;
            case Way.Removed:
                await Expected(Cast.Mona).RemoveAsync(KeyOf(id), Ct);
                break;
            case Way.OtherKind:
                await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = "Print file", Carries = DeliverableCarries.File }, Ct);
                await Cast.Rami.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.EngineeringId, Name = "Print file", Carries = DeliverableCarries.File }, Ct);
                ExpectedDeliverableForm change = ExpectedDeliverableForm.From(await ItemAsync(id), Cast.TaskId);
                change.KindId = await KindAsync(DeliverableCarries.File);
                await Expected(Cast.Mona).SaveAsync(change, Ct);
                break;
            case Way.OtherDeliverable:
                long draft = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Draft").Id;
                await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(id), DeliverableId: draft), Ct);
                Assert.Equal(ExpectedState.Delivered, (await ItemAsync(id)).State);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(way));
        }
    }

    /// <summary>The id of the kind the task offers that carries <paramref name="carries" />.</summary>
    private async Task<long> KindAsync(DeliverableCarries carries) => (await Expected(Cast.Mona).GetOptionsAsync(Cast.TaskId, Ct)).Kinds.First(kind => kind.Carries == carries).Id;

    private async Task<(WorkStatus Status, ReviewOutcome Outcome)> StandingAsync()
    {
        TaskDetail detail = await DetailAsync();
        return (detail.Status, detail.Review!.Outcome);
    }

    /// <summary>How an item is set aside.</summary>
    public enum Way
    {
        NotNeeded,
        Removed,
        OtherKind,
        OtherDeliverable,
    }
}
