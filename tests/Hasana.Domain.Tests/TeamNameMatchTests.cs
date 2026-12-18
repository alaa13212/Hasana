using Hasana.Domain.Import;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class TeamNameMatchTests
{
    private static readonly Team[] TEAMS =
    [
        new() { Id = 1, Name = "Art" },
        new() { Id = 2, Name = "Art Studio Cairo" },
        new() { Id = 3, Name = "Art Studio" },
        new() { Id = 4, Name = "Fa" },
        new() { Id = 5, Name = "الفريق الفني" },
    ];

    [Theory]
    [InlineData("art", 1)]
    [InlineData("  ART!  ", 1)]
    [InlineData("art-studio", 3)]
    [InlineData("The Art Studio Team", 3)]
    [InlineData("Art Studio Cairo East", 2)]
    [InlineData("الفريق الفني", 5)]
    public void The_team_with_the_same_name_wins_else_the_closest_by_containment(string asana, long expected) =>
        Assert.Equal(expected, TeamNameMatch.Best(asana, TEAMS)!.Id);

    [Theory]
    [InlineData("Games")]
    [InlineData("Fa Fa")]
    [InlineData("")]
    [InlineData(null)]
    public void No_team_matches_a_name_that_shares_nothing_or_is_blank_or_only_a_short_part(string? asana) =>
        Assert.Null(TeamNameMatch.Best(asana, TEAMS));

    [Fact]
    public void Of_equal_teams_the_oldest_wins()
    {
        Team[] twins = [new() { Id = 9, Name = "Art" }, new() { Id = 7, Name = "art" }];

        Assert.Equal(7, TeamNameMatch.Best("Art", twins)!.Id);
    }
}
