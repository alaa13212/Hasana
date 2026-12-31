using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Mona expects of Huda and Lina approves, as its review goes.</summary>
public sealed class ExpectedReviewTests(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    private const string HERO = "https://example.com/hero";

    [Fact]
    public async Task An_item_asked_about_is_in_review_sent_back_and_delivered_as_its_review_goes()
    {
        long hero = await ExpectLinkAsync("Hero");
        await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero));

        ExpectedDeliverableView asked = await ItemAsync(hero);
        DeliverableView deliverable = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((ExpectedState.InReview, deliverable.Id), (asked.State, asked.DeliverableId));
        Assert.Equal(("Hero", HERO), (deliverable.Name, deliverable.Link));
        Assert.Equal([ExpectedState.InReview, ExpectedState.Missing], await StatesAsync());

        await AnswerAsync(hero, Verdict.RequestChanges);
        Assert.Equal(ExpectedState.SentBack, (await ItemAsync(hero)).State);

        await Cast.Huda.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = deliverable.Id }, Ct);
        Assert.Equal(ExpectedState.InReview, (await ItemAsync(hero)).State);

        await AnswerAsync(hero, Verdict.Approve);
        ExpectedDeliverableView delivered = await ItemAsync(hero);
        Assert.Equal((ExpectedState.Delivered, HERO), (delivered.State, delivered.HandedOver.Link));
        Assert.Equal((1, 2), ((await DetailAsync()).Expected.Progress.Delivered, (await DetailAsync()).Expected.Progress.Needed));
    }

    [Fact]
    public async Task A_rejected_and_a_cancelled_item_are_missing_again_and_asked_about_anew_on_the_same_Deliverable()
    {
        long hero = await ExpectLinkAsync("Hero");
        await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero));
        await AnswerAsync(hero, Verdict.Reject);
        ExpectedDeliverableView rejected = await ItemAsync(hero);
        Assert.Equal((ExpectedState.Missing, true), (rejected.State, (await Cast.Huda.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Expected.Items[0].Rights.CanAsk));

        await AskAsync(new DeliverableForm { ExpectedId = hero, Link = "https://example.com/second" });
        DeliverableView again = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((rejected.DeliverableId, 2, "https://example.com/second"), (again.Id, again.Rounds.Count, again.Link));
        Assert.Equal(ExpectedState.InReview, (await ItemAsync(hero)).State);

        await Cast.Huda.Reviews.CancelRequestAsync(Cast.TaskId, Ct);
        Assert.Equal([ExpectedState.Missing, ExpectedState.Missing], await StatesAsync());
        Assert.Equal(2, (await HistoryAsync()).Count(entry => entry.Kind == ActivityKind.ExpectedDeliverableMissing));
    }

    [Fact]
    public async Task Items_join_a_review_that_has_begun_beside_other_Deliverables_and_only_on_a_task_with_a_list()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AskAsync(new DeliverableForm { Name = "Copy" });
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewAlreadyRequested, () => AskAsync(new DeliverableForm { Name = "More" }));
        long hero = await ExpectLinkAsync("Hero");
        long logo = await ExpectLinkAsync("Copy");

        await AskAsync(Asked(hero), Asked(logo), new DeliverableForm { Name = "Notes" });

        Assert.Equal(["Copy", "Hero", "Copy", "Notes"], (await DetailAsync()).Review!.Deliverables.Select(deliverable => deliverable.Name));
        Assert.Equal([ExpectedState.InReview, ExpectedState.InReview], await StatesAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableName, () => AskAsync(new DeliverableForm { Name = "Notes" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, () => AskAsync(Asked(hero)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownExpectedDeliverable, () => AskAsync(Asked(hero + 100)));
    }

    [Fact]
    public async Task An_item_is_asked_of_somebody_who_is_neither_its_Author_nor_the_assignee()
    {
        long hero = await ExpectLinkAsync("Hero");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingReviewer, () => RequestAsync(Cast.Huda, new DeliverableForm { ExpectedId = hero, Link = HERO }));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => RequestAsync(Cast.Lina, Asked(hero, Cast.Huda.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => RequestAsync(Cast.Lina, Asked(hero, Cast.Lina.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableLink, () => AskAsync(new DeliverableForm { ExpectedId = hero }));
        Assert.Equal(ExpectedState.Missing, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task Asking_somebody_else_than_the_named_approver_shows_in_the_history_and_leaves_the_item_as_it_was_written()
    {
        long hero = await ExpectLinkAsync("Hero");

        await AskAsync(Asked(hero, Cast.Mona.Id));

        ActivityView entry = Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedApproverReplaced);
        Assert.Equal(("Hero", "Lina Haddad"), (entry.To, entry.Reason));
        Assert.Equal(ExpectedApprover.Person(Cast.Lina.Id), (await ItemAsync(hero)).Approver!.Who);
        Assert.Empty(await ToldAsync(Cast.Lina, NoticeKind.ReviewRequested));
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ReviewRequested));
    }

    [Fact]
    public async Task An_item_in_review_is_fixed_until_it_is_sent_back()
    {
        long hero = await ExpectLinkAsync("Hero");
        await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero));
        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(await ItemAsync(hero), Cast.TaskId);
        change.Note = "Three sizes";

        Assert.False((await ItemAsync(hero)).Rights.CanChange);
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, () => Expected(Cast.Mona).SaveAsync(change, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, () => Expected(Cast.Mona).RemoveAsync(KeyOf(hero), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, () => Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(hero), Reason = "Gone" }, Ct));

        await AnswerAsync(hero, Verdict.RequestChanges);
        await Expected(Cast.Mona).SaveAsync(change, Ct);
        Assert.Equal((ExpectedState.SentBack, "Three sizes"), ((await ItemAsync(hero)).State, (await ItemAsync(hero)).Note));
        await Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(hero), Reason = "Gone" }, Ct);
        await Expected(Cast.Mona).PutBackAsync(KeyOf(hero), Ct);
        Assert.Equal(ExpectedState.SentBack, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task A_Deliverable_that_waits_fills_an_item_which_then_follows_it()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AskAsync(new DeliverableForm { Name = "Draft", Link = HERO, KindId = await LinkKindAsync() }, new DeliverableForm { Name = "Copy" });
        long draft = (await DetailAsync()).Review!.Deliverables[0].Id;
        long hero = await ExpectLinkAsync("Hero");
        long other = await ExpectLinkAsync("Other");

        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(hero), DeliverableId: draft), Ct);
        Assert.Equal((ExpectedState.InReview, draft), ((await ItemAsync(hero)).State, (await ItemAsync(hero)).DeliverableId!.Value));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverable, () => Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(other), DeliverableId: draft), Ct));

        await AnswerAsync(hero, Verdict.Approve);
        Assert.Equal((ExpectedState.Delivered, HERO), ((await ItemAsync(hero)).State, (await ItemAsync(hero)).HandedOver.Link));
        DeliverableView approved = (await DetailAsync()).Review!.Deliverables[0];
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = draft, Round = 1, Revision = approved.Rounds[^1].Revision, Verdict = Verdict.RequestChanges, IsChange = true, Comment = "Look again" }, Ct);
        Assert.Equal(ExpectedState.SentBack, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task An_item_whose_Deliverable_is_taken_off_the_request_is_missing_again()
    {
        long hero = await ExpectLinkAsync("Hero");
        long logo = await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero), Asked(logo), new DeliverableForm { Name = "Notes" });
        IReadOnlyList<DeliverableView> before = (await DetailAsync()).Review!.Deliverables;

        await Cast.Huda.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = Cast.TaskId,
            Deliverables =
            [
                new DeliverableForm { Id = before[1].Id, Name = "Other", IsOptional = true, Link = HERO, ReviewerIds = [Cast.Lina.Id] },
                new DeliverableForm { Id = before[2].Id, Name = "Notes", ReviewerIds = [Cast.Lina.Id] },
            ],
        }, Ct);

        Assert.Equal([ExpectedState.Missing, ExpectedState.InReview], await StatesAsync());
        Assert.Null((await ItemAsync(hero)).DeliverableId);
        DeliverableView changed = (await DetailAsync()).Review!.Deliverables[0];
        Assert.Equal(("Logo", false), (changed.Name, changed.IsOptional));
    }

    [Fact]
    public async Task The_asking_side_hears_who_handed_the_last_item_over_once_it_is_approved_unless_that_completes_the_task()
    {
        long hero = await ExpectLinkAsync("Hero");
        await AskAsync(Asked(hero), new DeliverableForm { Name = "Copy" });
        await AnswerAsync(hero, Verdict.Approve);

        InboxItemView told = Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.StartsWith("\u2068Huda Karim\u2069 handed over the last thing you expect", told.Text);

        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Draw the icons");
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = task, Name = "Icons", Approver = ExpectedApprover.Person(Cast.Lina.Id) }, Ct);
        await Cast.Mona.AssignTeamAsync(task, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(task, Cast.Omar.Id);
        long icons = (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Expected.Items[0].Id;
        await Cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ExpectedId = icons, ReviewerIds = [Cast.Lina.Id] }] }, Ct);
        long deliverable = (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables[0].Id;
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Approve }, Ct);

        Assert.Equal(ExpectedState.Delivered, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Expected.Items[0].State);
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted));
    }

    [Fact]
    public async Task A_team_named_to_approve_an_item_routes_its_review()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long hero = await ExpectAsync(new ExpectedDeliverableForm { Name = "Hero", Approver = ExpectedApprover.Team(Cast.EngineeringId) });
        await RequestAsync(Cast.Huda, new DeliverableForm { ExpectedId = hero, TeamId = Cast.EngineeringId });
        long deliverable = (await ItemAsync(hero)).DeliverableId!.Value;

        await Cast.Rami.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = deliverable, TargetId = Cast.Omar.Id }, Ct);
        await Cast.Omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Approve }, Ct);

        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedApproverReplaced);
    }

    [Fact]
    public async Task Completing_the_task_beside_a_review_that_waits_leaves_the_item_missing_and_undoing_it_puts_it_back_in_review()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AskAsync(new DeliverableForm { Name = "Draft", Link = HERO, KindId = await LinkKindAsync(), IsOptional = true }, new DeliverableForm { Name = "Copy" });
        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;
        long hero = await ExpectLinkAsync("Hero");
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(hero), DeliverableId: asked[0].Id), Ct);
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = asked[1].Id, Round = 1, Verdict = Verdict.Approve }, Ct);

        StatusChangeResult completed = await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done }, Ct);
        Assert.Equal(ExpectedState.Missing, (await ItemAsync(hero)).State);

        await Cast.Huda.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        Assert.Equal(ExpectedState.InReview, (await ItemAsync(hero)).State);
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedDeliverableMissing);
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private static DeliverableForm Asked(long item, params long[] reviewerIds) => new() { ExpectedId = item, Link = HERO, ReviewerIds = reviewerIds };

    private ExpectedDeliverableKey KeyOf(long id) => new(Cast.TaskId, id);

    private Task<long> LinkKindAsync() => Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);

    /// <summary>Has Mona expect a link called <paramref name="name" /> that Lina approves, of Huda, and gives its id.</summary>
    private async Task<long> ExpectLinkAsync(string name)
    {
        if ((await DetailAsync()).Assignee?.Id != Cast.Huda.Id)
            await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);

        return await ExpectAsync(new ExpectedDeliverableForm { Name = name, KindId = await LinkKindAsync(), Approver = ExpectedApprover.Person(Cast.Lina.Id) });
    }

    private async Task<long> ExpectAsync(ExpectedDeliverableForm form)
    {
        form.TaskId = Cast.TaskId;
        await Expected(Cast.Mona).SaveAsync(form, Ct);
        return (await DetailAsync()).Expected.Items[^1].Id;
    }

    /// <summary>Has Huda ask approval of <paramref name="deliverables" />, those that name nobody of Lina.</summary>
    private Task AskAsync(params DeliverableForm[] deliverables)
    {
        foreach (DeliverableForm form in deliverables.Where(form => form is { ReviewerIds.Count: 0, TeamId: null, IsPullRequest: false }))
            form.ReviewerIds = [Cast.Lina.Id];

        return RequestAsync(Cast.Huda, deliverables);
    }

    private Task RequestAsync(TestWorkspace.Member member, params DeliverableForm[] deliverables) =>
        member.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [.. deliverables] }, Ct);

    /// <summary>Has Lina answer the review of the item with <paramref name="id" />.</summary>
    private async Task AnswerAsync(long id, Verdict verdict)
    {
        long deliverableId = (await ItemAsync(id)).DeliverableId!.Value;
        ReviewRoundView round = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Id == deliverableId).Rounds[^1];
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverableId, Round = round.Number, Revision = round.Revision, Verdict = verdict, Comment = verdict == Verdict.Approve ? string.Empty : "The small size cuts the logo" }, Ct);
    }

    private Task<IReadOnlyList<ActivityView>> HistoryAsync() => Cast.HistoryAsync(Ct);

    private Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member, NoticeKind kind) => Cast.ToldAsync(member, kind, Ct);

    private Task<TaskDetail> DetailAsync() => Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct);

    private async Task<ExpectedDeliverableView> ItemAsync(long id) => (await DetailAsync()).Expected.Items.Single(item => item.Id == id);

    private async Task<IEnumerable<ExpectedState>> StatesAsync() => (await DetailAsync()).Expected.Items.Select(item => item.State);
}
