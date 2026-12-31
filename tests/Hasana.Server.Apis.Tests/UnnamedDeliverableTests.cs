using Hasana.Application.Drafts;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Drafts;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>What tells the deliverables of a review apart when they have no name.</summary>
public sealed class UnnamedDeliverableTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>Words only the query that reads what heads deliverables has.</summary>
    internal const string HEADINGS_READ = "\"KindName\"";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ReorganisationCast _cast = null!;
    private long _link;

    public async ValueTask InitializeAsync()
    {
        _cast = await ReorganisationCast.StartAsync(postgres);
        _link = (await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Kinds.First(kind => kind.Carries == DeliverableCarries.Link).Id;
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Theory]
    [InlineData("en", "Link", "Link 2", "Deliverable 3")]
    [InlineData("ar", "رابط", "رابط 2", "المُخرَج 3")]
    public async Task Each_reviewer_reads_in_their_Inbox_which_of_several_is_asked_of_them(string language, params string[] asked)
    {
        await _cast.RequestApprovalAsync(Link(_cast.Sara), Link(_cast.Huda), Plain(_cast.Lina));

        string?[] read = [await AskedOfAsync(_cast.Sara, language), await AskedOfAsync(_cast.Huda, language), await AskedOfAsync(_cast.Lina, language)];

        Assert.Equal<string?>(asked, read);
    }

    [Fact]
    public async Task One_without_a_name_that_stands_alone_is_asked_about_without_one()
    {
        await _cast.RequestApprovalAsync(Link(_cast.Sara));

        Assert.Null(await AskedOfAsync(_cast.Sara, "en"));
    }

    [Fact]
    public async Task The_later_move_up_once_an_earlier_one_is_removed()
    {
        await _cast.RequestApprovalAsync(Link(_cast.Sara), Link(_cast.Huda), Link(_cast.Lina));
        IReadOnlyList<DeliverableView> asked = await DeliverablesAsync();

        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [Kept(asked[1], _cast.Huda), Kept(asked[2], _cast.Lina)] }, Ct);

        Assert.Equal(("Link", "Link 2"), (await AskedOfAsync(_cast.Huda, "en"), await AskedOfAsync(_cast.Lina, "en")));
    }

    [Fact]
    public async Task A_draft_of_a_verdict_is_listed_with_what_heads_its_deliverable()
    {
        await _cast.RequestApprovalAsync(Link(_cast.Sara), Link(_cast.Sara));
        IDraftService drafts = _cast.Workspace.Server.Api<IDraftService>(_cast.Sara.Browser);

        await drafts.SaveDraftAsync(new SaveDraftForm { Place = DraftPlace.OfVerdict((await DeliverablesAsync())[1].Id), Text = "Too dark" }, Ct);

        DeliverableHeading heading = Assert.Single(await drafts.GetMyDraftsAsync(Ct)).Deliverable!.Value;
        Assert.Equal((DeliverableCarries.Link, 2), (heading.GoesBy.Carries, heading.Number));
    }

    [Fact]
    public async Task A_draft_of_a_verdict_on_a_deliverable_that_goes_meanwhile_is_left_out_and_refused()
    {
        await _cast.RequestApprovalAsync(Link(_cast.Sara), Link(_cast.Sara), Link(_cast.Sara));
        IReadOnlyList<DeliverableView> asked = await DeliverablesAsync();
        IDraftService drafts = _cast.Workspace.Server.Api<IDraftService>(_cast.Sara.Browser);
        foreach (DeliverableView deliverable in asked.Take(2))
            await drafts.SaveDraftAsync(DraftOn(deliverable), Ct);

        BeforeQuery headingsRead = new(HEADINGS_READ);
        _cast.Workspace.Server.Intercept(headingsRead);

        headingsRead.Run(() => _cast.Workspace.RemoveDeliverableDirectlyAsync(asked[0].Id));
        Assert.Equal([DraftPlace.OfVerdict(asked[1].Id)], (await drafts.GetMyDraftsAsync(Ct)).Select(draft => draft.Place));

        headingsRead.Run(() => _cast.Workspace.RemoveDeliverableDirectlyAsync(asked[2].Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverable, () => drafts.SaveDraftAsync(DraftOn(asked[2]), Ct));
    }

    [Fact]
    public async Task Two_deliverables_of_one_name_are_still_refused_beside_ones_without()
    {
        DeliverableForm first = Link(_cast.Sara), second = Link(_cast.Sara);
        (first.Name, second.Name) = ("Hero", "hero ");

        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableName, () => _cast.RequestApprovalAsync(first, Link(_cast.Sara), second, Link(_cast.Sara)));
    }

    private static DeliverableForm Plain(TestWorkspace.Member reviewer) => new() { ReviewerIds = [reviewer.Id] };

    private static SaveDraftForm DraftOn(DeliverableView deliverable) => new() { Place = DraftPlace.OfVerdict(deliverable.Id), Text = "Too dark" };

    private static DeliverableForm Kept(DeliverableView standing, TestWorkspace.Member reviewer) => new() { Id = standing.Id, Link = standing.Link, ReviewerIds = [reviewer.Id] };

    private DeliverableForm Link(TestWorkspace.Member reviewer) => new() { KindId = _link, Link = "https://drive.example/hero", ReviewerIds = [reviewer.Id] };

    private async Task<IReadOnlyList<DeliverableView>> DeliverablesAsync() => (await _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Review!.Deliverables;

    private async Task<string?> AskedOfAsync(TestWorkspace.Member reviewer, string language)
    {
        await _cast.Workspace.Server.Api<IPersonLanguageService>(reviewer.Browser).SaveAsync(Language.Find(language)!, Ct);
        return Assert.Single(await _cast.Workspace.Server.Api<IInboxService>(reviewer.Browser).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Asked;
    }
}
