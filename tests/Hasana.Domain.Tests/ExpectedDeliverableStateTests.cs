using Hasana.Domain.Reviews;

namespace Hasana.Domain.Tests;

/// <summary>What may be done with an Expected deliverable as it stands, and how a list of them counts.</summary>
public sealed class ExpectedDeliverableStateTests
{
    private const long MARKER = 4;

    private static readonly ExpectedViewer ASKING = new(1, CanWrite: true, CanChangeTask: false, IsTaskClosed: false);
    private static readonly ExpectedViewer DOING = new(2, CanWrite: false, CanChangeTask: true, IsTaskClosed: false);
    private static readonly ExpectedViewer READING = new(3, CanWrite: false, CanChangeTask: false, IsTaskClosed: false);
    private static readonly ExpectedViewer MARKING = DOING with { PersonId = MARKER };

    [Fact]
    public void A_missing_item_is_changed_by_the_asking_side_and_handed_over_or_marked_by_who_may_change_the_task()
    {
        ExpectedDeliverable item = new() { Name = "Hero" };

        Assert.Equal(new ExpectedRights(true, false, false, false, false), item.RightsFor(ASKING));
        Assert.Equal(new ExpectedRights(false, true, false, true, false), item.RightsFor(DOING));
        Assert.Equal(default, item.RightsFor(READING));
    }

    [Fact]
    public void A_handed_over_item_is_only_taken_back()
    {
        ExpectedDeliverable item = new() { Name = "Hero" };
        item.HandOver();

        Assert.Equal(default, item.RightsFor(ASKING));
        Assert.Equal(new ExpectedRights(false, false, true, false, false), item.RightsFor(DOING));
        Assert.Equal((ExpectedDenial.HandedOver, ExpectedDenial.HandedOver), (item.CheckChange(ASKING), item.CheckHandOver(DOING)));
    }

    [Fact]
    public void A_Not_needed_item_is_put_back_by_the_asking_side_or_whoever_marked_it()
    {
        ExpectedDeliverable item = new() { Name = "Hero" };
        item.MarkNotNeeded("The page is gone", MARKER);

        Assert.Equal(new ExpectedRights(true, false, false, false, true), item.RightsFor(ASKING));
        Assert.Equal(new ExpectedRights(false, false, false, false, true), item.RightsFor(MARKING));
        Assert.Equal(default, item.RightsFor(DOING));
    }

    [Theory]
    [InlineData(ExpectedState.Missing)]
    [InlineData(ExpectedState.Delivered)]
    [InlineData(ExpectedState.NotNeeded)]
    public void Nothing_is_done_on_a_closed_task(ExpectedState state)
    {
        ExpectedDeliverable item = new() { Name = "Hero" };
        if (state == ExpectedState.Delivered)
            item.HandOver();
        else if (state == ExpectedState.NotNeeded)
            item.MarkNotNeeded("The page is gone", MARKER);

        Assert.Equal(default, item.RightsFor(new ExpectedViewer(MARKER, CanWrite: true, CanChangeTask: true, IsTaskClosed: true)));
    }

    [Fact]
    public void An_item_somebody_approves_or_that_is_a_pull_request_waits_for_a_review()
    {
        ExpectedDeliverable approved = new() { Name = "Hero", NamedApprover = ExpectedApprover.Person(1) };
        ExpectedDeliverable pullRequest = new() { Kind = new DeliverableKind { Carries = DeliverableCarries.PullRequest } };

        Assert.All(new[] { approved, pullRequest }, item => Assert.Equal((ExpectedDenial.NeedsReview, new ExpectedRights(false, false, false, true, false) { CanAsk = true }), (item.CheckHandOver(DOING), item.RightsFor(DOING))));
        Assert.All(new[] { approved, pullRequest }, item => Assert.False(item.RightsFor(ASKING).CanAsk));
    }

    [Theory]
    [InlineData(ReviewOutcome.Pending, false, ExpectedState.InReview)]
    [InlineData(ReviewOutcome.Pending, true, ExpectedState.Missing)]
    [InlineData(ReviewOutcome.Approved, false, ExpectedState.Delivered)]
    [InlineData(ReviewOutcome.ChangesRequested, false, ExpectedState.SentBack)]
    [InlineData(ReviewOutcome.Rejected, false, ExpectedState.Missing)]
    public void An_item_stands_as_the_review_of_its_Deliverable_says(ReviewOutcome outcome, bool isOver, ExpectedState state) =>
        Assert.Equal(state, VerdictRule.ExpectedStateOf(outcome, isOver));

