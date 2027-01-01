using Hasana.Domain.HomePages;

namespace Hasana.Domain.Tests;

/// <summary>Which Widgets about teams a tick changes.</summary>
public sealed class WidgetArrangementTests
{
    private const long ART = 1;
    private const long PRINT = 2;
    private const long SALES = 3;

    /// <summary>A Widget not about teams, one that asks for teams, one with a team ticked, and another that asks.</summary>
    private static readonly WidgetArrangement SEVERAL = new(
        [new WidgetPlace(WidgetKind.MyNumbers), new WidgetPlace(WidgetKind.TeamNumbers), new WidgetPlace(WidgetKind.TeamNumbers, true, [SALES]), new WidgetPlace(WidgetKind.TeamNumbers)], true);

    [Fact]
    public void The_first_pick_fills_every_Widget_that_asks_with_all_that_was_picked_and_leaves_the_others()
    {
        WidgetArrangement picked = SEVERAL.WithFirstPick([ART, PRINT, ART]);

        Assert.Equal([null, [ART, PRINT], [SALES], [ART, PRINT]], picked.Places.Select(place => place.TeamIds));
    }

    [Fact]
    public void Ticks_are_added_to_those_there_and_unticking_the_last_returns_to_the_persons_own()
    {
        WidgetArrangement ticked = WidgetArrangement.START.WithTeamsTicked(WidgetKind.TeamNumbers, [ART]).WithTeamsTicked(WidgetKind.TeamNumbers, [ART, PRINT]);
        Assert.Equal([ART, PRINT], TeamsOf(ticked));

        WidgetArrangement unticked = ticked.WithTeamUnticked(WidgetKind.TeamNumbers, ART);
        Assert.Equal([PRINT], TeamsOf(unticked));
        Assert.Equal([PRINT], TeamsOf(unticked.WithTeamUnticked(WidgetKind.TeamNumbers, SALES)));
        Assert.Null(TeamsOf(unticked.WithTeamUnticked(WidgetKind.TeamNumbers, PRINT)));
        Assert.Same(WidgetArrangement.START, WidgetArrangement.START.WithTeamUnticked(WidgetKind.TeamNumbers, PRINT));
    }

    [Fact]
    public void The_start_arrangement_leads_with_Today_and_My_numbers_at_full_width_and_pairs_the_upper_half_width_Widgets()
    {
        Assert.Equal(
            [
                new WidgetPlace(WidgetKind.TodayStrip, true),
                new WidgetPlace(WidgetKind.MyNumbers, true),
                new WidgetPlace(WidgetKind.UpNext),
                new WidgetPlace(WidgetKind.WaitingOnOthers),
                new WidgetPlace(WidgetKind.UpcomingDeadlines),
                new WidgetPlace(WidgetKind.Drafts),
            ],
            WidgetArrangement.START.Places.Take(6));
        Assert.False(WidgetArrangement.START.Sized(WidgetKind.TodayStrip, false).Places[0].IsFullWidth);
    }

    [Fact]
    public void The_Activity_grid_has_a_whole_row_however_it_is_added_sized_or_put_back()
    {
        WidgetArrangement without = WidgetArrangement.START.Without(WidgetKind.ActivityGrid);

        Assert.True(without.Added(WidgetKind.ActivityGrid).Places[^1].IsFullWidth);
        Assert.Equal(WidgetArrangement.START.Places, WidgetArrangement.START.Sized(WidgetKind.ActivityGrid, false).Places);
        Assert.Same(WidgetArrangement.START, without.PutBack(WidgetKind.ActivityGrid, WidgetArrangement.START));
    }

    private static IReadOnlyList<long>? TeamsOf(WidgetArrangement arrangement) => arrangement.Places.Single(place => place.Kind == WidgetKind.TeamNumbers).TeamIds;
}
