using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>Works on the task of <see cref="StudioCast" /> as Mona expects something of Huda that Lina approves.</summary>
public abstract class ExpectedReviewTestsBase(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    private protected const string HERO = "https://example.com/hero";

    private protected static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private protected static DeliverableForm Asked(long item, params long[] reviewerIds) => new() { ExpectedId = item, Link = HERO, ReviewerIds = reviewerIds };

    private protected ExpectedDeliverableKey KeyOf(long id) => new(Cast.TaskId, id);

    private protected Task<long> LinkKindAsync() => Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);

    /// <summary>Has Mona expect a link called <paramref name="name" /> that Lina approves, of Huda, and gives its id.</summary>
    private protected async Task<long> ExpectLinkAsync(string name)
    {
        if ((await DetailAsync()).Assignee?.Id != Cast.Huda.Id)
            await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);

        return await ExpectAsync(new ExpectedDeliverableForm { Name = name, KindId = await LinkKindAsync(), Approver = ExpectedApprover.Person(Cast.Lina.Id) });
    }

    private protected async Task<long> ExpectAsync(ExpectedDeliverableForm form)
    {
        form.TaskId = Cast.TaskId;
        await Expected(Cast.Mona).SaveAsync(form, Ct);
        return (await DetailAsync()).Expected.Items[^1].Id;
    }

    /// <summary>Has Huda ask approval of <paramref name="deliverables" />, those that name nobody of Lina.</summary>
    private protected Task AskAsync(params DeliverableForm[] deliverables)
    {
        foreach (DeliverableForm form in deliverables.Where(form => form is { ReviewerIds.Count: 0, TeamId: null, IsPullRequest: false }))
            form.ReviewerIds = [Cast.Lina.Id];

        return RequestAsync(Cast.Huda, deliverables);
    }

    private protected Task RequestAsync(TestWorkspace.Member member, params DeliverableForm[] deliverables) =>
        member.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [.. deliverables] }, Ct);

    /// <summary>Has Lina answer the review of the item with <paramref name="id" />.</summary>
    private protected Task AnswerAsync(long id, Verdict verdict) => AnswerAsync(Cast.Lina, (id, verdict));

    private protected async Task AnswerAsync(TestWorkspace.Member member, (long Id, Verdict Verdict) answer)
    {
        (long id, Verdict verdict) = answer;
        long deliverableId = (await ItemAsync(id)).DeliverableId!.Value;
        ReviewRoundView round = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Id == deliverableId).Rounds[^1];
        await member.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverableId, Round = round.Number, Revision = round.Revision, Verdict = verdict, Comment = verdict == Verdict.Approve ? string.Empty : "The small size cuts the logo" }, Ct);
    }

    /// <summary>Has Lina send back what Huda delivers as Mona expects, and gives the id of that.</summary>
    private protected async Task<long> SentBackAsync()
    {
        long hero = await ExpectLinkAsync("Hero");
        await AskAsync(Asked(hero));
        await AnswerAsync(hero, Verdict.RequestChanges);
        return hero;
    }

    private protected Task<IReadOnlyList<ActivityView>> HistoryAsync() => Cast.HistoryAsync(Ct);

    private protected Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member, NoticeKind kind) => Cast.ToldAsync(member, kind, Ct);

    private protected Task<TaskDetail> DetailAsync() => Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct);

    private protected async Task<ExpectedDeliverableView> ItemAsync(long id) => (await DetailAsync()).Expected.Items.Single(item => item.Id == id);

    private protected async Task<IEnumerable<ExpectedState>> StatesAsync() => (await DetailAsync()).Expected.Items.Select(item => item.State);
}