    [Fact]
    public void An_item_in_review_is_fixed_and_one_whose_Deliverable_is_gone_is_missing()
    {
        ExpectedDeliverable item = InReview();

        Assert.Equal((ExpectedState.InReview, true), (item.State, item.IsFollowing));
        Assert.All(new[] { ASKING, DOING }, viewer => Assert.Equal(default, item.RightsFor(viewer)));
        Assert.Equal((ExpectedDenial.InReview, ExpectedDenial.InReview), (item.CheckChange(ASKING), item.CheckAsk(DOING)));

        item.Miss();
        item.Follow();
        Assert.Equal((ExpectedState.Missing, false), (item.State, item.IsFollowing));
    }

    [Fact]
    public void An_item_whose_kind_the_Deliverable_no_longer_suits_is_missing()
    {
        ExpectedDeliverable item = InReview();
        item.Kind = new DeliverableKind { Id = 9, Carries = DeliverableCarries.Link, LinkHost = "figma.com" };

        item.Follow();

        Assert.Equal(ExpectedState.Missing, item.State);
    }

    [Fact]
    public void A_task_its_review_closed_still_lets_a_missing_item_be_asked_about()
    {
        ExpectedDeliverable item = new() { Name = "Hero", NamedApprover = ExpectedApprover.Person(1) };
        ExpectedViewer closed = DOING with { IsTaskClosed = true };

        Assert.Equal((ExpectedDenial.TaskClosed, null), (item.CheckAsk(closed), item.CheckAsk(closed with { IsClosedByReview = true })));
        Assert.Equal(new ExpectedRights { CanAsk = true }, item.RightsFor(closed with { IsClosedByReview = true }));
    }

    [Fact]
    public void Not_needed_items_leave_the_count_and_a_list_of_them_alone_is_not_complete()
    {
        ExpectedProgress mixed = ExpectedProgress.Of([ExpectedState.Delivered, ExpectedState.InReview, ExpectedState.NotNeeded]);
        ExpectedProgress done = ExpectedProgress.Of([ExpectedState.Delivered, ExpectedState.NotNeeded]);

        Assert.Equal((1, 2, false), (mixed.Delivered, mixed.Needed, mixed.IsComplete));
        Assert.Equal((1, 1, true), (done.Delivered, done.Needed, done.IsComplete));
        Assert.False(ExpectedProgress.Of([ExpectedState.SentBack]).HasNothingMissing);
        ExpectedProgress none = ExpectedProgress.Of([ExpectedState.NotNeeded]);
        Assert.Equal((0, false), (none.Needed, none.IsComplete));
        Assert.Equal((false, true, true), (mixed.HasNothingMissing, done.HasNothingMissing, none.HasNothingMissing));
    }

    [Theory]
    [InlineData("https://www.figma.com/file/1", null)]
    [InlineData("https://example.com/1", KindDenial.OtherHost)]
    [InlineData(null, KindDenial.MissingLink)]
    public void A_link_is_handed_over_only_on_the_host_of_its_kind(string? url, KindDenial? denial) =>
        Assert.Equal(denial, new CarriedKind(DeliverableCarries.Link, "figma.com").CheckHandedOver(url));

    [Fact]
    public void Work_that_is_offered_fills_only_an_item_of_a_kind_that_carries_it()
    {
        OfferedWork link = new("https://figma.com/hero", HasFiles: false, IsPullRequest: false);
        OfferedWork pullRequest = new(string.Empty, HasFiles: false, IsPullRequest: true);

        Assert.True(new CarriedKind(DeliverableCarries.Link, "figma.com").Takes(link));
        Assert.True(new CarriedKind(DeliverableCarries.PullRequest, string.Empty).Takes(pullRequest));
        Assert.False(new CarriedKind(DeliverableCarries.File, string.Empty).Takes(link));
        Assert.False(new CarriedKind(DeliverableCarries.Link, "figma.com").Takes(null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Any_work_fills_an_item_of_no_kind_once_somebody_is_to_approve_it(bool hasApprover) =>
        Assert.Equal(hasApprover, new OfferedWork(string.Empty, HasFiles: false, IsPullRequest: false).Fills(null, hasApprover));

    /// <summary>An item whose Deliverable waits for its review.</summary>
    private static ExpectedDeliverable InReview()
    {
        Deliverable deliverable = new();
        deliverable.Rounds.Add(new ReviewRound());
        ExpectedDeliverable item = new() { Name = "Hero", NamedApprover = ExpectedApprover.Person(1) };
        item.Ask(deliverable);
        return item;
    }
}
