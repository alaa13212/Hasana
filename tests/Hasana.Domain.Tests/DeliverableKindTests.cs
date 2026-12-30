using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class DeliverableKindTests
{
    private const string PULL = "https://github.com/alnoor/site/pull/7";

    [Theory]
    [InlineData("https://www.figma.com/file/abc", "figma.com", null)]
    [InlineData("https://EMBED.Figma.com/x", "figma.com", null)]
    [InlineData("https://figma.com", "figma.com", null)]
    [InlineData("https://example.com/anything", "", null)]
    [InlineData("https://notfigma.com/x", "figma.com", KindDenial.OtherHost)]
    [InlineData("https://figma.com.evil.test/x", "figma.com", KindDenial.OtherHost)]
    [InlineData("figma.com/file/abc", "figma.com", KindDenial.NotAWebAddress)]
    [InlineData("ftp://figma.com/x", "figma.com", KindDenial.NotAWebAddress)]
    [InlineData("  ", "figma.com", KindDenial.MissingLink)]
    public void A_link_kind_takes_a_web_address_on_its_host(string link, string host, KindDenial? expected)
    {
        DeliverableKind kind = new() { Carries = DeliverableCarries.Link, LinkHost = host };

        Assert.Equal(expected, kind.Check(new CarriedValue(link, string.Empty)));
    }

    [Fact]
    public void A_kind_carries_only_what_it_carries()
    {
        DeliverableKind link = new() { Carries = DeliverableCarries.Link };
        DeliverableKind file = new() { Carries = DeliverableCarries.File };
        DeliverableKind pull = new() { Carries = DeliverableCarries.PullRequest };

        Assert.Equal(KindDenial.PullRequestNotCarried, link.Check(new CarriedValue("https://example.com", PULL)));
        Assert.Equal(KindDenial.LinkNotCarried, file.Check(new CarriedValue("https://example.com", string.Empty)));
        Assert.Equal(KindDenial.PullRequestNotCarried, file.Check(new CarriedValue(string.Empty, PULL)));
        Assert.Null(file.Check(new CarriedValue(string.Empty, string.Empty)));
        Assert.Equal(KindDenial.LinkNotCarried, pull.Check(new CarriedValue("https://example.com", PULL)));
        Assert.Equal(KindDenial.MissingPullRequest, pull.Check(new CarriedValue(string.Empty, string.Empty)));
        Assert.Null(pull.Check(new CarriedValue(string.Empty, PULL)));
    }

    [Fact]
    public void A_deliverable_with_no_kind_carries_nothing()
    {
        Assert.Equal(KindDenial.LinkNotCarried, DeliverableKind.CheckPlain(new CarriedValue("https://example.com", string.Empty)));
        Assert.Equal(KindDenial.PullRequestNotCarried, DeliverableKind.CheckPlain(new CarriedValue(string.Empty, PULL)));
        Assert.Null(DeliverableKind.CheckPlain(new CarriedValue(" ", " ")));
    }

    [Fact]
    public void Only_the_pull_request_kind_is_mirrored()
    {
        Assert.Equal([DeliverableCarries.PullRequest], Enum.GetValues<DeliverableCarries>().Where(carries => carries.IsMirrored()));
    }

    [Fact]
    public void The_built_in_kinds_keep_Hasanas_name_until_renamed()
    {
        IReadOnlyList<DeliverableKind> kinds = DeliverableKind.BuiltInFor(new Team());

        Assert.All(kinds, kind => Assert.Equal(string.Empty, kind.Name));
        Assert.Equal([DeliverableCarries.Link, DeliverableCarries.PullRequest], kinds.Select(kind => kind.Carries));
    }

    [Theory]
    [InlineData("figma.com", "figma.com")]
    [InlineData("https://www.Figma.com/files/x?y=1", "figma.com")]
    [InlineData("  Docs.Google.com/document ", "docs.google.com")]
    [InlineData("not a host", "")]
    [InlineData("", "")]
    public void A_host_is_read_from_what_was_typed(string typed, string expected) => Assert.Equal(expected, DeliverableLink.HostOf(typed));

    [Fact]
    public void A_built_in_kind_of_a_team_replaces_the_one_of_the_teams_above_it()
    {
        TeamTree tree = new([new TeamNode(1, null), new TeamNode(2, 1), new TeamNode(3, null)]);
        DeliverableKind studioLink = new() { Id = 1, TeamId = 1, Carries = DeliverableCarries.Link, IsBuiltIn = true };
        DeliverableKind artLink = new() { Id = 2, TeamId = 2, Carries = DeliverableCarries.Link, IsBuiltIn = true };
        DeliverableKind studioFigma = new() { Id = 3, TeamId = 1, Carries = DeliverableCarries.Link };
        DeliverableKind otherLink = new() { Id = 4, TeamId = 3, Carries = DeliverableCarries.Link, IsBuiltIn = true };

        IReadOnlyList<DeliverableKind> kept = new[] { studioLink, artLink, studioFigma, otherLink }.ToList().WithoutShadowed(tree);

        Assert.Equal([2L, 3L, 4L], kept.Select(kind => kind.Id).Order());
    }

    [Theory]
    [InlineData(false, false, false, new[] { 2L, 3L })]
    [InlineData(true, false, false, new[] { 1L })]
    [InlineData(true, true, false, new[] { 1L, 2L })]
    [InlineData(true, true, true, new[] { 2L, 3L })]
    [InlineData(false, true, false, new[] { 2L, 3L })]
    public void A_built_in_kind_a_team_never_saved_gives_way_to_the_one_a_team_above_saved(bool isStudioSet, bool isArtSet, bool isSoundSet, long[] expected)
    {
        TeamTree tree = new([new TeamNode(1, null), new TeamNode(2, 1), new TeamNode(3, 1)]);
        List<DeliverableKind> kinds = [Pull(1, isStudioSet), Pull(2, isArtSet), Pull(3, isSoundSet)];

        Assert.Equal(expected, kinds.WithoutShadowed(tree).Select(kind => kind.Id));
    }

    private static DeliverableKind Pull(long teamId, bool isSet) => new() { Id = teamId, TeamId = teamId, Carries = DeliverableCarries.PullRequest, IsBuiltIn = true, IsSetByTeam = isSet };
}
