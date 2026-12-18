using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class TeamTreeSelfAndBelowTests
{
    [Fact]
    public void A_team_and_every_team_below_it_at_any_depth_are_listed_and_a_missing_team_has_none()
    {
        TeamTree tree = new([new TeamNode(1, null), new TeamNode(2, 1), new TeamNode(3, 2), new TeamNode(4, null)]);

        Assert.Equal([1, 2, 3], tree.SelfAndBelow(1).Order());
        Assert.Equal([3], tree.SelfAndBelow(3));
        Assert.Empty(tree.SelfAndBelow(99));
    }
}
